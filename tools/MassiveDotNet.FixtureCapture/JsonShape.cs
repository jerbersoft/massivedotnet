using System.Text.Json;
using System.Text.Unicode;

namespace MassiveDotNet.FixtureCapture;

/// <summary>A drift or advisory at a comparison path before escaping for display.</summary>
internal sealed record ShapeFinding(string Path, string Code, string Detail, bool IsDrift);

/// <summary>Compares the kinds and member presence observed in two JSON samples.</summary>
internal static class JsonShape
{
    private const string InvalidJsonMessage = "Invalid JSON.";

    /// <summary>Reads one UTF-8 JSON value with valid string contents and unique object members.</summary>
    /// <returns>The document, which the caller disposes.</returns>
    internal static JsonDocument Read(ReadOnlyMemory<byte> utf8)
    {
        if (!Utf8.IsValid(utf8.Span))
        {
            throw new JsonException(InvalidJsonMessage);
        }

        JsonDocument? document = null;
        try
        {
            document = JsonDocument.Parse(utf8, new JsonDocumentOptions
            {
                AllowDuplicateProperties = false,
                MaxDepth = 64,
            });

            // The DOM can defer decoding string escapes until they are accessed.
            ValidateDecodedText(document.RootElement);
            return document;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            document?.Dispose();
            // Parser and decoder exceptions can include input before the capture guard sees it.
            throw new JsonException(InvalidJsonMessage);
        }
    }

    /// <summary>Returns findings ordered by original path, code and detail using ordinal comparison.</summary>
    internal static IReadOnlyList<ShapeFinding> Compare(
        JsonElement fixture, JsonElement live, IReadOnlyDictionary<string, string> sampleKeys)
    {
        ShapeNode fixtureShape = new();
        fixtureShape.Observe(fixture);
        ShapeNode liveShape = new();
        liveShape.Observe(live);

        List<ShapeFinding> findings = [];
        CompareNodes(fixtureShape, liveShape, "$", sampleKeys.Keys.ToHashSet(StringComparer.Ordinal), findings);
        return findings.OrderBy(finding => finding.Path, StringComparer.Ordinal)
            .ThenBy(finding => finding.Code, StringComparer.Ordinal)
            .ThenBy(finding => finding.Detail, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>JSON-escapes a comparison path for display without adding quotes.</summary>
    internal static string EscapePathForDisplay(string path) => JsonEncodedText.Encode(path).ToString();

    private static void ValidateDecodedText(JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (JsonProperty property in value.EnumerateObject())
                {
                    _ = property.Name;
                    ValidateDecodedText(property.Value);
                }

                break;
            case JsonValueKind.Array:
                foreach (JsonElement item in value.EnumerateArray())
                {
                    ValidateDecodedText(item);
                }

                break;
            case JsonValueKind.String:
                _ = value.GetString();
                break;
        }
    }

    private static void CompareNodes(
        ShapeNode fixture, ShapeNode live, string path, HashSet<string> sampleKeys, List<ShapeFinding> findings)
    {
        CompareKinds(fixture, live, path, findings);
        CompareMembers(fixture, live, path, sampleKeys, findings);

        if (fixture.Items is not { } fixtureItems || live.Items is not { } liveItems)
        {
            return;
        }

        string itemPath = path + "/*";
        if (fixtureItems.HasObservations && liveItems.HasObservations)
        {
            CompareNodes(fixtureItems, liveItems, itemPath, sampleKeys, findings);
        }
        else if (fixtureItems.HasObservations != liveItems.HasObservations)
        {
            findings.Add(new(itemPath, "UNOBSERVED", "array items observed on one side", false));
        }
    }

    private static void CompareKinds(ShapeNode fixture, ShapeNode live, string path, List<ShapeFinding> findings)
    {
        bool newNull = live.HasNull && !fixture.HasNull;
        if (newNull)
        {
            findings.Add(new(path, "NULL", "live contains null", true));
        }
        else if (fixture.HasNull && !live.HasNull)
        {
            findings.Add(new(path, "UNOBSERVED", "null absent in this sample", false));
        }

        bool fixtureHasKinds = fixture.Kinds.Count > 0;
        bool liveHasKinds = live.Kinds.Count > 0;
        if (fixtureHasKinds && liveHasKinds && !fixture.Kinds.SetEquals(live.Kinds))
        {
            findings.Add(new(path, "KIND", $"fixture {DescribeKinds(fixture.Kinds)}, live {DescribeKinds(live.Kinds)}", true));
        }
        else if (fixtureHasKinds != liveHasKinds && !newNull)
        {
            findings.Add(new(path, "UNOBSERVED", "non-null kind observed on one side", false));
        }
    }

    private static void CompareMembers(
        ShapeNode fixture, ShapeNode live, string path, HashSet<string> sampleKeys, List<ShapeFinding> findings)
    {
        if (fixture.Members is not { } fixtureMembers || live.Members is not { } liveMembers)
        {
            return;
        }

        foreach ((string name, MemberShape member) in fixtureMembers)
        {
            string memberPath = AppendMember(path, name);
            if (liveMembers.TryGetValue(name, out MemberShape? liveMember))
            {
                CompareNodes(member.Value, liveMember.Value, memberPath, sampleKeys, findings);
            }
            else if (member.PresenceCount < fixture.ObjectCount || memberPath == "$/next_url" || sampleKeys.Contains(memberPath))
            {
                findings.Add(new(memberPath, "SAMPLE", "fixture field absent in this sample", false));
            }
            else
            {
                findings.Add(new(memberPath, "MISSING", "fixture field absent live", true));
            }
        }

        foreach (string name in liveMembers.Keys)
        {
            if (!fixtureMembers.ContainsKey(name))
            {
                findings.Add(new(AppendMember(path, name), "NEW", "live field", false));
            }
        }
    }

    private static string DescribeKinds(HashSet<Kind> kinds) =>
        string.Join(", ", kinds.Select(kind => kind.ToString()).Order(StringComparer.Ordinal));

    private static string AppendMember(string path, string name) =>
        path + "/" + name.Replace("~", "~0", StringComparison.Ordinal)
            .Replace("/", "~1", StringComparison.Ordinal).Replace("*", "~2", StringComparison.Ordinal);

    private enum Kind
    {
        Array,
        Boolean,
        Number,
        Object,
        String,
    }

    private sealed class ShapeNode
    {
        internal HashSet<Kind> Kinds { get; } = [];
        internal bool HasNull { get; private set; }
        internal int ObjectCount { get; private set; }
        internal Dictionary<string, MemberShape>? Members { get; private set; }
        internal ShapeNode? Items { get; private set; }
        internal bool HasObservations => HasNull || Kinds.Count > 0;

        internal void Observe(JsonElement value)
        {
            switch (value.ValueKind)
            {
                case JsonValueKind.Object:
                    Kinds.Add(Kind.Object);
                    ObserveObject(value);
                    break;
                case JsonValueKind.Array:
                    Kinds.Add(Kind.Array);
                    ShapeNode items = Items ??= new();
                    foreach (JsonElement item in value.EnumerateArray())
                    {
                        items.Observe(item);
                    }

                    break;
                case JsonValueKind.Number:
                    Kinds.Add(Kind.Number);
                    break;
                case JsonValueKind.String:
                    Kinds.Add(Kind.String);
                    break;
                case JsonValueKind.True:
                case JsonValueKind.False:
                    Kinds.Add(Kind.Boolean);
                    break;
                case JsonValueKind.Null:
                    HasNull = true;
                    break;
            }
        }

        private void ObserveObject(JsonElement value)
        {
            ObjectCount++;
            Dictionary<string, MemberShape> members = Members ??= new(StringComparer.Ordinal);
            foreach (JsonProperty property in value.EnumerateObject())
            {
                string name = property.Name;
                if (!members.TryGetValue(name, out MemberShape? member))
                {
                    member = new();
                    members.Add(name, member);
                }

                member.PresenceCount++;
                member.Value.Observe(property.Value);
            }
        }
    }

    private sealed class MemberShape
    {
        internal int PresenceCount { get; set; }
        internal ShapeNode Value { get; } = new();
    }
}
