using System.Text.Json;

namespace MassiveDotNet.FixtureCapture;

/// <summary>Refuses credentials and account identifiers before a capture is displayed or persisted.</summary>
internal static class CaptureGuard
{
    private const int MaxPercentDecodingLayers = 8;

    /// <summary>Scans the raw JSON and the members and string values decoded by the DOM.</summary>
    internal static void EnsureSafe(JsonElement root, string rawJson, string key)
    {
        EnsureRawTextSafe(rawJson, key);
        Inspect(root, key);
    }

    /// <summary>Scans arbitrary text for query authentication and any supplied active key.</summary>
    internal static void EnsureRawTextSafe(string rawText, string? key = null)
    {
        foreach (string layer in PercentDecodedForms(rawText))
        {
            RejectSecrets(layer, key);
        }
    }

    private static void Inspect(JsonElement element, string key)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (JsonProperty property in element.EnumerateObject())
                {
                    InspectText(property.Name, key, isMemberName: true);
                    Inspect(property.Value, key);
                }

                break;

            case JsonValueKind.Array:
                foreach (JsonElement item in element.EnumerateArray())
                {
                    Inspect(item, key);
                }

                break;

            case JsonValueKind.String:
                InspectText(element.GetString()!, key, isMemberName: false);
                break;
        }
    }

    private static void InspectText(string text, string key, bool isMemberName)
    {
        string? originalPath = null;
        foreach (string layer in PercentDecodedForms(text))
        {
            RejectSecrets(layer, key);
            // Decoding can introduce a path delimiter or change the parsed authority.
            string? layerPath = GetHttpPath(layer);
            originalPath = originalPath is null ? layerPath : Uri.UnescapeDataString(originalPath);
            if ((isMemberName && IsAccountName(layer)) || HasAccountQueryKey(layer) ||
                HasAccountPath(originalPath.AsSpan()) || HasAccountPath(layerPath.AsSpan()))
            {
                throw new SensitiveCaptureException();
            }
        }
    }

    private static IEnumerable<string> PercentDecodedForms(string text)
    {
        for (int decodedLayers = 0; ; decodedLayers++)
        {
            yield return text;
            string decoded = Uri.UnescapeDataString(text);
            if (decoded == text)
            {
                yield break;
            }

            // Probe the last allowed form for a fixed point before accepting it.
            if (decodedLayers == MaxPercentDecodingLayers)
            {
                throw new SensitiveCaptureException();
            }

            text = decoded;
        }
    }

    private static void RejectSecrets(string text, string? key)
    {
        if (text.Contains("apiKey=", StringComparison.OrdinalIgnoreCase) ||
            (key is not null && text.Contains(key, StringComparison.Ordinal)))
        {
            throw new SensitiveCaptureException();
        }
    }

    private static bool HasAccountQueryKey(string text)
    {
        ReadOnlySpan<char> url = text.AsSpan();
        int fragment = url.IndexOf('#');
        ReadOnlySpan<char> beforeFragment = fragment < 0 ? url : url[..fragment];
        int question = beforeFragment.IndexOf('?');
        if (question < 0)
        {
            return false;
        }

        ReadOnlySpan<char> query = beforeFragment[(question + 1)..];
        foreach (Range range in query.Split('&'))
        {
            ReadOnlySpan<char> field = query[range];
            int equals = field.IndexOf('=');
            string name = (equals < 0 ? field : field[..equals]).ToString();
            // Decoding the whole URL can turn an escaped data character into a query delimiter.
            foreach (string layer in PercentDecodedForms(name))
            {
                if (IsAccountName(layer))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static string? GetHttpPath(string text)
    {
        if (!text.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
            !text.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        int end = text.AsSpan().IndexOfAny('?', '#');
        string url = end < 0 ? text : text[..end];
        // URI normalization can remove the identifier when a later segment is '..'.
        return Uri.TryCreate(url, new UriCreationOptions { DangerousDisablePathAndQueryCanonicalization = true }, out Uri? uri)
            ? uri.AbsolutePath
            : null;
    }

    private static bool HasAccountPath(ReadOnlySpan<char> path)
    {
        bool followsAccount = false;
        foreach (Range range in path.Split('/'))
        {
            ReadOnlySpan<char> segment = path[range];
            if (followsAccount && !segment.IsEmpty)
            {
                return true;
            }

            followsAccount = segment is "account" or "accounts";
        }

        return false;
    }

    private static bool IsAccountName(ReadOnlySpan<char> name)
    {
        Span<char> normalized = stackalloc char["accountidentifier".Length];
        int length = 0;
        foreach (char character in name)
        {
            if (character is '-' or '_')
            {
                continue;
            }

            if (length == normalized.Length)
            {
                return false;
            }

            normalized[length++] = char.IsAsciiLetterUpper(character) ? (char)(character + ('a' - 'A')) : character;
        }

        return normalized[..length] is "account" or "accountid" or "accountidentifier" or "accountnumber" or
            "userid" or "organizationid" or "subscriptionid";
    }
}

/// <summary>A capture contained data that must stay out of diagnostics and fixture source.</summary>
internal sealed class SensitiveCaptureException() : Exception("Response contains sensitive data.");
