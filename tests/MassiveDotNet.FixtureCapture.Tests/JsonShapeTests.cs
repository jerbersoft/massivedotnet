using System.Collections.ObjectModel;
using System.Text;
using System.Text.Json;
using Xunit;

namespace MassiveDotNet.FixtureCapture.Tests;

/// <summary>Verifies comparison of the kinds and member presence observed in JSON samples.</summary>
public sealed class JsonShapeTests
{
    /// <summary>Ignores scalar values, object member order and array length.</summary>
    [Fact]
    public void ValuesOrderAndArrayCountDoNotChangeShape() =>
        Assert.Empty(Compare("""[{"x":1,"b":true},{"x":2,"b":false}]""", """[{"b":false,"x":1.25e2}]"""));

    /// <summary>Unifies item observations through every nested array.</summary>
    [Fact]
    public void ArrayItemsUnifyAcrossEveryRowAndNestedArray()
    {
        const string fixture = """[[{"a":1},{"b":true}]]""";

        Assert.Empty(Compare(fixture, """[[{"a":2}],[{"b":false}]]"""));
        Assert.Empty(Compare(fixture, """[[{"b":false}],[{"a":2}]]"""));
    }

    /// <summary>Reports live additions as advisories and missing fixture fields as drift.</summary>
    [Fact]
    public void ReportsNewAndMissingFieldsWithDifferentSeverity() =>
        Assert.Equal<ShapeFinding>(
            [new("$/new", "NEW", "live field", false), new("$/old", "MISSING", "fixture field absent live", true)],
            Compare("""{"old":1}""", """{"new":1}"""));

    /// <summary>Recognizes a key seen in only some fixture objects as sample variability.</summary>
    [Fact]
    public void ReportsFixtureOptionalKeysAsSampleDifferences() =>
        Assert.Equal(new ShapeFinding("$/*/x", "SAMPLE", "fixture field absent in this sample", false),
            Assert.Single(Compare("""[{"x":1},{"y":true}]""", """[{"y":false}]""")));

    /// <summary>Applies presence allowances to missing fields while checking observed kinds and nulls.</summary>
    [Fact]
    public void PresenceAllowanceKeepsKindAndNullChecks()
    {
        Dictionary<string, string> sampleKeys = new(StringComparer.Ordinal) { ["$/x"] = "Optional member." };
        const string fixture = """{"x":1}""";

        Assert.Equal(new ShapeFinding("$/x", "SAMPLE", "fixture field absent in this sample", false),
            Assert.Single(Compare(fixture, "{}", sampleKeys)));
        Assert.Equal(new ShapeFinding("$/x", "KIND", "fixture Number, live String", true),
            Assert.Single(Compare(fixture, """{"x":"1"}""", sampleKeys)));
        Assert.Equal(new ShapeFinding("$/x", "NULL", "live contains null", true),
            Assert.Single(Compare(fixture, """{"x":null}""", sampleKeys)));
    }

    /// <summary>Tracks explicit null independently of object member presence.</summary>
    [Fact]
    public void ExplicitNullAndMissingPropertyAreDifferent()
    {
        const string missing = """[{"x":1},{}]""";
        const string explicitNull = """[{"x":2},{"x":null}]""";

        Assert.Equal(new ShapeFinding("$/*/x", "NULL", "live contains null", true),
            Assert.Single(Compare(missing, explicitNull)));
        Assert.Equal(new ShapeFinding("$/*/x", "UNOBSERVED", "null absent in this sample", false),
            Assert.Single(Compare(explicitNull, missing)));
    }

    /// <summary>Reports absent evidence for kinds or items at the first unobserved path.</summary>
    [Fact]
    public void NullOnlyAndEmptyArraySupplyNoItemKind() =>
        Assert.Equal<ShapeFinding>(
            [
                new("$/a", "UNOBSERVED", "non-null kind observed on one side", false),
                new("$/a", "UNOBSERVED", "null absent in this sample", false),
                new("$/b/*", "UNOBSERVED", "array items observed on one side", false),
            ],
            Compare("""{"a":null,"b":[]}""", """{"a":2,"b":[{"x":3}]}"""));

    /// <summary>Keeps traversing shared kinds when the full kind sets differ.</summary>
    [Fact]
    public void MixedKindsKeepObjectAndArrayChildren() =>
        Assert.Equal<ShapeFinding>(
            [
                new("$/*", "KIND", "fixture Array, Number, Object, live Array, Object, String", true),
                new("$/*/a", "KIND", "fixture Number, live String", true),
            ],
            Compare("""[{"a":1},[true],4]""", """[{"a":"s"},[false],"s"]"""));

    /// <summary>Compares array items at a node that also observes objects.</summary>
    [Fact]
    public void MixedNodesCompareSharedArrayItems() =>
        Assert.Equal(new ShapeFinding("$/*/*", "KIND", "fixture Boolean, live Number", true),
            Assert.Single(Compare("""[{"a":1},[true]]""", """[{"a":1},[0]]""")));

    /// <summary>Computes field presence across objects at a mixed node and prunes absent branches.</summary>
    [Fact]
    public void MixedNodePresenceCountsOnlyObjects() =>
        Assert.Equal(new ShapeFinding("$/*/x", "MISSING", "fixture field absent live", true),
            Assert.Single(Compare("""[{"x":{"a":1}},[]]""", """[{},[]]""")));

    /// <summary>Escapes reserved segment characters and limits implicit cursor variability to the root.</summary>
    [Fact]
    public void EscapesPathSegmentsAndTreatsOnlyRootNextUrlAsOptional() =>
        Assert.Equal<ShapeFinding>(
            [
                new("$/a~1b~0~2/next_url", "MISSING", "fixture field absent live", true),
                new("$/next_url", "SAMPLE", "fixture field absent in this sample", false),
            ],
            Compare("""{"next_url":"a","a/b~*":{"next_url":"b"}}""", """{"a/b~*":{}}"""));

    /// <summary>Matches exact sample paths after escaping segments and before escaping for display.</summary>
    [Fact]
    public void MatchesSampleKeysBeforeEscapingForDisplay()
    {
        const string path = "$/line\n~1~2~0";
        Dictionary<string, string> sampleKeys = new(StringComparer.OrdinalIgnoreCase)
        {
            [path] = "Optional member.",
            ["$/x"] = "A different member.",
        };

        Assert.Equal<ShapeFinding>(
            [
                new("$/X", "MISSING", "fixture field absent live", true),
                new(path, "SAMPLE", "fixture field absent in this sample", false),
            ],
            Compare("""{"line\n/*~":{"a":1},"X":2}""", "{}", sampleKeys));
    }

    /// <summary>Sorts by the original ordinal path before escaping control characters for display.</summary>
    [Fact]
    public void EscapesRenderedComparisonPathsAfterOrdinalSorting()
    {
        IReadOnlyList<ShapeFinding> findings = Compare("{}", """{"lineA":1,"line\nbreak":2}""");

        Assert.Equal<ShapeFinding>(
            [new("$/line\nbreak", "NEW", "live field", false), new("$/lineA", "NEW", "live field", false)], findings);
        Assert.Equal([@"$/line\nbreak", "$/lineA"], findings.Select(finding => JsonShape.EscapePathForDisplay(finding.Path)));
    }

    /// <summary>Refuses ambiguous member names even inside an array element.</summary>
    [Fact]
    public void RefusesDuplicateJsonMemberNames() =>
        AssertInvalidJson(Encoding.UTF8.GetBytes("""{"r":[{"x":1,"x":"2"}]}"""));

    /// <summary>Requires a single JSON value with strict syntax and ordinally unique decoded names.</summary>
    [Theory]
    [InlineData("""{"x":1,}""")]
    [InlineData("""{/* comment */"x":1}""")]
    [InlineData("{} []")]
    [InlineData("""{"x":1,"\u0078":2}""")]
    public void RefusesInvalidJsonSyntaxAndEscapedDuplicates(string json) =>
        AssertInvalidJson(Encoding.UTF8.GetBytes(json));

    /// <summary>Reports parse failures without echoing any input in the exception.</summary>
    [Theory]
    [InlineData("""{"test-marker":1,"test-marker":2}""")]
    [InlineData("""{"x":test-marker}""")]
    public void ParseFailuresDoNotEchoInput(string json) =>
        AssertInvalidJson(Encoding.UTF8.GetBytes(json), "test-marker");

    /// <summary>Rejects invalid surrogate escapes in names and string values before returning the document.</summary>
    [Theory]
    [InlineData("""{"r":[{"\uD800":0}]}""")]
    [InlineData("""{"r":[{"\uDC00":0}]}""")]
    [InlineData("""{"r":[{"\uDC00\uD800":0}]}""")]
    [InlineData("""{"r":[{"x":"\uD800"}]}""")]
    [InlineData("""{"r":[{"x":"\uDC00"}]}""")]
    [InlineData("""{"r":[{"x":"\uDC00\uD800"}]}""")]
    public void RefusesInvalidSurrogateEscapesInNamesAndValues(string json) =>
        AssertInvalidJson(Encoding.UTF8.GetBytes(json));

    /// <summary>Accepts supplementary characters encoded as a valid surrogate pair.</summary>
    [Fact]
    public void ReadsPairedSurrogateEscapesInNamesAndValues()
    {
        using JsonDocument document = Read("""{"\uD83D\uDE00":"\uD83D\uDE00"}""");

        JsonProperty property = Assert.Single(document.RootElement.EnumerateObject());
        Assert.Equal("\U0001F600", property.Name);
        Assert.Equal("\U0001F600", property.Value.GetString());
    }

    /// <summary>Refuses invalid UTF-8 even inside a string value.</summary>
    [Fact]
    public void RefusesInvalidUtf8InStringValues()
    {
        byte[] utf8 = [(byte)'"', 0xff, (byte)'"'];
        AssertInvalidJson(utf8);
    }

    /// <summary>Accepts 64 levels of nesting and rejects the next level.</summary>
    [Fact]
    public void LimitsJsonDepthTo64()
    {
        string json = new string('[', 64) + "0" + new string(']', 64);
        using JsonDocument document = Read(json);

        Assert.Equal(JsonValueKind.Array, document.RootElement.ValueKind);
        AssertInvalidJson(Encoding.UTF8.GetBytes("[" + json + "]"));
    }

    private static void AssertInvalidJson(ReadOnlyMemory<byte> utf8, string? marker = null)
    {
        JsonException exception = Assert.ThrowsAny<JsonException>(() => JsonShape.Read(utf8).Dispose());
        if (marker is not null)
        {
            Assert.DoesNotContain(marker, exception.Message, StringComparison.Ordinal);
        }

        Assert.Equal("Invalid JSON.", exception.Message);
        Assert.Null(exception.InnerException);
    }

    private static IReadOnlyList<ShapeFinding> Compare(
        string fixture, string live, IReadOnlyDictionary<string, string>? sampleKeys = null)
    {
        using JsonDocument fixtureDocument = Read(fixture);
        using JsonDocument liveDocument = Read(live);
        return JsonShape.Compare(fixtureDocument.RootElement, liveDocument.RootElement,
            sampleKeys ?? ReadOnlyDictionary<string, string>.Empty);
    }

    private static JsonDocument Read(string json) => JsonShape.Read(Encoding.UTF8.GetBytes(json));
}
