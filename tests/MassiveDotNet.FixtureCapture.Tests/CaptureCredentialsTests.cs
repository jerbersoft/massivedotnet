using Xunit;

namespace MassiveDotNet.FixtureCapture.Tests;

/// <summary>Verifies local credential precedence, parsing and diagnostics with synthetic inputs.</summary>
public sealed class CaptureCredentialsTests
{
    /// <summary>Checks each environment variable before looking for its first named fallback.</summary>
    [Fact]
    public void EnvironmentWinsAndFallbackUsesOnlyNamedAssignments()
    {
        static string[] Settings() =>
            ["# MASSIVE_API_KEY=ignored", "OTHER=value", "massive_api_key=ignored",
                " MASSIVE_API_KEY = 'from-settings' ", "MASSIVE_API_KEY=ignored", "MASSIVE_PLAN=\"BuSiNeSs\""];

        CaptureCredentials mixed = new(name => name == "MASSIVE_API_KEY" ? " from-env " : null, Settings);
        Assert.Equal("from-env", mixed.RequireKey());
        Assert.Equal("business", mixed.ResolvePlan());

        CaptureCredentials fallback = new(_ => "  ", Settings);
        Assert.Equal("from-settings", fallback.RequireKey());

        CaptureCredentials environmentOnly = new(name => name == "MASSIVE_API_KEY" ? "from-env" : " PERSONAL ",
            () => throw new InvalidOperationException("Settings were read."));
        Assert.Equal("from-env", environmentOnly.RequireKey());
        Assert.Equal("personal", environmentOnly.ResolvePlan());
    }

    /// <summary>Reads and enumerates the settings source once even when assignments are blank.</summary>
    [Fact]
    public void ReadsSettingsOnceAndTreatsBlankAssignmentsAsAbsent()
    {
        int calls = 0;
        int enumerations = 0;
        CaptureCredentials credentials = new(_ => " ", () =>
        {
            calls++;
            return SettingsLines();
        });

        Assert.Equal("personal", credentials.ResolvePlan());
        Assert.Equal("MASSIVE_API_KEY is required.", Assert.Throws<CaptureCredentialsException>(credentials.RequireKey).Message);
        Assert.Equal("personal", credentials.ResolvePlan());
        Assert.Equal("MASSIVE_API_KEY is required.", Assert.Throws<CaptureCredentialsException>(credentials.RequireKey).Message);
        Assert.Equal(1, calls);
        Assert.Equal(1, enumerations);

        IEnumerable<string> SettingsLines()
        {
            enumerations++;
            yield return "MASSIVE_API_KEY='  '";
            yield return "MASSIVE_PLAN=";
            yield return "MASSIVE_API_KEY=ignored";
        }
    }

    /// <summary>Reports validation failures without including their inputs.</summary>
    [Fact]
    public void MissingAndInvalidCredentialsHaveFixedMessages()
    {
        CaptureCredentials missing = new(_ => null, () => []);
        Assert.Equal("personal", missing.ResolvePlan());
        Assert.Equal("MASSIVE_API_KEY is required.", Assert.Throws<CaptureCredentialsException>(missing.RequireKey).Message);

        CaptureCredentials invalid = new(name => name == "MASSIVE_API_KEY" ? "bad key" : "test-invalid-plan", () => []);
        Assert.Equal("MASSIVE_API_KEY has an invalid Bearer token format.",
            Assert.Throws<CaptureCredentialsException>(invalid.RequireKey).Message);
        Assert.Equal("MASSIVE_PLAN must be personal or business.",
            Assert.Throws<CaptureCredentialsException>(invalid.ResolvePlan).Message);
    }

    /// <summary>Leaves unmatched or mismatched quotes in fallback values for validation.</summary>
    [Fact]
    public void DoesNotTrimUnmatchedQuotes()
    {
        CaptureCredentials credentials = new(_ => null,
            () => ["MASSIVE_API_KEY='fixture-test-token", "MASSIVE_PLAN='business\""]);

        Assert.Equal("MASSIVE_API_KEY has an invalid Bearer token format.",
            Assert.Throws<CaptureCredentialsException>(credentials.RequireKey).Message);
        Assert.Equal("MASSIVE_PLAN must be personal or business.",
            Assert.Throws<CaptureCredentialsException>(credentials.ResolvePlan).Message);
    }

    /// <summary>Accepts the RFC 6750 alphabet and preserves padding in a fallback assignment.</summary>
    [Fact]
    public void AcceptsBearerAlphabetAndTrailingPadding()
    {
        CaptureCredentials credentials = new(_ => null, () => ["MASSIVE_API_KEY='AZaz09-._~+/=='"]);

        Assert.Equal("AZaz09-._~+/==", credentials.RequireKey());
    }

    /// <summary>Requires an ASCII token followed only by optional padding.</summary>
    [Theory]
    [InlineData("==")]
    [InlineData("a=b")]
    [InlineData("é")]
    public void RejectsInvalidBearerCharactersAndPadding(string value)
    {
        CaptureCredentials credentials = new(_ => value, () => []);

        Assert.Equal("MASSIVE_API_KEY has an invalid Bearer token format.",
            Assert.Throws<CaptureCredentialsException>(credentials.RequireKey).Message);
    }
}
