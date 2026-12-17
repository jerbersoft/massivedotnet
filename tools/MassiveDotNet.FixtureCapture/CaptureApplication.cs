using System.Text;
using System.Text.Json;

namespace MassiveDotNet.FixtureCapture;

/// <summary>Runs the fixture capture executable.</summary>
internal static class CaptureApplication
{
    /// <summary>Runs a local command and returns its process exit code.</summary>
    internal static async Task<int> RunAsync(
        string[] args, string? repositoryRoot, TextWriter output, TextWriter error, Func<string, string?> environment,
        Func<IEnumerable<string>>? settings, Func<HttpMessageHandler> handler, CancellationToken cancellationToken = default)
    {
        CommandOutput messages = new(output, error);
        string? name;
        switch (args)
        {
            case ["check"]:
                name = null;
                break;
            case ["check", "--fixture", string fixture]:
                name = fixture;
                break;
            case ["refresh", "--fixture", string]:
                messages.WriteError("Refresh is not yet available.");
                return 2;
            default:
                messages.WriteError("Usage:");
                messages.WriteError("  FixtureCapture check [--fixture NAME]");
                messages.WriteError("  FixtureCapture refresh --fixture NAME");
                return 2;
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            string root = repositoryRoot ?? FindRepositoryRoot();
            (FixtureSource source, IReadOnlyList<FixtureEntry> rows) = ReadInputs(root);
            FixtureEntry[] selected = rows.Where(row => name is null || row.Name == name)
                .OrderBy(row => row.Name, StringComparer.Ordinal)
                .ToArray();
            if (name is not null && selected.Length == 0)
            {
                throw new CommandInputException("Unknown fixture.");
            }

            CaptureCredentials credentials = new(environment, () => ReadSettings(root, settings));
            return await CheckAsync(selected, source, credentials, handler, messages, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            messages.WriteError("Cancelled.");
        }
        catch (Exception exception) when (exception is CommandInputException or CaptureCredentialsException)
        {
            messages.WriteError(exception.Message);
        }
        catch (Exception)
        {
            messages.WriteError("FixtureCapture failed.");
        }

        return 2;
    }

    private static async Task<int> CheckAsync(
        FixtureEntry[] selected, FixtureSource source, CaptureCredentials credentials, Func<HttpMessageHandler> handler,
        CommandOutput messages, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string? plan = selected.Any(row => row.Target is not null) ? credentials.ResolvePlan() : null;
        Dictionary<string, JsonElement> fixtures = new(StringComparer.Ordinal);
        foreach (FixtureEntry row in selected)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (row.Target is not null && (row.Plan == "any" || row.Plan == plan))
            {
                fixtures.Add(row.Name, PreflightFixture(row, source.Bodies[row.Name]));
            }
        }

        // Even skips must wait until startup succeeds and the output boundary knows the active key.
        cancellationToken.ThrowIfCancellationRequested();
        string? key = fixtures.Count == 0 ? null : credentials.RequireKey();
        messages.Key = key;
        cancellationToken.ThrowIfCancellationRequested();
        using CaptureClient? client = key is null ? null : new CaptureClient(handler());

        int checkedCount = 0;
        int drift = 0;
        int skipped = 0;
        int errors = 0;
        foreach (FixtureEntry row in selected)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!fixtures.TryGetValue(row.Name, out JsonElement fixture))
            {
                string reason = row.Reason ?? $"Requires MASSIVE_PLAN={row.Plan}.";
                messages.WriteOutput($"SKIP {row.Name} - {reason}");
                skipped++;
                continue;
            }

            (string? failure, IReadOnlyList<ShapeFinding> findings) = await CompareRowAsync(
                row, fixture, source.Bodies[row.Name], client!, key!, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (failure is not null)
            {
                messages.WriteOutput($"ERROR {row.Name} - {failure}");
                errors++;
                continue;
            }

            checkedCount++;
            bool hasDrift = findings.Any(finding => finding.IsDrift);
            if (hasDrift)
            {
                drift++;
            }

            messages.WriteOutput($"{(hasDrift ? "DRIFT" : "OK")} {row.Name}");
            foreach (ShapeFinding finding in findings)
            {
                messages.WriteOutput($"  {finding.Code} {JsonShape.EscapePathForDisplay(finding.Path)} - {finding.Detail}");
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        messages.WriteOutput(FormattableString.Invariant($"Checked {checkedCount}, drift {drift}, skipped {skipped}, errors {errors}."));
        return errors > 0 || checkedCount == 0 ? 2 : drift > 0 ? 1 : 0;
    }

    private static JsonElement PreflightFixture(FixtureEntry row, string body)
    {
        try
        {
            using JsonDocument document = JsonShape.Read(Encoding.UTF8.GetBytes(body));
            if (row.SampleArray is { } pointer &&
                (!TryResolveSampleArray(document.RootElement, pointer, out JsonElement sample) || sample.GetArrayLength() == 0))
            {
                throw new CommandInputException("Invalid fixture manifest.");
            }

            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            throw new CommandInputException("Invalid fixture source.");
        }
    }

    private static async Task<(string? Error, IReadOnlyList<ShapeFinding> Findings)> CompareRowAsync(
        FixtureEntry row, JsonElement fixture, string fixtureBody, CaptureClient client, string key,
        CancellationToken cancellationToken)
    {
        try
        {
            byte[] body = await client.FetchAsync(row.Target!, key, cancellationToken);
            using JsonDocument live = JsonShape.Read(body);
            CaptureGuard.EnsureSafe(fixture, fixtureBody, key);
            CaptureGuard.EnsureSafe(live.RootElement, Encoding.UTF8.GetString(body), key);
            if (row.SampleArray is { } pointer &&
                TryResolveSampleArray(live.RootElement, pointer, out JsonElement sample) && sample.GetArrayLength() == 0)
            {
                return ("Empty response sample.", []);
            }

            return (null, JsonShape.Compare(fixture, live.RootElement, row.SampleKeys));
        }
        catch (CaptureRequestException exception)
        {
            return (exception.StatusCode is int code ? FormattableString.Invariant($"HTTP {code}.") : "Request failed.", []);
        }
        catch (SensitiveCaptureException)
        {
            return ("Response contains sensitive data.", []);
        }
        catch (JsonException)
        {
            return ("Invalid JSON response.", []);
        }
    }

    private static bool TryResolveSampleArray(JsonElement root, string pointer, out JsonElement sample) =>
        SamplePointer.TryResolve(root, pointer, out sample) && sample.ValueKind == JsonValueKind.Array;

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "MassiveDotNet.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new CommandInputException("Could not locate the repository root (MassiveDotNet.slnx).");
    }

    private static (FixtureSource Source, IReadOnlyList<FixtureEntry> Rows) ReadInputs(string root)
    {
        byte[] sourceBytes;
        string manifestText;
        try
        {
            sourceBytes = File.ReadAllBytes(Path.Combine(root, "tests", "MassiveDotNet.Rest.Tests", "Fixtures.cs"));
            manifestText = File.ReadAllText(Path.Combine(root, "tools", "MassiveDotNet.FixtureCapture", "fixtures.json"));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new CommandInputException("Could not read fixture inputs.");
        }

        FixtureSource source;
        try
        {
            source = FixtureSource.Parse(sourceBytes);
        }
        catch (FormatException)
        {
            throw new CommandInputException("Invalid fixture source.");
        }

        IReadOnlyList<FixtureEntry> rows;
        try
        {
            rows = FixtureManifest.Load(manifestText);
        }
        catch (FormatException)
        {
            throw new CommandInputException("Invalid fixture manifest.");
        }

        try
        {
            FixtureManifest.RequireCoverage(rows, source.Bodies.Keys);
        }
        catch (FormatException)
        {
            throw new CommandInputException("Fixture manifest does not match Fixtures.cs.");
        }

        return (source, rows);
    }

    private static string[] ReadSettings(string root, Func<IEnumerable<string>>? settings)
    {
        try
        {
            return settings is null ? File.ReadAllLines(Path.Combine(root, ".env")) : settings().ToArray();
        }
        catch (Exception exception) when (settings is null && exception is (FileNotFoundException or DirectoryNotFoundException))
        {
            return [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new CommandInputException("Could not read credential settings.");
        }
    }

    private sealed class CommandInputException(string message) : Exception(message);

    private sealed class CommandOutput(TextWriter output, TextWriter error)
    {
        internal string? Key { get; set; }

        internal void WriteOutput(string line) => WriteLine(output, line);

        internal void WriteError(string line) => WriteLine(error, line);

        private void WriteLine(TextWriter writer, string line) =>
            writer.WriteLine(Key is { } key ? line.Replace(key, "[redacted]", StringComparison.Ordinal) : line);
    }
}
