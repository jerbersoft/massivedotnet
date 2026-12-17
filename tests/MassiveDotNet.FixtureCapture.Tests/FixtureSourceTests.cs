using System.Text;
using Xunit;

namespace MassiveDotNet.FixtureCapture.Tests;

/// <summary>Exercises the source syntax the fixture inventory relies on.</summary>
public sealed class FixtureSourceTests
{
    /// <summary>Reads both delimiter lengths, including when the file has a BOM or CRLF.</summary>
    [Theory]
    [InlineData("\n", false)]
    [InlineData("\r\n", true)]
    public void ReadsMultilineRawConstantsWithDifferentDelimiters(string lineEnding, bool bom)
    {
        const string source = """""
                public const string First = """
                    {"x":1}
                    """;

                public const string Second = """"
                    []
                    """";
            """"";

        string text = source.ReplaceLineEndings(lineEnding);
        FixtureSource parsed = FixtureSource.Parse(Encoding.UTF8.GetBytes(bom ? "\uFEFF" + text : text));

        Assert.Equal("{\"x\":1}", parsed.Bodies["First"]);
        Assert.Equal("[]", parsed.Bodies["Second"]);
        Assert.Equal(2, parsed.Bodies.Count);
    }

    /// <summary>Rejects unsupported declarations and refuses to drop or replace a fixture.</summary>
    [Theory]
    [InlineData("    public const string Sample = \"{}\";")]
    [InlineData("    public const string Sample = \"\"\"\n        {}\n        \"\"\";\n    public const string Sample = \"\"\"\n        []\n        \"\"\";")]
    [InlineData("    public const string Sample = \"\"\"\n        {}")]
    [InlineData("    public  const string Sample = \"\"\"\n        {}\n        \"\"\";")]
    [InlineData("    public const\n        string Sample = \"\"\"\n        {}\n        \"\"\";")]
    [InlineData("    public const string Sample = \"\"\"\"\n        {}\n        \"\"\";")]
    [InlineData("    public const string Sample = \"\"\"\n       {}\n        \"\"\";")]
    public void RefusesUnsupportedDuplicateAndUnterminatedConstants(string source)
    {
        FormatException exception = Assert.Throws<FormatException>(() => FixtureSource.Parse(Encoding.UTF8.GetBytes(source)));

        Assert.Equal("Invalid fixture source.", exception.Message);
    }

    /// <summary>Names a fixture whose declaration uses an unsupported string type spelling.</summary>
    [Theory]
    [InlineData("System.String")]
    [InlineData("@string")]
    [InlineData("System.@String")]
    [InlineData("global::System.String")]
    [InlineData("global :: @System . @String")]
    public void RefusesUnsupportedStringTypeSpellings(string type)
    {
        string source = $"    public const {type} UnlistedFixture = \"{{}}\";";

        FormatException exception = Assert.Throws<FormatException>(() => FixtureSource.Parse(Encoding.UTF8.GetBytes(source)));

        Assert.Equal("Unsupported fixture declaration for 'UnlistedFixture'.", exception.Message);
    }

    /// <summary>Preserves line endings inside the logical body and rejects malformed UTF-8.</summary>
    [Fact]
    public void PreservesBodyLineEndingsAndRequiresUtf8()
    {
        const string source = "    public const string Sample = \"\"\"\r\n        [\r\n          1\r\n        ]\r\n        \"\"\";";

        Assert.Equal("[\r\n  1\r\n]", FixtureSource.Parse(Encoding.UTF8.GetBytes(source)).Bodies["Sample"]);
        FormatException exception = Assert.Throws<FormatException>(() => FixtureSource.Parse([0xC3, 0x28]));
        Assert.Equal("Invalid fixture source.", exception.Message);
    }

    /// <summary>Keeps the BOM, comments, semicolon and neighboring bytes across a replacement.</summary>
    [Fact]
    public void ReplacePreservesBomCrlfCommentsAndNeighborBytes()
    {
        const string prefix = "\uFEFF    /// <summary>Café.</summary>\n    public const string First = ";
        const string literal = "\"\"\"\r\n        {\"x\":1}\n        \"\"\"";
        const string suffix = ";\n    /// <summary>Résumé.</summary>\r\n" +
            "    public const string Second = \"\"\"\n        {\"y\":2}\r\n        \"\"\";\n";
        byte[] bytes = Encoding.UTF8.GetBytes(prefix + literal + suffix);
        FixtureSource original = FixtureSource.Parse(bytes);

        byte[] candidate = original.Replace("First", "{\n  \"x\": 3\n}");

        const string replacement = "\"\"\"\r\n        {\r\n          \"x\": 3\r\n        }\r\n        \"\"\"";
        Assert.Equal(Encoding.UTF8.GetBytes(prefix + replacement + suffix), candidate);
        FixtureSource parsed = FixtureSource.Parse(candidate);
        Assert.Equal("{\r\n  \"x\": 3\r\n}", parsed.Bodies["First"]);
        Assert.Equal("{\"y\":2}", parsed.Bodies["Second"]);
    }

    /// <summary>Extends both delimiters when the replacement text contains consecutive quotes.</summary>
    [Fact]
    public void ReplaceUsesOneMoreQuoteThanTheLongestRun()
    {
        const string prefix = "    public const string Sample = ";
        const string suffix = ";\n    // Keep this suffix.\n";
        const string body = "before \"\"\" after";
        FixtureSource source = FixtureSource.Parse(Encoding.UTF8.GetBytes(prefix + "\"\"\"\n        {}\n        \"\"\"" + suffix));

        byte[] candidate = source.Replace("Sample", body);

        Assert.Equal(prefix + "\"\"\"\"\n        " + body + "\n        \"\"\"\"" + suffix, Encoding.UTF8.GetString(candidate));
        Assert.Equal(body, FixtureSource.Parse(candidate).Bodies["Sample"]);
    }
}
