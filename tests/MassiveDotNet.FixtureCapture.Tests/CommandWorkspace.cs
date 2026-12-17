using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace MassiveDotNet.FixtureCapture.Tests;

/// <summary>A temporary checkout with recorded credential lookups and stubbed HTTP responses.</summary>
internal sealed class CommandWorkspace : IDisposable
{
    internal const string Key = "fixture-test-token";

    private readonly List<RecordingHandler> _handlers = [];

    internal CommandWorkspace(params Fixture[] fixtures)
    {
        if (fixtures.Length == 0)
        {
            fixtures = [new("Sample")];
        }

        Root = Directory.CreateTempSubdirectory("fixture-capture-").FullName;
        SourcePath = Path.Combine(Root, "tests", "MassiveDotNet.Rest.Tests", "Fixtures.cs");
        ManifestPath = Path.Combine(Root, "tools", "MassiveDotNet.FixtureCapture", "fixtures.json");
        Directory.CreateDirectory(Path.GetDirectoryName(SourcePath)!);
        Directory.CreateDirectory(Path.GetDirectoryName(ManifestPath)!);

        StringBuilder source = new("internal static class Fixtures\n{\n");
        JsonArray rows = [];
        foreach (Fixture fixture in fixtures)
        {
            source.AppendLine($"    public const string {fixture.Name} = \"\"\"");
            foreach (string line in fixture.Body.Split('\n'))
            {
                source.AppendLine($"        {line}");
            }

            source.AppendLine("        \"\"\";");

            JsonObject row = new() { ["name"] = fixture.Name };
            if (fixture.Reason is { } reason)
            {
                row["reason"] = reason;
            }
            else
            {
                row["target"] = "/" + fixture.Name.ToLowerInvariant();
                row["plan"] = fixture.Plan;
                row["refresh"] = fixture.RefreshReason is null;
                if (fixture.RefreshReason is { } refreshReason)
                {
                    row["refreshReason"] = refreshReason;
                }

                if (fixture.SampleArray is { } pointer)
                {
                    row["sampleArray"] = pointer;
                }
            }

            rows.Add(row);
        }

        File.WriteAllText(SourcePath, source.AppendLine("}").ToString());
        File.WriteAllText(ManifestPath, new JsonObject { ["version"] = 1, ["fixtures"] = rows }.ToJsonString());
    }

    internal string Root { get; }
    internal string SourcePath { get; }
    internal string ManifestPath { get; }
    internal StringWriter Output { get; } = new() { NewLine = "\n" };
    internal StringWriter Error { get; } = new() { NewLine = "\n" };
    internal List<string> EnvironmentCalls { get; } = [];
    internal int SettingsCalls { get; private set; }
    internal int HandlerCalls => _handlers.Count;
    internal RecordedRequest[] Requests => _handlers.SelectMany(handler => handler.Requests).ToArray();

    internal Func<string, string?> Environment { get; init; } = name => name switch
    {
        "MASSIVE_API_KEY" => Key,
        "MASSIVE_PLAN" => "personal",
        _ => null,
    };

    internal Func<IEnumerable<string>> Settings { get; init; } = () => [];

    internal Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> Respond { get; init; }
        = (_, _) => Task.FromResult(JsonResponse("""{"x":1}"""));

    internal string? ReadEnvironment(string name)
    {
        EnvironmentCalls.Add(name);
        return Environment(name);
    }

    internal IEnumerable<string> ReadSettings()
    {
        SettingsCalls++;
        return Settings();
    }

    internal HttpMessageHandler CreateHandler()
    {
        RecordingHandler handler = new(Respond);
        _handlers.Add(handler);
        return handler;
    }

    internal Task<int> RunAsync(params string[] args) => CaptureApplication.RunAsync(
        args, Root, Output, Error, ReadEnvironment, ReadSettings, CreateHandler, TestContext.Current.CancellationToken);

    internal Task<int> RefreshAsync(RefreshFileOperations fileOperations) => CaptureApplication.RunAsync(
        ["refresh", "--fixture", "Sample"], Root, Output, Error, ReadEnvironment, ReadSettings, CreateHandler,
        fileOperations, TestContext.Current.CancellationToken);

    internal static HttpResponseMessage JsonResponse(string body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json"),
    };

    /// <inheritdoc />
    public void Dispose()
    {
        Output.Dispose();
        Error.Dispose();
        Directory.Delete(Root, recursive: true);
    }

    internal sealed record Fixture(string Name, string Body = """{"x":1}""", string Plan = "any", string? SampleArray = null,
        string? Reason = null, string? RefreshReason = null);
}
