using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MassiveDotNet.FixtureCapture;

/// <summary>A representative REST request or a fixture excluded for a recorded reason.</summary>
internal sealed record FixtureEntry(
    string Name, string? Target, string? Plan, bool Refresh, string? Reason,
    string? RefreshReason, string? SampleArray, IReadOnlyDictionary<string, string> SampleKeys);

/// <summary>Loads the fixture inventory before any requests can use it.</summary>
internal static partial class FixtureManifest
{
    private static readonly Uri Origin = new("https://api.massive.com");
    private static readonly IReadOnlyDictionary<string, string> NoSampleKeys =
        ReadOnlyDictionary<string, string>.Empty;

    /// <summary>Reads the versioned manifest and refuses unknown, duplicate or invalid fields.</summary>
    internal static IReadOnlyList<FixtureEntry> Load(string json)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            Dictionary<string, JsonElement> fields = ReadObject(document.RootElement);
            JsonElement version = Take(fields, "version");
            JsonElement fixtures = Take(fields, "fixtures");
            if (fields.Count != 0 || version.ValueKind != JsonValueKind.Number ||
                !version.TryGetInt32(out int number) || number != 1 || fixtures.ValueKind != JsonValueKind.Array)
            {
                throw InvalidManifest();
            }

            List<FixtureEntry> rows = [];
            HashSet<string> names = new(StringComparer.Ordinal);
            foreach (JsonElement fixture in fixtures.EnumerateArray())
            {
                FixtureEntry row = ReadEntry(fixture);
                if (!names.Add(row.Name))
                {
                    throw InvalidManifest();
                }

                rows.Add(row);
            }

            return rows;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or EncoderFallbackException or
            SensitiveCaptureException)
        {
            // The underlying exception can include text from an untrusted manifest.
            throw InvalidManifest();
        }
    }

    /// <summary>Requires the manifest and fixture source to name the same constants.</summary>
    internal static void RequireCoverage(IReadOnlyList<FixtureEntry> rows, IEnumerable<string> names)
    {
        if (!rows.Select(row => row.Name).ToHashSet(StringComparer.Ordinal).SetEquals(names))
        {
            throw new FormatException("Fixture manifest does not match Fixtures.cs.");
        }
    }

    private static FixtureEntry ReadEntry(JsonElement fixture)
    {
        Dictionary<string, JsonElement> fields = ReadObject(fixture);
        string name = ReadString(Take(fields, "name"));
        if (!Name().IsMatch(name))
        {
            throw InvalidManifest();
        }

        if (fields.Remove("reason", out JsonElement reason))
        {
            if (fields.Count != 0)
            {
                throw InvalidManifest();
            }

            return new(name, null, null, false, ReadReason(reason), null, null, NoSampleKeys);
        }

        string target = ReadString(Take(fields, "target"));
        string plan = ReadString(Take(fields, "plan"));
        bool refresh = Take(fields, "refresh").ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw InvalidManifest(),
        };
        string? refreshReason = refresh ? null : ReadReason(Take(fields, "refreshReason"));
        string? sampleArray = fields.Remove("sampleArray", out JsonElement pointer) ? ReadString(pointer) : null;
        IReadOnlyDictionary<string, string> sampleKeys = fields.Remove("sampleKeys", out JsonElement keys)
            ? ReadSampleKeys(keys)
            : NoSampleKeys;

        if (fields.Count != 0 || plan is not ("any" or "personal" or "business") || !IsValidTarget(target) ||
            (sampleArray is not null && !SamplePointer.IsValid(sampleArray)))
        {
            throw InvalidManifest();
        }

        return new(name, target, plan, refresh, null, refreshReason, sampleArray, sampleKeys);
    }

    private static Dictionary<string, string> ReadSampleKeys(JsonElement element)
    {
        Dictionary<string, string> keys = new(StringComparer.Ordinal);
        foreach ((string path, JsonElement reason) in ReadObject(element))
        {
            if (!ComparisonPath().IsMatch(path))
            {
                throw InvalidManifest();
            }

            keys.Add(path, ReadNonblankString(reason));
        }

        return keys;
    }

    private static Dictionary<string, JsonElement> ReadObject(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw InvalidManifest();
        }

        Dictionary<string, JsonElement> fields = new(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (!fields.TryAdd(property.Name, property.Value))
            {
                throw InvalidManifest();
            }
        }

        return fields;
    }

    private static JsonElement Take(Dictionary<string, JsonElement> fields, string name) =>
        fields.Remove(name, out JsonElement value) ? value : throw InvalidManifest();

    private static string ReadString(JsonElement element) =>
        element.ValueKind == JsonValueKind.String ? element.GetString()! : throw InvalidManifest();

    private static string ReadReason(JsonElement element)
    {
        string reason = ReadNonblankString(element);
        if (reason.Any(char.IsControl))
        {
            throw InvalidManifest();
        }

        CaptureGuard.EnsureRawTextSafe(reason);
        return reason;
    }

    private static string ReadNonblankString(JsonElement element)
    {
        string text = ReadString(element);
        return string.IsNullOrWhiteSpace(text) ? throw InvalidManifest() : text;
    }

    private static bool IsValidTarget(string target)
    {
        // A question mark decoded from the path can hide path segments and the original first query key.
        int queryStart = target.IndexOf('?');
        string originalPathLayer = queryStart < 0 ? target : target[..queryStart];
        string originalQueryLayer = queryStart < 0 ? "" : target[(queryStart + 1)..];
        string layer = target;
        while (IsValidTargetLayer(layer) && IsValidPath(originalPathLayer) && !ContainsReservedQueryKey(originalQueryLayer))
        {
            string decoded = Uri.UnescapeDataString(layer);
            if (decoded == layer)
            {
                return Uri.TryCreate(Origin, target, out Uri? uri) &&
                    uri.Scheme == Uri.UriSchemeHttps && uri.Host == Origin.Host && uri.Port == 443 &&
                    uri.UserInfo.Length == 0 && uri.Fragment.Length == 0;
            }

            layer = decoded;
            originalPathLayer = Uri.UnescapeDataString(originalPathLayer);
            originalQueryLayer = Uri.UnescapeDataString(originalQueryLayer);
        }

        return false;
    }

    private static bool IsValidTargetLayer(string target)
    {
        for (int index = 0; index < target.Length; index++)
        {
            char character = target[index];
            if (character is '#' or '\\' || char.IsWhiteSpace(character) || char.IsControl(character))
            {
                return false;
            }

            if (character == '%' && (target.Length - index < 3 ||
                !char.IsAsciiHexDigit(target[index + 1]) || !char.IsAsciiHexDigit(target[index + 2])))
            {
                return false;
            }
        }

        int queryStart = target.IndexOf('?');
        string path = queryStart < 0 ? target : target[..queryStart];

        return IsValidPath(path) && (queryStart < 0 || !ContainsReservedQueryKey(target[(queryStart + 1)..]));
    }

    private static bool IsValidPath(string path) =>
        path.StartsWith('/') && !path.StartsWith("//", StringComparison.Ordinal) &&
        !path.Split('/').Any(segment => segment is "." or "..");

    private static bool ContainsReservedQueryKey(string query) => query.Split('&').Any(IsReservedQueryField);

    private static bool IsReservedQueryField(string field)
    {
        int equals = field.IndexOf('=');
        ReadOnlySpan<char> key = equals < 0 ? field : field.AsSpan(0, equals);
        return key.Equals("apiKey", StringComparison.OrdinalIgnoreCase) ||
            key.Equals("cursor", StringComparison.OrdinalIgnoreCase);
    }

    private static FormatException InvalidManifest() => new("Invalid fixture manifest.");

    [GeneratedRegex(@"\A" + FixtureSource.NamePattern + @"\z", RegexOptions.CultureInvariant)]
    private static partial Regex Name();

    [GeneratedRegex(@"\A\$(?:/(?:\*|(?:[^~/*]|~[012])*))+\z", RegexOptions.CultureInvariant)]
    private static partial Regex ComparisonPath();
}

/// <summary>Validates and resolves RFC 6901 pointers for sample arrays.</summary>
internal static class SamplePointer
{
    /// <summary>Checks the JSON Pointer string form.</summary>
    internal static bool IsValid(string pointer) => TryParse(pointer, out _);

    /// <summary>Follows a pointer through ordinal member names and zero-based array indices.</summary>
    internal static bool TryResolve(JsonElement root, string pointer, out JsonElement value)
    {
        value = default;
        if (!TryParse(pointer, out string[] tokens))
        {
            return false;
        }

        JsonElement current = root;
        foreach (string token in tokens)
        {
            switch (current.ValueKind)
            {
                case JsonValueKind.Object when current.TryGetProperty(token, out JsonElement child):
                    current = child;
                    break;
                case JsonValueKind.Array when TryParseIndex(token, out int index) && index < current.GetArrayLength():
                    current = current[index];
                    break;
                default:
                    return false;
            }
        }

        value = current;
        return true;
    }

    private static bool TryParse(string pointer, out string[] tokens)
    {
        tokens = [];
        if (pointer.Length == 0)
        {
            return true;
        }

        if (!pointer.StartsWith('/'))
        {
            return false;
        }

        tokens = pointer[1..].Split('/');
        for (int index = 0; index < tokens.Length; index++)
        {
            if (!TryDecodeToken(tokens[index], out tokens[index]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryDecodeToken(string token, out string decoded)
    {
        decoded = token;
        if (!token.Contains('~'))
        {
            return true;
        }

        StringBuilder builder = new(token.Length);
        for (int index = 0; index < token.Length; index++)
        {
            char character = token[index];
            if (character == '~')
            {
                if (++index == token.Length || token[index] is not ('0' or '1'))
                {
                    return false;
                }

                character = token[index] == '0' ? '~' : '/';
            }

            builder.Append(character);
        }

        decoded = builder.ToString();
        return true;
    }

    private static bool TryParseIndex(string token, out int index)
    {
        index = 0;
        return (token == "0" || (token.Length > 0 && token[0] != '0' && token.All(char.IsAsciiDigit))) &&
            int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out index);
    }
}
