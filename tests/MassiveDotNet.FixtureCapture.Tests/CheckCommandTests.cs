using System.Net;
using Xunit;

namespace MassiveDotNet.FixtureCapture.Tests;

/// <summary>Exercises the check command through its filesystem, credential and HTTP boundaries.</summary>
public sealed class CheckCommandTests
{
    private const string Usage = "Usage:\n  FixtureCapture check [--fixture NAME]\n  FixtureCapture refresh --fixture NAME\n";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Reports an extra live field without treating a changed value as drift or writing the source.</summary>
    [Fact]
    public async Task CheckReportsAdvisoryFieldsAndLeavesTheSourceUntouched()
    {
        using CommandWorkspace workspace = new()
        {
            Respond = (_, _) => Task.FromResult(CommandWorkspace.JsonResponse("""{"x":2,"z":true}""")),
        };
        byte[] original = await File.ReadAllBytesAsync(workspace.SourcePath, Ct);

        Assert.Equal(0, await workspace.RunAsync("check"));

        AssertOutput(workspace, "OK Sample", "  NEW $/z - live field", "Checked 1, drift 0, skipped 0, errors 0.");
        Assert.Empty(workspace.Error.ToString());
        Assert.Equal(original, await File.ReadAllBytesAsync(workspace.SourcePath, Ct));
    }

    /// <summary>Uses exit 1 for kind drift when every request completed.</summary>
    [Fact]
    public async Task CheckReturnsOneForAChangedKind()
    {
        using CommandWorkspace workspace = new()
        {
            Respond = (_, _) => Task.FromResult(CommandWorkspace.JsonResponse("""{"x":"1"}""")),
        };

        Assert.Equal(1, await workspace.RunAsync("check"));

        AssertOutput(workspace, "DRIFT Sample", "  KIND $/x - fixture Number, live String",
            "Checked 1, drift 1, skipped 0, errors 0.");
        Assert.Empty(workspace.Error.ToString());
    }

    /// <summary>Checks later rows after a refusal and gives errors precedence over drift.</summary>
    [Fact]
    public async Task CheckContinuesAfterRequestErrorsAndSortsRows()
    {
        using CommandWorkspace workspace = new(new("Zulu"), new("Alpha"), new("Other"))
        {
            Respond = (request, _) => Task.FromResult(request.RequestUri!.AbsolutePath switch
            {
                "/alpha" => new HttpResponseMessage(HttpStatusCode.Forbidden),
                "/other" => CommandWorkspace.JsonResponse("""{"x":"1"}"""),
                "/zulu" => CommandWorkspace.JsonResponse("""{"x":1}"""),
                _ => throw new InvalidOperationException("Unexpected fixture target."),
            }),
        };

        Assert.Equal(2, await workspace.RunAsync("check"));

        AssertOutput(workspace, "ERROR Alpha - HTTP 403.", "DRIFT Other", "  KIND $/x - fixture Number, live String",
            "OK Zulu", "Checked 2, drift 1, skipped 0, errors 1.");
        Assert.Equal(["/alpha", "/other", "/zulu"], workspace.Requests.Select(request => request.Uri.AbsolutePath));
        Assert.Equal(1, workspace.HandlerCalls);
        Assert.Empty(workspace.Error.ToString());
    }

    /// <summary>Reports both skip reasons and only fetches the eligible row.</summary>
    [Fact]
    public async Task CheckSkipsExcludedRowsAndRowsOnTheOtherPlan()
    {
        using CommandWorkspace workspace = new(new("Sample"), new("Disabled", Reason: "Derived page."),
            new("Other", Plan: "business"));

        Assert.Equal(0, await workspace.RunAsync("check"));

        AssertOutput(workspace, "SKIP Disabled - Derived page.", "SKIP Other - Requires MASSIVE_PLAN=business.",
            "OK Sample", "Checked 1, drift 0, skipped 2, errors 0.");
        Assert.Equal("/sample", Assert.Single(workspace.Requests).Uri.AbsolutePath);

        using CommandWorkspace selected = new(new("Sample"), new("Other", Plan: "business"));
        Assert.Equal(2, await selected.RunAsync("check", "--fixture", "Other"));
        AssertOutput(selected, "SKIP Other - Requires MASSIVE_PLAN=business.", "Checked 0, drift 0, skipped 1, errors 0.");
        Assert.Empty(selected.Requests);
    }

    /// <summary>Prints one line per selected fixture and refuses a reason that would add another line.</summary>
    [Fact]
    public async Task CheckKeepsSkipReasonsToOneLine()
    {
        using CommandWorkspace valid = new(new("Sample"), new("Disabled", Reason: "Derived page."));

        Assert.Equal(0, await valid.RunAsync("check"));
        AssertOutput(valid, "SKIP Disabled - Derived page.", "OK Sample", "Checked 1, drift 0, skipped 1, errors 0.");
        Assert.Empty(valid.Error.ToString());

        using CommandWorkspace invalid = new(new("Sample"), new("Disabled", Reason: "Derived page.\nExtra line."));

        int exitCode = await invalid.RunAsync("check");

        Assert.Empty(invalid.Output.ToString());
        Assert.Equal(2, exitCode);
        Assert.Equal("Invalid fixture manifest.\n", invalid.Error.ToString());
        Assert.Empty(invalid.EnvironmentCalls);
        Assert.Equal(0, invalid.HandlerCalls);
    }

    /// <summary>Redacts the active key even when a skip sorts before the first fetch.</summary>
    [Theory]
    [InlineData("Uses fixture-test-token.", "Uses ***.")]
    [InlineData("Uses fixture-test-%2574oken.", "***")]
    [InlineData("Uses fixture-test-token and fixture-test-%2574oken.", "***")]
    public async Task CheckRedactsEarlySkipsBeforeWriting(string reason, string redacted)
    {
        using CommandWorkspace workspace = new(new("Sample"), new("Alpha", Reason: reason));

        Assert.Equal(0, await workspace.RunAsync("check"));

        AssertOutput(workspace, $"SKIP Alpha - {redacted}", "OK Sample", "Checked 1, drift 0, skipped 1, errors 0.");
        Assert.Single(workspace.Requests);
        AssertKeyHidden(workspace);
    }

    /// <summary>Resolves an optional key for redaction even when no row will be fetched.</summary>
    [Theory]
    [InlineData("Uses fixture-test-token.", "Uses ***.", false)]
    [InlineData("Uses fixture-test-%74oken.", "***", true)]
    public async Task CheckRedactsReasonsWhenEveryRowIsSkipped(string reason, string redacted, bool fromSettings)
    {
        using CommandWorkspace workspace = new(new CommandWorkspace.Fixture("Sample", Reason: reason))
        {
            Environment = name => name == "MASSIVE_API_KEY" && !fromSettings ? CommandWorkspace.Key : null,
            Settings = () => [$"MASSIVE_API_KEY={CommandWorkspace.Key}"],
        };

        Assert.Equal(2, await workspace.RunAsync("check"));

        AssertOutput(workspace, $"SKIP Sample - {redacted}", "Checked 0, drift 0, skipped 1, errors 0.");
        Assert.Empty(workspace.Error.ToString());
        Assert.Empty(workspace.Requests);
        Assert.Equal(0, workspace.HandlerCalls);
        Assert.Equal(["MASSIVE_API_KEY"], workspace.EnvironmentCalls);
        Assert.Equal(fromSettings ? 1 : 0, workspace.SettingsCalls);
        AssertKeyHidden(workspace);
    }

    /// <summary>Refuses a credential-bearing target before sending it to the transport.</summary>
    [Theory]
    [InlineData("/sample/fixture-test-token")]
    [InlineData("/sample/fixture-test-%74oken")]
    [InlineData("/sample?search=fixture-test-token")]
    [InlineData("/sample?search=fixture-test-%2574oken")]
    public async Task CheckRefusesTheActiveKeyInTheRequestTarget(string target)
    {
        using CommandWorkspace workspace = new();
        string manifest = await File.ReadAllTextAsync(workspace.ManifestPath, Ct);
        await File.WriteAllTextAsync(workspace.ManifestPath, manifest.Replace("/sample", target, StringComparison.Ordinal), Ct);

        int exitCode = await workspace.RunAsync("check");

        Assert.Empty(workspace.Requests);
        Assert.Equal(2, exitCode);
        AssertOutput(workspace, "ERROR Sample - Response contains sensitive data.", "Checked 0, drift 0, skipped 0, errors 1.");
        Assert.Empty(workspace.Error.ToString());
        AssertKeyHidden(workspace);
    }

    /// <summary>Renders one line per path and keeps the order of the original, unescaped paths.</summary>
    [Fact]
    public async Task CheckRendersComparisonPathsAsSingleJsonEscapedLines()
    {
        using CommandWorkspace workspace = new(new CommandWorkspace.Fixture("Sample", "{}"))
        {
            Respond = (_, _) => Task.FromResult(CommandWorkspace.JsonResponse("""{"lineA":1,"line\nbreak":2}""")),
        };

        Assert.Equal(0, await workspace.RunAsync("check"));

        AssertOutput(workspace, "OK Sample", "  NEW $/line\\nbreak - live field", "  NEW $/lineA - live field",
            "Checked 1, drift 0, skipped 0, errors 0.");
    }

    /// <summary>Refuses an empty live sample whose item shape cannot be observed.</summary>
    [Fact]
    public async Task AnEmptyLiveSampleCannotReportACleanShape()
    {
        using CommandWorkspace workspace = new(new CommandWorkspace.Fixture("Sample", """{"results":[{"x":1}]}""", SampleArray: "/results"))
        {
            Respond = (_, _) => Task.FromResult(CommandWorkspace.JsonResponse("""{"results":[]}""")),
        };

        Assert.Equal(2, await workspace.RunAsync("check"));

        AssertOutput(workspace, "ERROR Sample - Empty response sample.", "Checked 0, drift 0, skipped 0, errors 1.");
        Assert.Empty(workspace.Error.ToString());
    }

    /// <summary>Rejects a fixture sample pointer that resolves to an empty array before sending a request.</summary>
    [Fact]
    public async Task RejectsAConfiguredArrayPointerWithNoFixtureItems()
    {
        using CommandWorkspace workspace = new(new CommandWorkspace.Fixture("Sample", """{"results":[]}""", SampleArray: "/results"));

        Assert.Equal(2, await workspace.RunAsync("check"));

        Assert.Equal("Invalid fixture manifest.\n", workspace.Error.ToString());
        Assert.Empty(workspace.Requests);
    }

    /// <summary>Aborts without fetching the earlier valid row if a later eligible row fails preflight.</summary>
    [Theory]
    [InlineData("{", null, "Invalid fixture source.")]
    [InlineData("""{"results":[]}""", "/results", "Invalid fixture manifest.")]
    public async Task CheckPreflightsEveryEligibleFixtureBeforeTheFirstRequest(string body, string? sampleArray, string diagnostic)
    {
        using CommandWorkspace workspace = new(new("Alpha"), new("Zulu", body, SampleArray: sampleArray));

        Assert.Equal(2, await workspace.RunAsync("check"));

        AssertStartupFailure(workspace, diagnostic);
        Assert.Equal(["MASSIVE_PLAN"], workspace.EnvironmentCalls);
    }

    /// <summary>Uses fixed diagnostics for untrusted arguments and response content.</summary>
    [Theory]
    [InlineData(new[] { "check", "--fixture-test-token" }, "", "", Usage, 0)]
    [InlineData(new[] { "check", "--fixture", CommandWorkspace.Key }, "", "", "Unknown fixture.\n", 0)]
    [InlineData(new[] { "check" }, "{fixture-test-token", "Invalid JSON response.", "", 1)]
    [InlineData(new[] { "check" }, """{"fixture-test-token":1}""", "Response contains sensitive data.", "", 1)]
    public async Task InvalidInputsNeverEchoArgumentsOrResponseBodies(
        string[] args, string body, string rowError, string stderr, int requests)
    {
        using CommandWorkspace workspace = new()
        {
            Respond = (_, _) => Task.FromResult(CommandWorkspace.JsonResponse(body)),
        };

        Assert.Equal(2, await workspace.RunAsync(args));

        if (requests == 0)
        {
            Assert.Empty(workspace.Output.ToString());
            Assert.Empty(workspace.EnvironmentCalls);
            Assert.Equal(0, workspace.HandlerCalls);
        }
        else
        {
            AssertOutput(workspace, $"ERROR Sample - {rowError}", "Checked 0, drift 0, skipped 0, errors 1.");
        }

        Assert.Equal(stderr, workspace.Error.ToString());
        Assert.Equal(requests, workspace.Requests.Length);
        AssertKeyHidden(workspace);
    }

    /// <summary>Prints unmodified reasons and requires no key or transport when all rows are ineligible.</summary>
    [Theory]
    [InlineData("Derived page.", "SKIP Sample - Derived page.")]
    [InlineData("Uses fixture-test-%74oken.", "SKIP Sample - Uses fixture-test-%74oken.")]
    [InlineData(null, "SKIP Sample - Requires MASSIVE_PLAN=business.")]
    public async Task AllSkippedCannotReportACleanCheck(string? reason, string skip)
    {
        using CommandWorkspace workspace = new(new CommandWorkspace.Fixture("Sample", Plan: "business", Reason: reason))
        {
            Environment = name => name == "MASSIVE_PLAN" ? "personal" : null,
        };

        Assert.Equal(2, await workspace.RunAsync("check"));

        AssertOutput(workspace, skip, "Checked 0, drift 0, skipped 1, errors 0.");
        Assert.Empty(workspace.Error.ToString());
        Assert.Equal(reason is null ? ["MASSIVE_PLAN", "MASSIVE_API_KEY"] : ["MASSIVE_API_KEY"], workspace.EnvironmentCalls);
        Assert.Equal(1, workspace.SettingsCalls);
        Assert.Equal(0, workspace.HandlerCalls);
    }

    /// <summary>Walks up from the app's build directory to the real checkout and fetches the named target through the stub.</summary>
    [Fact]
    public async Task NullRepositoryRootUsesTheAppContextWalk()
    {
        using CommandWorkspace workspace = new()
        {
            Settings = () => throw new InvalidOperationException("Unexpected credential settings lookup."),
            Respond = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden)),
        };

        int exitCode = await CaptureApplication.RunAsync(["check", "--fixture", "ReferenceSecFiling"], null,
            workspace.Output, workspace.Error, workspace.ReadEnvironment, workspace.ReadSettings, workspace.CreateHandler, Ct);

        Assert.Equal(2, exitCode);
        RecordedRequest request = Assert.Single(workspace.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.massive.com/v1/reference/sec/filings/0001683168-26-006873", request.Uri.AbsoluteUri);
        AssertOutput(workspace, "ERROR ReferenceSecFiling - HTTP 403.", "Checked 0, drift 0, skipped 0, errors 1.");
        Assert.Empty(workspace.Error.ToString());
        Assert.Equal(0, workspace.SettingsCalls);
    }

    /// <summary>Discards pending skips on credential failure, before any handler can be created.</summary>
    [Theory]
    [InlineData(null, "MASSIVE_API_KEY is required.")]
    [InlineData("fixture-test-token invalid", "MASSIVE_API_KEY has an invalid Bearer token format.")]
    public async Task CheckDiscardsSkipsWhenKeyResolutionFails(string? key, string diagnostic)
    {
        using CommandWorkspace workspace = new(new("Sample"), new("Alpha", Reason: "Uses fixture-test-token."))
        {
            Environment = name => name == "MASSIVE_PLAN" ? "personal" : key,
        };

        Assert.Equal(2, await workspace.RunAsync("check"));

        AssertStartupFailure(workspace, diagnostic);
        AssertKeyHidden(workspace);
    }

    /// <summary>Validates the whole inventory before selecting a named fixture or loading credentials.</summary>
    [Theory]
    [InlineData("source", "Invalid fixture source.")]
    [InlineData("manifest", "Invalid fixture manifest.")]
    [InlineData("coverage", "Fixture manifest does not match Fixtures.cs.")]
    [InlineData("missing", "Could not read fixture inputs.")]
    public async Task CheckRejectsInvalidWorkspaceBeforeLookingUpCredentials(string failure, string diagnostic)
    {
        using CommandWorkspace workspace = new();
        switch (failure)
        {
            case "source":
                await File.AppendAllTextAsync(workspace.SourcePath, "    public const System.String fixture_test_token = \"{}\";\n", Ct);
                break;
            case "manifest":
                await File.WriteAllTextAsync(workspace.ManifestPath, """
                    {"version":1,"fixtures":[{"name":"Sample","target":"/sample","plan":"any","refresh":true},
                    {"name":"Other","target":"/other","plan":"invalid","refresh":true}]}
                    """, Ct);
                break;
            case "coverage":
                await File.WriteAllTextAsync(workspace.ManifestPath, """{"version":1,"fixtures":[]}""", Ct);
                break;
            case "missing":
                File.Delete(workspace.ManifestPath);
                break;
        }

        Assert.Equal(2, await workspace.RunAsync("check", "--fixture", "Sample"));

        AssertStartupFailure(workspace, diagnostic);
        Assert.Empty(workspace.EnvironmentCalls);
        Assert.Equal(0, workspace.SettingsCalls);
    }

    /// <summary>Maps deferred settings enumeration failures to the settings I/O diagnostic.</summary>
    [Fact]
    public async Task CheckReportsCredentialSettingsIoFailures()
    {
        using CommandWorkspace workspace = new()
        {
            Environment = _ => null,
            Settings = UnreadableSettings,
        };

        Assert.Equal(2, await workspace.RunAsync("check"));

        AssertStartupFailure(workspace, "Could not read credential settings.");
        Assert.Equal(1, workspace.SettingsCalls);
        AssertKeyHidden(workspace);

        static IEnumerable<string> UnreadableSettings()
        {
            yield return "MASSIVE_PLAN=personal";
            throw new IOException(CommandWorkspace.Key);
        }
    }

    /// <summary>Compares missing or differently typed live values at the pointer as normal drift.</summary>
    [Theory]
    [InlineData("{}", "MISSING $/results - fixture field absent live")]
    [InlineData("""{"results":{}}""", "KIND $/results - fixture Array, live Object")]
    public async Task CheckReportsMissingOrWrongKindLiveSamplesAsDrift(string body, string detail)
    {
        using CommandWorkspace workspace = new(new CommandWorkspace.Fixture("Sample", """{"results":[{"x":1}]}""", SampleArray: "/results"))
        {
            Respond = (_, _) => Task.FromResult(CommandWorkspace.JsonResponse(body)),
        };

        Assert.Equal(1, await workspace.RunAsync("check"));

        AssertOutput(workspace, "DRIFT Sample", $"  {detail}", "Checked 1, drift 1, skipped 0, errors 0.");
    }

    /// <summary>Guards paths originating in the fixture as well as those originating in the live body.</summary>
    [Fact]
    public async Task CheckRefusesSensitiveFixtureBeforeWritingPaths()
    {
        using CommandWorkspace workspace = new(new CommandWorkspace.Fixture("Sample", """{"fixture-test-\u0074oken":1}"""));

        Assert.Equal(2, await workspace.RunAsync("check"));

        AssertOutput(workspace, "ERROR Sample - Response contains sensitive data.", "Checked 0, drift 0, skipped 0, errors 1.");
        AssertKeyHidden(workspace);
    }

    /// <summary>Refuses account URLs before a member name can appear in a comparison diagnostic.</summary>
    [Theory]
    [InlineData("""{"https://example.invalid/accounts/123":1}""")]
    [InlineData("""{"https://example.invalid/a%3Fb/%2Faccounts%2F123":1}""")]
    [InlineData("""{"x":"https://example.invalid/a%3Fb/%2Faccounts%2F123"}""")]
    [InlineData("""{"https://example.invalid%2Faccounts%2F123%2F@example.invalid/public":1}""")]
    public async Task CheckRefusesAccountUrlsBeforeWritingPaths(string body)
    {
        using CommandWorkspace workspace = new()
        {
            Respond = (_, _) => Task.FromResult(CommandWorkspace.JsonResponse(body)),
        };

        int exitCode = await workspace.RunAsync("check");

        AssertOutput(workspace, "ERROR Sample - Response contains sensitive data.", "Checked 0, drift 0, skipped 0, errors 1.");
        Assert.Equal(2, exitCode);
        Assert.Empty(workspace.Error.ToString());
        Assert.Single(workspace.Requests);
    }

    /// <summary>Keeps transport exception text out of row diagnostics and unexpected exception text out of stderr.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CheckSanitizesTransportAndUnexpectedExceptions(bool transportFailure)
    {
        using CommandWorkspace workspace = new()
        {
            Respond = (_, _) => throw (transportFailure
                ? new HttpRequestException(CommandWorkspace.Key)
                : new InvalidOperationException(CommandWorkspace.Key)),
        };

        Assert.Equal(2, await workspace.RunAsync("check"));

        if (transportFailure)
        {
            AssertOutput(workspace, "ERROR Sample - Request failed.", "Checked 0, drift 0, skipped 0, errors 1.");
            Assert.Empty(workspace.Error.ToString());
        }
        else
        {
            Assert.Empty(workspace.Output.ToString());
            Assert.Equal("FixtureCapture failed.\n", workspace.Error.ToString());
        }

        Assert.Single(workspace.Requests);
        AssertKeyHidden(workspace);
    }

    /// <summary>Uses the cancellation diagnostic and stops before requesting the next fixture.</summary>
    [Fact]
    public async Task CheckReportsCancellation()
    {
        using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        using CommandWorkspace workspace = new(new("Sample"), new("Zulu"))
        {
            Respond = (_, token) =>
            {
                cancellation.Cancel();
                return Task.FromCanceled<HttpResponseMessage>(token);
            },
        };

        int exitCode = await CaptureApplication.RunAsync(["check"], workspace.Root, workspace.Output, workspace.Error,
            workspace.ReadEnvironment, workspace.ReadSettings, workspace.CreateHandler, cancellation.Token);

        Assert.Equal(2, exitCode);
        Assert.Empty(workspace.Output.ToString());
        Assert.Equal("Cancelled.\n", workspace.Error.ToString());
        Assert.Equal("/sample", Assert.Single(workspace.Requests).Uri.AbsolutePath);
    }

    private static void AssertOutput(CommandWorkspace workspace, params string[] lines) =>
        Assert.Equal(string.Join('\n', lines) + '\n', workspace.Output.ToString());

    private static void AssertStartupFailure(CommandWorkspace workspace, string diagnostic)
    {
        Assert.Equal(diagnostic + '\n', workspace.Error.ToString());
        Assert.Empty(workspace.Output.ToString());
        Assert.Empty(workspace.Requests);
        Assert.Equal(0, workspace.HandlerCalls);
    }

    private static void AssertKeyHidden(CommandWorkspace workspace)
    {
        Assert.DoesNotContain(CommandWorkspace.Key, workspace.Output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(CommandWorkspace.Key, workspace.Error.ToString(), StringComparison.Ordinal);
    }
}
