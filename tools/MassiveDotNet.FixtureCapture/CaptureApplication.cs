using System.Text;
using System.Text.Json;

namespace MassiveDotNet.FixtureCapture;

/// <summary>Runs the fixture capture executable.</summary>
internal static class CaptureApplication
{
    /// <summary>Runs a local command and returns its process exit code.</summary>
    internal static Task<int> RunAsync(
        string[] args, string? repositoryRoot, TextWriter output, TextWriter error, Func<string, string?> environment,
        Func<IEnumerable<string>>? settings, Func<HttpMessageHandler> handler, CancellationToken cancellationToken = default) =>
        RunAsync(args, repositoryRoot, output, error, environment, settings, handler, null, cancellationToken);

    /// <summary>Runs a local command with optional replacement operations.</summary>
    internal static async Task<int> RunAsync(
        string[] args, string? repositoryRoot, TextWriter output, TextWriter error, Func<string, string?> environment,
        Func<IEnumerable<string>>? settings, Func<HttpMessageHandler> handler, RefreshFileOperations? refreshFiles,
        CancellationToken cancellationToken)
    {
        CommandOutput messages = new(output, error);
        string? name;
        bool refresh = false;
        switch (args)
        {
            case ["check"]:
                name = null;
                break;
            case ["check", "--fixture", string fixture]:
                name = fixture;
                break;
            case ["refresh", "--fixture", string fixture]:
                name = fixture;
                refresh = true;
                break;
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
            string sourcePath = Path.Combine(root, "tests", "MassiveDotNet.Rest.Tests", "Fixtures.cs");
            (FixtureSource source, IReadOnlyList<FixtureEntry> rows) = ReadInputs(root, sourcePath);
            FixtureEntry[] selected = rows.Where(row => name is null || row.Name == name)
                .OrderBy(row => row.Name, StringComparer.Ordinal)
                .ToArray();
            if (name is not null && selected.Length == 0)
            {
                throw new CommandInputException("Unknown fixture.");
            }

            CaptureCredentials credentials = new(environment, () => ReadSettings(root, settings));
            CaptureClient? client = null;
            try
            {
                return refresh
                    ? await RefreshAsync(selected[0], source, sourcePath, credentials, FetchAsync, refreshFiles, messages, cancellationToken)
                    : await CheckAsync(selected, source, credentials, FetchAsync, messages, cancellationToken);
            }
            finally
            {
                client?.Dispose();
            }

            Task<byte[]> FetchAsync(string target, string key, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                CaptureGuard.EnsureRawTextSafe(target, key);
                client ??= new CaptureClient(handler());
                return client.FetchAsync(target, key, token);
            }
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
        FixtureEntry[] selected, FixtureSource source, CaptureCredentials credentials,
        Func<string, string, CancellationToken, Task<byte[]>> fetch, CommandOutput messages, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string? plan = selected.Any(row => row.Target is not null) ? credentials.ResolvePlan() : null;
        Dictionary<string, JsonElement> fixtures = new(StringComparer.Ordinal);
        foreach (FixtureEntry row in selected)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (row.Target is not null && (row.Plan == "any" || row.Plan == plan))
            {
                using JsonDocument fixture = ReadFixtureBody(source.Bodies[row.Name]);
                RequireFixtureSample(row, fixture.RootElement);
                fixtures.Add(row.Name, fixture.RootElement.Clone());
            }
        }

        // Even skips must wait until startup succeeds and the output boundary knows the active key.
        cancellationToken.ThrowIfCancellationRequested();
        string? key = fixtures.Count == 0 ? credentials.ResolveKey() : credentials.RequireKey();
        messages.Key = key;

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
                messages.WriteSkip(row.Name, reason);
                skipped++;
                continue;
            }

            (string? failure, IReadOnlyList<ShapeFinding> findings) = await CompareRowAsync(
                row, fixture, source.Bodies[row.Name], fetch, key!, cancellationToken);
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

    private static async Task<int> RefreshAsync(
        FixtureEntry row, FixtureSource source, string sourcePath, CaptureCredentials credentials,
        Func<string, string, CancellationToken, Task<byte[]>> fetch,
        RefreshFileOperations? refreshFiles, CommandOutput messages, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string? reason = row.Reason;
        if (row.Target is not null)
        {
            string plan = credentials.ResolvePlan();
            reason = row.Plan == "any" || row.Plan == plan ? row.RefreshReason : $"Requires MASSIVE_PLAN={row.Plan}.";
        }

        if (reason is not null)
        {
            messages.Key = credentials.ResolveKey();
            cancellationToken.ThrowIfCancellationRequested();
            messages.WriteSkip(row.Name, reason);
            return 2;
        }

        cancellationToken.ThrowIfCancellationRequested();
        string key = credentials.RequireKey();
        messages.Key = key;
        string failure;
        try
        {
            using (JsonDocument fixture = ReadFixtureBody(source.Bodies[row.Name]))
            {
                RequireFixtureSample(row, fixture.RootElement);
            }

            byte[] response = await fetch(row.Target!, key, cancellationToken);
            using JsonDocument live = JsonShape.Read(response);
            CaptureGuard.EnsureSafe(live.RootElement, Encoding.UTF8.GetString(response), key);
            if (row.SampleArray is { } pointer)
            {
                if (!TryResolveSampleArray(live.RootElement, pointer, out JsonElement sample))
                {
                    throw new CommandInputException("Invalid JSON response.");
                }

                if (sample.GetArrayLength() == 0)
                {
                    throw new CommandInputException("Empty response sample.");
                }
            }

            byte[] candidate = source.Replace(row.Name, FixtureRefresh.Normalize(live.RootElement));
            CaptureGuard.EnsureRawTextSafe(Encoding.UTF8.GetString(candidate), key);
            foreach (string body in ReadSource(candidate).Bodies.Values)
            {
                using JsonDocument fixture = ReadFixtureBody(body);
                CaptureGuard.EnsureSafe(fixture.RootElement, body, key);
            }

            cancellationToken.ThrowIfCancellationRequested();
            bool replaced = FixtureRefresh.ReplaceFile(sourcePath, source.OriginalBytes, candidate, refreshFiles);
            messages.WriteOutput($"{(replaced ? "REFRESHED" : "UNCHANGED")} {row.Name}");
            return 0;
        }
        catch (FixtureLockRemovalException exception)
        {
            messages.WriteOutput($"REFRESHED {row.Name}");
            messages.WriteError(exception.Message);
            return 2;
        }
        catch (Exception exception) when (exception is CommandInputException or SensitiveCaptureException or FixtureReplacementException)
        {
            failure = exception.Message;
        }
        catch (CaptureRequestException exception)
        {
            failure = RequestFailure(exception);
        }
        catch (JsonException)
        {
            failure = "Invalid JSON response.";
        }

        messages.WriteOutput($"ERROR {row.Name} - {failure}");
        return 2;
    }

    private static JsonDocument ReadFixtureBody(string body)
    {
        try
        {
            return JsonShape.Read(Encoding.UTF8.GetBytes(body));
        }
        catch (JsonException)
        {
            throw new CommandInputException("Invalid fixture source.");
        }
    }

    private static void RequireFixtureSample(FixtureEntry row, JsonElement fixture)
    {
        if (row.SampleArray is { } pointer &&
            (!TryResolveSampleArray(fixture, pointer, out JsonElement sample) || sample.GetArrayLength() == 0))
        {
            throw new CommandInputException("Invalid fixture manifest.");
        }
    }

    private static async Task<(string? Error, IReadOnlyList<ShapeFinding> Findings)> CompareRowAsync(
        FixtureEntry row, JsonElement fixture, string fixtureBody, Func<string, string, CancellationToken, Task<byte[]>> fetch,
        string key, CancellationToken cancellationToken)
    {
        try
        {
            byte[] body = await fetch(row.Target!, key, cancellationToken);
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
            return (RequestFailure(exception), []);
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

    private static string RequestFailure(CaptureRequestException exception) =>
        exception.StatusCode is int code ? FormattableString.Invariant($"HTTP {code}.") : "Request failed.";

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

    private static (FixtureSource Source, IReadOnlyList<FixtureEntry> Rows) ReadInputs(string root, string sourcePath)
    {
        byte[] sourceBytes;
        string manifestText;
        try
        {
            sourceBytes = File.ReadAllBytes(sourcePath);
            manifestText = File.ReadAllText(Path.Combine(root, "tools", "MassiveDotNet.FixtureCapture", "fixtures.json"));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new CommandInputException("Could not read fixture inputs.");
        }

        FixtureSource source = ReadSource(sourceBytes);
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

    private static FixtureSource ReadSource(byte[] bytes)
    {
        try
        {
            return FixtureSource.Parse(bytes);
        }
        catch (FormatException)
        {
            throw new CommandInputException("Invalid fixture source.");
        }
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
        private const string Redacted = "***";

        internal string? Key { get; set; }

        internal void WriteOutput(string line) => WriteLine(output, line);

        internal void WriteError(string line) => WriteLine(error, line);

        internal void WriteSkip(string name, string reason)
        {
            if (Key is { } key)
            {
                try
                {
                    // Guard the rendered reason for keys that literal redaction would miss.
                    CaptureGuard.EnsureRawTextSafe(reason.Replace(key, Redacted, StringComparison.Ordinal), key);
                }
                catch (SensitiveCaptureException)
                {
                    reason = Redacted;
                }
            }

            WriteOutput($"SKIP {name} - {reason}");
        }

        private void WriteLine(TextWriter writer, string line) =>
            writer.WriteLine(Key is { } key ? line.Replace(key, Redacted, StringComparison.Ordinal) : line);
    }
}
