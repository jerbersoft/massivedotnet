using System.Text;
using System.Text.Json;
using Xunit;

namespace MassiveDotNet.FixtureCapture.Tests;

/// <summary>Exercises deterministic normalization and exclusive replacement.</summary>
public sealed class FixtureRefreshTests
{
    /// <summary>Sorts nested object members and preserves array order and exact numeric tokens.</summary>
    [Fact]
    public void SortKeysAndKeepArrayOrderAndNumberSpelling()
    {
        using JsonDocument body = JsonShape.Read("""{"z":[{"b":1.0,"a":9007199254740993},{"a":2}],"a":null}"""u8.ToArray());
        const string expected = """
            {
              "a": null,
              "z": [
                {
                  "a": 9007199254740993,
                  "b": 1.0
                },
                {
                  "a": 2
                }
              ]
            }
            """;

        Assert.Equal(expected.ReplaceLineEndings("\n"), FixtureRefresh.Normalize(body.RootElement));
    }

    /// <summary>Normalizes string tokens on the root object and preserves nested values.</summary>
    [Fact]
    public void NormalizesOnlyTopLevelStringVolatileTokens()
    {
        using JsonDocument body = JsonShape.Read(
            """{"z":{"request_id":"nested"},"next_url":"https://api.massive.com/a?cursor=one","request_id":"populated"}"""u8.ToArray());
        const string expected = """
            {
              "next_url": "https://api.massive.com/?cursor=fixture-capture",
              "request_id": "fixture-capture",
              "z": {
                "request_id": "nested"
              }
            }
            """;

        Assert.Equal(expected.ReplaceLineEndings("\n"), FixtureRefresh.Normalize(body.RootElement));
    }

    /// <summary>Keeps absent tokens absent and preserves values with non-string kinds.</summary>
    [Theory]
    [InlineData("{}", "{}")]
    [InlineData("""{"request_id":null,"next_url":null}""", "{\n  \"next_url\": null,\n  \"request_id\": null\n}")]
    [InlineData("""{"request_id":2,"next_url":false}""", "{\n  \"next_url\": false,\n  \"request_id\": 2\n}")]
    public void KeepsAbsentAndNonStringVolatileTokens(string json, string expected)
    {
        using JsonDocument body = JsonShape.Read(Encoding.UTF8.GetBytes(json));

        Assert.Equal(expected, FixtureRefresh.Normalize(body.RootElement));
    }

    /// <summary>Leaves a pre-existing lock and the source intact when another refresh owns the lock.</summary>
    [Fact]
    public void ActiveReplacementLockPreventsASecondWrite()
    {
        using CommandWorkspace workspace = new();
        byte[] original = File.ReadAllBytes(workspace.SourcePath);
        byte[] candidate = FixtureSource.Parse(original).Replace("Sample", """{"x":2}""");
        string lockPath = Path.Combine(Path.GetDirectoryName(workspace.SourcePath)!, ".Fixtures.cs.fixture-capture.lock");
        File.WriteAllText(lockPath, "Already owned.");
        RecordingRefreshFiles files = new();

        FixtureReplacementException exception = Assert.Throws<FixtureReplacementException>(
            () => FixtureRefresh.ReplaceFile(workspace.SourcePath, original, candidate, files.Operations));

        Assert.Equal("Another refresh is replacing Fixtures.cs.", exception.Message);
        Assert.Equal(original, File.ReadAllBytes(workspace.SourcePath));
        Assert.Equal("Already owned.", File.ReadAllText(lockPath));
        Assert.Equal(("create", lockPath), Assert.Single(files.Calls));
    }

    /// <summary>Reports ordinary lock creation I/O as a write failure and performs no cleanup of unowned paths.</summary>
    [Fact]
    public void LockCreationIoFailureReportsAWriteError()
    {
        using CommandWorkspace workspace = new();
        byte[] original = File.ReadAllBytes(workspace.SourcePath);
        byte[] candidate = FixtureSource.Parse(original).Replace("Sample", """{"x":2}""");
        string lockPath = Path.Combine(Path.GetDirectoryName(workspace.SourcePath)!, ".Fixtures.cs.fixture-capture.lock");
        RecordingRefreshFiles files = new() { BeforeCreate = _ => throw new IOException(CommandWorkspace.Key) };

        FixtureReplacementException exception = Assert.Throws<FixtureReplacementException>(
            () => FixtureRefresh.ReplaceFile(workspace.SourcePath, original, candidate, files.Operations));

        Assert.Equal("Could not replace Fixtures.cs.", exception.Message);
        Assert.Null(exception.InnerException);
        Assert.Equal(original, File.ReadAllBytes(workspace.SourcePath));
        Assert.Equal(("create", lockPath), Assert.Single(files.Calls));
        Assert.False(File.Exists(lockPath));
    }

    /// <summary>Compares the on-disk source to the snapshot even when the proposed bytes are unchanged.</summary>
    [Fact]
    public void UnchangedCandidateStillRefusesAChangedSource()
    {
        using CommandWorkspace workspace = new();
        byte[] original = File.ReadAllBytes(workspace.SourcePath);
        File.AppendAllText(workspace.SourcePath, "// concurrent edit");
        byte[] edited = File.ReadAllBytes(workspace.SourcePath);
        RecordingRefreshFiles files = new();

        FixtureReplacementException exception = Assert.Throws<FixtureReplacementException>(
            () => FixtureRefresh.ReplaceFile(workspace.SourcePath, original, original, files.Operations));

        Assert.Equal("Fixtures.cs changed during refresh.", exception.Message);
        Assert.Equal(edited, File.ReadAllBytes(workspace.SourcePath));
        Assert.Empty(files.Calls);
    }
}

/// <summary>Records filesystem mutations while using real exclusive files in the temporary workspace.</summary>
internal sealed class RecordingRefreshFiles
{
    internal RecordingRefreshFiles() => Operations = new(CreateNew, MoveOverwriting, Delete);

    internal RefreshFileOperations Operations { get; }
    internal List<(string Operation, string Path)> Calls { get; } = [];
    internal Action<string>? BeforeCreate { get; init; }
    internal Action<string>? BeforeDelete { get; init; }

    private FileStream CreateNew(string path)
    {
        Calls.Add(("create", path));
        BeforeCreate?.Invoke(path);
        return new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
    }

    private void MoveOverwriting(string source, string destination)
    {
        Calls.Add(("move", source));
        File.Move(source, destination, overwrite: true);
    }

    private void Delete(string path)
    {
        Calls.Add(("delete", path));
        BeforeDelete?.Invoke(path);
        File.Delete(path);
    }
}
