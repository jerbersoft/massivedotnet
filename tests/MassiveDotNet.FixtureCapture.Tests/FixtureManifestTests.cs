using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.Json;
using Xunit;

namespace MassiveDotNet.FixtureCapture.Tests;

/// <summary>Guards the manifest schema and verifies it against the current checkout.</summary>
public sealed class FixtureManifestTests
{
    private const string EnabledRow = """{"name":"Sample","target":"/a","plan":"any","refresh":true}""";

    /// <summary>Accounts for each constant even when either input changes locally.</summary>
    [Fact]
    public void ManifestCoversEveryRestFixture()
    {
        string repositoryRoot = FindRepositoryRoot();
        byte[] source = File.ReadAllBytes(Path.Combine(repositoryRoot, "tests", "MassiveDotNet.Rest.Tests", "Fixtures.cs"));
        string manifest = File.ReadAllText(Path.Combine(repositoryRoot, "tools", "MassiveDotNet.FixtureCapture", "fixtures.json"));
        IReadOnlyList<FixtureEntry> rows = FixtureManifest.Load(manifest);
        FixtureSource fixtures = FixtureSource.Parse(source);

        string[] compiledNames = ReadCompiledFixtureNames();
        AssertSameNames(compiledNames, fixtures.Bodies.Keys, "FixtureSource");
        AssertSameNames(compiledNames, rows.Select(row => row.Name), "The fixture manifest");
        FixtureManifest.RequireCoverage(rows, fixtures.Bodies.Keys);

        FixtureEntry[] incompleteRows = rows.Where(row => row.Name != "ReferenceSecFiling").ToArray();
        FormatException missingRow = Assert.Throws<FormatException>(() => FixtureManifest.RequireCoverage(incompleteRows, fixtures.Bodies.Keys));
        Assert.Equal("Fixture manifest does not match Fixtures.cs.", missingRow.Message);

        string sourceText = Encoding.UTF8.GetString(source);
        const string declaration = "    public const string UnlistedFixture = \"\"\"\n        {}\n        \"\"\";\n";
        string extendedSource = sourceText.Insert(sourceText.LastIndexOf('}'), declaration);
        FixtureSource extended = FixtureSource.Parse(Encoding.UTF8.GetBytes(extendedSource));
        FormatException addedFixture = Assert.Throws<FormatException>(() => FixtureManifest.RequireCoverage(rows, extended.Bodies.Keys));
        Assert.Equal("Fixture manifest does not match Fixtures.cs.", addedFixture.Message);
    }

    /// <summary>Rejects duplicate fields, unknown fields and combinations the schema forbids.</summary>
    [Theory]
    [InlineData(EnabledRow + "," + EnabledRow, 1)]
    [InlineData("""{"name":"Sample","name":"Sample","reason":"Disabled."}""", 1)]
    [InlineData(EnabledRow, 2)]
    [InlineData("""{"name":"Sample","target":"/a","plan":"any","refresh":false}""", 1)]
    [InlineData("""{"name":"Sample","reason":"Disabled.","target":"/a"}""", 1)]
    [InlineData("""{"name":"Sample","reason":"Disabled.","extra":true}""", 1)]
    [InlineData("""{"name":"Sample","reason":" \t "}""", 1)]
    [InlineData("""{"name":"Sample","target":"/a","plan":"any","refresh":true,"refreshReason":"Pinned."}""", 1)]
    [InlineData("""{"name":"Sample","target":"/a","plan":"free","refresh":true}""", 1)]
    [InlineData("""{"name":"Bad Name","reason":"Disabled."}""", 1)]
    public void RejectsIncompleteRowsAndDuplicateNames(string rows, int version) =>
        AssertInvalidManifest($$"""{"version":{{version}},"fixtures":[{{rows}}]}""");

    /// <summary>Refuses control characters in both reasons that can appear on a skip line.</summary>
    [Theory]
    [InlineData("""{"name":"Sample","reason":"First\nsecond."}""")]
    [InlineData("""{"name":"Sample","reason":"First\rsecond."}""")]
    [InlineData("""{"name":"Sample","reason":"First\tsecond."}""")]
    [InlineData("""{"name":"Sample","target":"/a","plan":"any","refresh":false,"refreshReason":"First\nsecond."}""")]
    [InlineData("""{"name":"Sample","target":"/a","plan":"any","refresh":false,"refreshReason":"First\rsecond."}""")]
    [InlineData("""{"name":"Sample","target":"/a","plan":"any","refresh":false,"refreshReason":"First\tsecond."}""")]
    public void RejectsControlCharactersInSkipReasons(string row) =>
        AssertInvalidManifest($$"""{"version":1,"fixtures":[{{row}}]}""");

    /// <summary>Rejects ambiguous or credential-bearing targets at every decoding layer.</summary>
    [Theory]
    [InlineData("https://example.invalid/a")]
    [InlineData("//example.invalid/a")]
    [InlineData("/%252Fexample.invalid/a")]
    [InlineData("/%5Ca")]
    [InlineData("/%2E%2E/a")]
    [InlineData("/a%3Fb/%2e%2e/c")]
    [InlineData("/a#fragment")]
    [InlineData("/a?%2561piKey=x")]
    [InlineData("/a%3Fb?%61piKey=x")]
    [InlineData("/a%3Fb?%2563ursor%2526tail=x")]
    [InlineData("/a?CuRsOr=x")]
    [InlineData("/a?x=%q0")]
    [InlineData("/a?x=%25q0")]
    [InlineData("/a?x=%255C")]
    [InlineData("/a?x=%2520")]
    [InlineData("/a?x=%250A")]
    [InlineData("/a?x=%2523fragment")]
    public void RejectsTargetsThatCanChangeOriginOrCarryCredentials(string target) =>
        AssertInvalidManifest(ManifestWithEnabledRow(target, ""));

    /// <summary>Keeps the escaped spelling after validating its decoded forms.</summary>
    [Fact]
    public void PreservesTheValidatedEscapedTarget()
    {
        const string target = "/v3/reference/options/contracts/O%3AAAPL211119C00085000?as_of=2021-11-01";

        FixtureEntry entry = Assert.Single(FixtureManifest.Load(ManifestWithEnabledRow(target, "")));

        Assert.Equal(target, entry.Target);
    }

    /// <summary>Distinguishes JSON Pointer object keys and array indices.</summary>
    [Fact]
    public void ValidatesAndResolvesSampleArrayPointers()
    {
        using JsonDocument objects = JsonDocument.Parse("""{"a/b":{"~key":[[],[1]]},"*":[],"":[]}""");
        AssertResolves(objects.RootElement, "", objects.RootElement.GetRawText());
        AssertResolves(objects.RootElement, "/a~1b/~0key/1", "[1]");
        AssertResolves(objects.RootElement, "/*", "[]");
        AssertResolves(objects.RootElement, "/", "[]");

        using JsonDocument arrays = JsonDocument.Parse("[[1]]");
        AssertResolves(arrays.RootElement, "/0", "[1]");
        foreach (string pointer in new[] { "/00", "/-", "/1", "/2147483648", "/-1", "/*", "/0/0/property" })
        {
            Assert.True(SamplePointer.IsValid(pointer), pointer);
            Assert.False(SamplePointer.TryResolve(arrays.RootElement, pointer, out _), pointer);
        }

        foreach (string pointer in new[] { "results", "#/results", "/a~2b", "/a~" })
        {
            Assert.False(SamplePointer.IsValid(pointer), pointer);
            Assert.False(SamplePointer.TryResolve(objects.RootElement, pointer, out _), pointer);
            AssertInvalidManifest(ManifestWithEnabledRow("/a", $"\"sampleArray\":\"{pointer}\","));
        }
    }

    /// <summary>Validates comparison paths independently of JSON Pointers.</summary>
    [Theory]
    [InlineData("""{"$":"Root."}""")]
    [InlineData("""{"/results":"Pointer."}""")]
    [InlineData("""{"$/results/a*b":"Unescaped member name."}""")]
    [InlineData("""{"$/results/~3":"Invalid escape."}""")]
    [InlineData("""{"$/results":"Duplicate.","$/results":"Duplicate."}""")]
    [InlineData("""{"$/results":" \t "}""")]
    public void RejectsInvalidSampleKeys(string keys) =>
        AssertInvalidManifest(ManifestWithEnabledRow("/a", $"\"sampleKeys\":{keys},"));

    /// <summary>Loads sample metadata with wildcard and escaped property segments.</summary>
    [Fact]
    public void LoadsSampleMetadata()
    {
        const string fields = """ "sampleArray":"/results", "sampleKeys":{"$/results/*/a~0~1~2":"Optional member."}, """;

        FixtureEntry entry = Assert.Single(FixtureManifest.Load(ManifestWithEnabledRow("/a", fields)));

        Assert.Equal("/results", entry.SampleArray);
        Assert.Equal("Optional member.", entry.SampleKeys["$/results/*/a~0~1~2"]);
    }

    private static void AssertResolves(JsonElement root, string pointer, string expected)
    {
        Assert.True(SamplePointer.IsValid(pointer), pointer);
        Assert.True(SamplePointer.TryResolve(root, pointer, out JsonElement value), pointer);
        Assert.Equal(expected, value.GetRawText());
    }

    private static void AssertInvalidManifest(string json)
    {
        FormatException exception = Assert.Throws<FormatException>(() => FixtureManifest.Load(json));
        Assert.Equal("Invalid fixture manifest.", exception.Message);
    }

    private static string ManifestWithEnabledRow(string target, string optionalFields) =>
        $$"""{"version":1,"fixtures":[{"name":"Sample","target":"{{target}}","plan":"any",{{optionalFields}}"refresh":true}]}""";

    private static string[] ReadCompiledFixtureNames()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "fixture-metadata", "MassiveDotNet.Rest.Tests.dll");
        using FileStream assembly = File.OpenRead(path);
        using PEReader pe = new(assembly);
        MetadataReader metadata = pe.GetMetadataReader();
        TypeDefinition fixtures = metadata.TypeDefinitions.Select(metadata.GetTypeDefinition).Single(type =>
            metadata.StringComparer.Equals(type.Namespace, "MassiveDotNet.Rest.Tests") &&
            metadata.StringComparer.Equals(type.Name, "Fixtures"));

        return fixtures.GetFields()
            .Select(metadata.GetFieldDefinition)
            .Where(field => IsPublicStringConstant(metadata, field))
            .Select(field => metadata.GetString(field.Name))
            .ToArray();
    }

    private static bool IsPublicStringConstant(MetadataReader metadata, FieldDefinition field)
    {
        const FieldAttributes mask = FieldAttributes.FieldAccessMask | FieldAttributes.Literal;
        if ((field.Attributes & mask) != (FieldAttributes.Public | FieldAttributes.Literal))
        {
            return false;
        }

        BlobReader signature = metadata.GetBlobReader(field.Signature);
        return signature.ReadSignatureHeader().Kind == SignatureKind.Field &&
            signature.ReadSignatureTypeCode() == SignatureTypeCode.String;
    }

    private static void AssertSameNames(IEnumerable<string> expected, IEnumerable<string> actual, string source)
    {
        string[] missing = expected.Except(actual, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        string[] extra = actual.Except(expected, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        Assert.True(missing.Length == 0 && extra.Length == 0,
            $"{source} is missing [{string.Join(", ", missing)}] and adds [{string.Join(", ", extra)}].");
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "MassiveDotNet.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException("Could not locate the repository root (MassiveDotNet.slnx).");
    }
}
