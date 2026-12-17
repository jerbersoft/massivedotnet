using System.Text;
using Xunit;
using Fixture = MassiveDotNet.FixtureCapture.Tests.CommandWorkspace.Fixture;

namespace MassiveDotNet.FixtureCapture.Tests;

/// <summary>Exercises refresh through a stubbed transport and a temporary fixture source.</summary>
public sealed class RefreshCommandTests
{
    private const string AfterBody = """{"after":2}""";

    /// <summary>Writes the normalized body once and leaves the source alone when only volatile fields change.</summary>
    [Fact]
    public async Task RefreshWithUnchangedDataProducesNoSecondDiff()
    {
        Queue<string> responses = new([
            """{"x":2,"request_id":"one","next_url":"https://api.massive.com/a?cursor=one"}""",
            """{"next_url":"https://api.massive.com/a?cursor=two","request_id":"two","x":2}""",
        ]);
        using CommandWorkspace workspace = CreateWorkspace(responses.Dequeue);
        RecordingRefreshFiles files = new();
        byte[] original = File.ReadAllBytes(workspace.SourcePath);
        string[] entries = SourceDirectoryEntries(workspace);

        Assert.Equal(0, await workspace.RefreshAsync(files.Operations));

        Assert.Equal("REFRESHED Sample\n", workspace.Output.ToString());
        Assert.Empty(workspace.Error.ToString());
        byte[] refreshed = File.ReadAllBytes(workspace.SourcePath);
        const string expected = """
            {
              "next_url": "https://api.massive.com/?cursor=fixture-capture",
              "request_id": "fixture-capture",
              "x": 2
            }
            """;
        Assert.Equal(expected.ReplaceLineEndings(Environment.NewLine), FixtureSource.Parse(refreshed).Bodies["Sample"]);
        AssertNeighborsUnchanged(original, refreshed);
        Assert.Single(files.Calls, call => call.Operation == "move");
        Assert.Equal(entries, SourceDirectoryEntries(workspace));
        files.Calls.Clear();
        workspace.Output.GetStringBuilder().Clear();

        Assert.Equal(0, await workspace.RefreshAsync(files.Operations));

        Assert.Equal("UNCHANGED Sample\n", workspace.Output.ToString());
        Assert.Empty(workspace.Error.ToString());
        Assert.Equal(refreshed, File.ReadAllBytes(workspace.SourcePath));
        Assert.Empty(files.Calls);
        Assert.Equal(entries, SourceDirectoryEntries(workspace));
        Assert.Equal(["/sample", "/sample"], workspace.Requests.Select(request => request.Uri.AbsolutePath));
    }

    /// <summary>Accepts complete JSON values of every scalar kind without an array constraint.</summary>
    [Theory]
    [InlineData("\"scalar\"")]
    [InlineData("12.50e+1")]
    [InlineData("true")]
    [InlineData("false")]
    [InlineData("null")]
    public async Task AcceptsScalarJsonWithoutASampleArray(string body)
    {
        using CommandWorkspace workspace = CreateWorkspace(() => body);
        RecordingRefreshFiles files = new();
        byte[] original = File.ReadAllBytes(workspace.SourcePath);

        Assert.Equal(0, await workspace.RefreshAsync(files.Operations));

        Assert.Equal("REFRESHED Sample\n", workspace.Output.ToString());
        Assert.Empty(workspace.Error.ToString());
        Assert.Single(workspace.Requests);
        byte[] refreshed = File.ReadAllBytes(workspace.SourcePath);
        Assert.Equal(body, FixtureSource.Parse(refreshed).Bodies["Sample"]);
        AssertNeighborsUnchanged(original, refreshed);
    }

    /// <summary>Refuses invalid fixture JSON and an unusable fixture-side array before sending a request.</summary>
    [Theory]
    [InlineData("{", null, "Invalid fixture source.")]
    [InlineData("""{"results":[]}""", "/results", "Invalid fixture manifest.")]
    public async Task PreflightsTheSelectedFixtureBeforeFetching(string body, string? sampleArray, string diagnostic)
    {
        using CommandWorkspace workspace = CreateWorkspace(() => """{"x":2}""", new("Sample", body, SampleArray: sampleArray));

        await AssertRefusalAsync(workspace, $"ERROR Sample - {diagnostic}", requests: 0);
    }

    /// <summary>Redacts the active key in a fixture name even when preflight fails.</summary>
    [Fact]
    public async Task PreflightErrorsRedactTheSelectedName()
    {
        using CommandWorkspace workspace = new(new Fixture("Sample", "{"))
        {
            Environment = name => name == "MASSIVE_PLAN" ? "personal" : "Sample",
        };

        await AssertRefusalAsync(workspace, "ERROR *** - Invalid fixture source.", requests: 0);
    }

    /// <summary>Requires the configured response sample to resolve to a nonempty array.</summary>
    [Theory]
    [InlineData("""{"results":[]}""", "Empty response sample.")]
    [InlineData("{}", "Invalid JSON response.")]
    [InlineData("""{"results":{}}""", "Invalid JSON response.")]
    [InlineData("true", "Invalid JSON response.")]
    public async Task RequiresAConfiguredSampleArrayInTheReplacement(string body, string diagnostic)
    {
        using CommandWorkspace workspace = CreateWorkspace(() => body, new("Sample", """{"results":[{}]}""", SampleArray: "/results"));

        await AssertRefusalAsync(workspace, $"ERROR Sample - {diagnostic}");
    }

    /// <summary>Refuses invalid syntax and duplicate response members before any filesystem mutation.</summary>
    [Theory]
    [InlineData("{")]
    [InlineData("""{"x":1,"x":2}""")]
    public async Task RefusesInvalidJsonResponses(string body)
    {
        using CommandWorkspace workspace = CreateWorkspace(() => body);

        await AssertRefusalAsync(workspace, "ERROR Sample - Invalid JSON response.");
    }

    /// <summary>Checks the raw and decoded response before volatile fields can be replaced.</summary>
    [Theory]
    [InlineData("""{"request_id":"fixture-test-token"}""")]
    [InlineData("""{"x":"fixture-test-\u0074oken"}""")]
    [InlineData("""{"x":"fixture-test-%2574oken"}""")]
    [InlineData("""{"x":"https://example.invalid/?%2561piKEY%253Dother"}""")]
    [InlineData("""{"fixture-test-token":1}""")]
    [InlineData("""{"x":[{"AcCoUnT_Id":17}]}""")]
    [InlineData("""{"account-number":null}""")]
    [InlineData("""{"x":"https://example.invalid/a?user_id=1"}""")]
    [InlineData("""{"x":"https://example.invalid/accounts/123"}""")]
    [InlineData("""{"https://example.invalid/accounts/123":1}""")]
    [InlineData("""{"x":"https://example.invalid/a%3Fb/%2Faccounts%2F123"}""")]
    [InlineData("""{"x":"https%3A%2F%2Fexample.invalid%252Faccounts%252F123%252F%40example.invalid%2Fpublic"}""")]
    [InlineData("""{"x":"/a?user_id=1"}""")]
    [InlineData("""{"x":"?user_id=1"}""")]
    [InlineData("""{"x":"a?%2575ser%255fid=1"}""")]
    public async Task RefusesSensitiveBodiesBeforeTouchingTheSource(string body)
    {
        using CommandWorkspace workspace = CreateWorkspace(() => body);

        await AssertRefusalAsync(workspace, "ERROR Sample - Response contains sensitive data.");
    }

    /// <summary>Checks preserved fixture bodies and source comments before a candidate can be written.</summary>
    [Theory]
    [InlineData("fixture-test-token", AfterBody)]
    [InlineData("apiKey=other", AfterBody)]
    [InlineData("fixture-test-%2574oken", AfterBody)]
    [InlineData(null, """{"account_id":7}""")]
    public async Task RefusesSensitiveDataElsewhereInCandidateSource(string? comment, string afterBody)
    {
        using CommandWorkspace workspace = CreateWorkspace(() => """{"x":2}""", afterBody: afterBody);
        if (comment is not null)
        {
            string source = File.ReadAllText(workspace.SourcePath);
            File.WriteAllText(workspace.SourcePath, source.Replace("    public const string After",
                $"    // {comment}\n    public const string After", StringComparison.Ordinal));
        }

        await AssertRefusalAsync(workspace, "ERROR Sample - Response contains sensitive data.");
    }

    /// <summary>Checks the actual normalized candidate for credentials even when the response is safe.</summary>
    [Fact]
    public async Task RefusesNormalizedBytesThatContainTheActiveKey()
    {
        using CommandWorkspace workspace = new()
        {
            Environment = name => name == "MASSIVE_PLAN" ? "personal" : "fixture-capture",
            Respond = (_, _) => Task.FromResult(CommandWorkspace.JsonResponse("""{"request_id":"one"}""")),
        };

        await AssertRefusalAsync(workspace, "ERROR Sample - Response contains sensitive data.");
    }

    /// <summary>Refuses a replacement if a preserved fixture does not contain valid JSON.</summary>
    [Fact]
    public async Task RefusesInvalidJsonInAPreservedFixture()
    {
        using CommandWorkspace workspace = CreateWorkspace(() => """{"x":2}""", afterBody: "{");

        await AssertRefusalAsync(workspace, "ERROR Sample - Invalid fixture source.");
    }

    /// <summary>Explains the refresh exclusion, disabled row or plan mismatch without sending a request.</summary>
    [Theory]
    [InlineData("any", null, "Published values.", "Published values.")]
    [InlineData("any", "Derived page.", null, "Derived page.")]
    [InlineData("business", null, "Published values.", "Requires MASSIVE_PLAN=business.")]
    public async Task IneligibleRefreshSendsNoRequest(string plan, string? reason, string? refreshReason, string diagnostic)
    {
        using CommandWorkspace workspace = CreateWorkspace(() => """{"x":2}""",
            new("Sample", Plan: plan, Reason: reason, RefreshReason: refreshReason));

        await AssertRefusalAsync(workspace, $"SKIP Sample - {diagnostic}", requests: 0);
        Assert.Equal(0, workspace.HandlerCalls);
    }

    /// <summary>Rejects unsafe skip text in either manifest reason before checking for a configured key.</summary>
    [Theory]
    [InlineData("apiKey=other", null)]
    [InlineData("apiKey=other", CommandWorkspace.Key)]
    [InlineData("%61piKey%3Dother", null)]
    [InlineData("%61piKey%3Dother", CommandWorkspace.Key)]
    [InlineData("%252525252525252561piKey%25252525252525253Dother", null)]
    [InlineData("%252525252525252561piKey%25252525252525253Dother", CommandWorkspace.Key)]
    [InlineData("%252525252525252561", null)]
    [InlineData("%252525252525252561", CommandWorkspace.Key)]
    [InlineData("APIKEY=other", null)]
    public async Task RejectsUnsafeManifestSkipReasons(string reason, string? key)
    {
        Fixture[] fixtures = [new("Sample", Reason: reason), new("Sample", RefreshReason: reason)];
        foreach (Fixture fixture in fixtures)
        {
            using CommandWorkspace workspace = new(fixture)
            {
                Environment = name => name == "MASSIVE_API_KEY" ? key : "personal",
            };
            RecordingRefreshFiles files = new();

            Assert.Equal(2, await workspace.RefreshAsync(files.Operations));

            Assert.Equal("Invalid fixture manifest.\n", workspace.Error.ToString());
            Assert.Empty(workspace.Output.ToString());
            Assert.Empty(workspace.EnvironmentCalls);
            Assert.Equal(0, workspace.SettingsCalls);
            Assert.Equal(0, workspace.HandlerCalls);
            Assert.Empty(files.Calls);
        }
    }

    /// <summary>Keeps a benign reason whose percent decoding stabilizes at the eighth layer.</summary>
    [Fact]
    public async Task AllowsABenignSkipReasonAtTheDecodingLimit()
    {
        const string reason = "Reason %2525252525252561.";
        using CommandWorkspace workspace = CreateWorkspace(() => """{"x":2}""", new("Sample", Reason: reason));

        await AssertRefusalAsync(workspace, $"SKIP Sample - {reason}", requests: 0);
    }

    /// <summary>Redacts the active key even when the selected fixture will be skipped.</summary>
    [Theory]
    [InlineData(CommandWorkspace.Key, "Uses fixture-test-token.", "Uses ***.")]
    [InlineData(CommandWorkspace.Key, "Uses fixture-test-%2574oken.", "***")]
    [InlineData("redacted", "Uses redacted.", "Uses ***.")]
    public async Task IneligibleRefreshRedactsTheSkipReason(string key, string reason, string redacted)
    {
        using CommandWorkspace workspace = new(new Fixture("Sample", Reason: reason))
        {
            Environment = name => name == "MASSIVE_API_KEY" ? key : "personal",
        };

        await AssertRefusalAsync(workspace, $"SKIP Sample - {redacted}", requests: 0);
    }

    /// <summary>Prevents credentials embedded in a manifest target from reaching the request URI.</summary>
    [Fact]
    public async Task RefusesTheActiveKeyInTheRequestTarget()
    {
        using CommandWorkspace workspace = CreateWorkspace(() => """{"x":2}""");
        string manifest = File.ReadAllText(workspace.ManifestPath);
        File.WriteAllText(workspace.ManifestPath, manifest.Replace("/sample", "/fixture-test-%2574oken", StringComparison.Ordinal));

        await AssertRefusalAsync(workspace, "ERROR Sample - Response contains sensitive data.", requests: 0);
        Assert.Equal(0, workspace.HandlerCalls);
    }

    /// <summary>Preserves an edit made after the first snapshot check and cleans up only the owned files.</summary>
    [Fact]
    public async Task ConcurrentSourceEditPreventsReplacement()
    {
        using CommandWorkspace workspace = CreateWorkspace(() => """{"x":2}""");
        const string edit = "// concurrent edit";
        byte[] original = File.ReadAllBytes(workspace.SourcePath);
        string[] entries = SourceDirectoryEntries(workspace);
        RecordingRefreshFiles files = new()
        {
            BeforeCreate = path =>
            {
                if (path.EndsWith(".tmp", StringComparison.Ordinal))
                {
                    File.AppendAllText(workspace.SourcePath, edit);
                }
            },
        };

        Assert.Equal(2, await workspace.RefreshAsync(files.Operations));

        Assert.Equal("ERROR Sample - Fixtures.cs changed during refresh.\n", workspace.Output.ToString());
        Assert.Empty(workspace.Error.ToString());
        Assert.Single(workspace.Requests);
        Assert.Equal(original.Concat(Encoding.UTF8.GetBytes(edit)), File.ReadAllBytes(workspace.SourcePath));
        Assert.Equal(entries, SourceDirectoryEntries(workspace));
        Assert.Equal(["create", "create", "delete", "delete"], files.Calls.Select(call => call.Operation));
        Assert.EndsWith(".Fixtures.cs.fixture-capture.lock", files.Calls[0].Path);
        Assert.Matches(@"^\.Fixtures\.cs\.fixture-capture-[0-9a-f-]+\.tmp$", Path.GetFileName(files.Calls[1].Path));
        Assert.Equal(files.Calls[1].Path, files.Calls[2].Path);
        Assert.Equal(files.Calls[0].Path, files.Calls[3].Path);
    }

    /// <summary>Reports the committed replacement and the stale lock separately when lock removal fails.</summary>
    [Fact]
    public async Task LockRemovalFailureReportsCommittedRefresh()
    {
        using CommandWorkspace workspace = CreateWorkspace(() => """{"x":2}""");
        byte[] original = File.ReadAllBytes(workspace.SourcePath);
        string lockPath = Path.Combine(Path.GetDirectoryName(workspace.SourcePath)!, ".Fixtures.cs.fixture-capture.lock");
        RecordingRefreshFiles files = new()
        {
            BeforeDelete = path =>
            {
                if (path == lockPath)
                {
                    throw new IOException(CommandWorkspace.Key);
                }
            },
        };

        Assert.Equal(2, await workspace.RefreshAsync(files.Operations));

        byte[] refreshed = File.ReadAllBytes(workspace.SourcePath);
        Assert.Equal("{\n  \"x\": 2\n}".ReplaceLineEndings(Environment.NewLine), FixtureSource.Parse(refreshed).Bodies["Sample"]);
        AssertNeighborsUnchanged(original, refreshed);
        Assert.Equal("REFRESHED Sample\n", workspace.Output.ToString());
        Assert.Equal("Could not remove .Fixtures.cs.fixture-capture.lock. Remove it before refreshing again.\n",
            workspace.Error.ToString());
        Assert.Equal(["create", "create", "move", "delete"], files.Calls.Select(call => call.Operation));
        Assert.Equal(lockPath, files.Calls[^1].Path);
        Assert.Equal([lockPath, workspace.SourcePath], SourceDirectoryEntries(workspace));
    }

    private static CommandWorkspace CreateWorkspace(Func<string> response, Fixture? sample = null, string afterBody = AfterBody) =>
        new(new("Before", """{"before":1}""", Reason: "Neighbor fixture."), sample ?? new("Sample"),
            new("After", afterBody, Reason: "Neighbor fixture."))
        {
            Respond = (_, _) => Task.FromResult(CommandWorkspace.JsonResponse(response())),
        };

    private static async Task AssertRefusalAsync(CommandWorkspace workspace, string line, int requests = 1)
    {
        byte[] original = File.ReadAllBytes(workspace.SourcePath);
        string[] entries = SourceDirectoryEntries(workspace);
        RecordingRefreshFiles files = new();

        int exitCode = await workspace.RefreshAsync(files.Operations);

        Assert.Empty(files.Calls);
        Assert.Equal(2, exitCode);
        Assert.Equal(line + '\n', workspace.Output.ToString());
        Assert.Empty(workspace.Error.ToString());
        Assert.Equal(requests, workspace.Requests.Length);
        Assert.Equal(original, File.ReadAllBytes(workspace.SourcePath));
        Assert.Equal(entries, SourceDirectoryEntries(workspace));
    }

    private static string[] SourceDirectoryEntries(CommandWorkspace workspace) =>
        Directory.GetFileSystemEntries(Path.GetDirectoryName(workspace.SourcePath)!).Order(StringComparer.Ordinal).ToArray();

    private static void AssertNeighborsUnchanged(byte[] original, byte[] refreshed)
    {
        ReadOnlySpan<byte> before = "    public const string Sample = "u8;
        ReadOnlySpan<byte> after = "    public const string After = "u8;
        Assert.True(original.AsSpan(0, original.AsSpan().IndexOf(before) + before.Length)
            .SequenceEqual(refreshed.AsSpan(0, refreshed.AsSpan().IndexOf(before) + before.Length)));
        Assert.True(original.AsSpan(original.AsSpan().IndexOf(after))
            .SequenceEqual(refreshed.AsSpan(refreshed.AsSpan().IndexOf(after))));
    }
}
