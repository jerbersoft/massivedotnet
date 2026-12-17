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

    /// <summary>Accepts a safe fixed point at eight decodes and rejects a ninth change.</summary>
    [Fact]
    public void RequiresAFixedPointWithinEightPercentDecodes()
    {
        CaptureGuard.EnsureRawTextSafe(PercentEscape(8, "78"), Key);

        AssertRefusal(Assert.Throws<SensitiveCaptureException>(
            () => CaptureGuard.EnsureRawTextSafe(PercentEscape(9, "78"), Key)));
    }

    /// <summary>Checks the key on the final allowed decoded form.</summary>
    [Fact]
    public void RejectsAKeyRevealedOnTheEighthPercentDecode()
    {
        string text = "fixture-test-" + PercentEscape(8, "74") + "oken";

        AssertRefusal(Assert.Throws<SensitiveCaptureException>(() => CaptureGuard.EnsureRawTextSafe(text, Key)));
    }

    /// <summary>Bounds decoding after the DOM exposes the initial percent character.</summary>
    [Fact]
    public void RejectsDeeplyNestedPercentEscapesInJsonStrings()
    {
        string escape = PercentEscape(10_000, "78");

        AssertUnsafe($$"""{"x":"\u0025{{escape[1..]}}"}""");
    }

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

    /// <summary>Applies URL account checks to member names after JSON and percent decoding.</summary>
    [Theory]
    [InlineData("""{"https://example.invalid/accounts/123":1}""")]
    [InlineData("""{"https://example.invalid/a?%2575ser%255fid=1":null}""")]
    [InlineData("""{"/a?%2575ser%255fid=1":null}""")]
    [InlineData("""{"https:\u002f\u002fexample.invalid/a%3Fb/%2Faccounts%2F123":1}""")]
    public void RejectsAccountUrlsInMemberNames(string json) => AssertUnsafe(json);

    /// <summary>Keeps original URL boundaries visible when inspecting encoded names and path segments.</summary>
    [Theory]
    [InlineData("""{"x":"a?cik=%23&%2575ser%255fid=1"}""")]
    [InlineData("""{"x":"https://example.invalid/account/123/.."}""")]
    [InlineData("""{"x":"https://example.invalid/a%3Fb/%2Faccounts%2F123"}""")]
    [InlineData("""{"x":"https://example.invalid/a%23b/%252Faccounts%252F123?cursor=public"}""")]
    public void DecodingAndUriNormalizationCannotHideAccountIdentifiers(string json) => AssertUnsafe(json);

    /// <summary>Rejects an account path that moves from URL user info into the path after decoding.</summary>
    [Theory]
    [InlineData("""{"https://example.invalid%2Faccounts%2F123%2F@example.invalid/public":1}""")]
    [InlineData("""{"x":"https://example.invalid%2Faccounts%2F123%2F@example.invalid/public"}""")]
    [InlineData("""{"https%3A%2F%2Fexample.invalid%252Faccounts%252F123%252F%40example.invalid%2Fpublic":1}""")]
    [InlineData("""{"x":"https%3A%2F%2Fexample.invalid%252Faccounts%252F123%252F%40example.invalid%2Fpublic"}""")]
    public void RejectsAccountPathsRevealedByReparsingDecodedUrls(string json) => AssertUnsafe(json);

    private static string PercentEscape(int layers, string hex) =>
        "%" + string.Concat(Enumerable.Repeat("25", layers - 1)) + hex;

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
