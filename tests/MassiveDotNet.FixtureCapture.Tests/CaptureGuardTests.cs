using System.Text.Json;
using Xunit;

namespace MassiveDotNet.FixtureCapture.Tests;

/// <summary>Verifies that capture safety checks reject secrets before a response is used.</summary>
public sealed class CaptureGuardTests
{
    private const string Key = "fixture-test-token";

    /// <summary>Finds raw, escaped and repeatedly encoded secrets in names and values.</summary>
    [Theory]
    [InlineData("""{"request_id":"fixture-test-token"}""")]
    [InlineData("""{"x":"fixture-test-\u0074oken"}""")]
    [InlineData("""{"x":"fixture-test-%2574oken"}""")]
    [InlineData("""{"x":"https://example.invalid/?%2561piKEY%253Dother"}""")]
    [InlineData("""{"fixture-test-token":1}""")]
    [InlineData("""{"fixture-test-\u00252574oken":1}""")]
    public void RejectsRawEscapedAndEncodedSecrets(string json) => AssertUnsafe(json);

    /// <summary>Scans repeatedly encoded text outside of JSON strings too.</summary>
    [Theory]
    [InlineData("fixture-test-%2574oken")]
    [InlineData("%2561piKEY%253Dother")]
    public void RejectsNestedPercentEscapesInRawText(string text) =>
        AssertRefusal(Assert.Throws<SensitiveCaptureException>(() => CaptureGuard.EnsureRawTextSafe(text, Key)));

    /// <summary>Rejects account-bearing fields while accepting public market identifiers.</summary>
    [Fact]
    public void RejectsAccountIdentifiersAndKeepsPublicIdentifiers()
    {
        AssertUnsafe("""{"x":[{"AcCoUnT_Id":17}]}""");
        AssertUnsafe("""{"account-number":null}""");
        AssertUnsafe("""{"x":"https://example.invalid/a?user_id=1"}""");
        AssertUnsafe("""{"x":"https://example.invalid/accounts/123"}""");
        AssertUnsafe("""{"x":"/a?user_id=1"}""");
        AssertUnsafe("""{"x":"?user_id=1"}""");
        AssertUnsafe("""{"x":"a?%2575ser%255fid=1"}""");

        const string json = """{"ticker":"AAPL","cik":"0000320193","filing_id":"public-filing","request_id":"r","x":"/a?cik=1"}""";
        using JsonDocument document = JsonDocument.Parse(json);
        CaptureGuard.EnsureSafe(document.RootElement, json, Key);
    }

    /// <summary>Keeps original URL boundaries visible when inspecting encoded names and path segments.</summary>
    [Theory]
    [InlineData("""{"x":"a?cik=%23&%2575ser%255fid=1"}""")]
    [InlineData("""{"x":"https://example.invalid/account/123/.."}""")]
    public void DecodingAndUriNormalizationCannotHideAccountIdentifiers(string json) => AssertUnsafe(json);

    private static void AssertUnsafe(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        AssertRefusal(Assert.Throws<SensitiveCaptureException>(() => CaptureGuard.EnsureSafe(document.RootElement, json, Key)));
    }

    private static void AssertRefusal(SensitiveCaptureException exception)
    {
        Assert.Equal("Response contains sensitive data.", exception.Message);
        Assert.Null(exception.InnerException);
    }
}
