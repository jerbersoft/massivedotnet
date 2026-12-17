using System.Buffers;
using System.Text;
using System.Text.Json;

namespace MassiveDotNet.FixtureCapture;

/// <summary>Normalizes a capture and replaces the fixture source against a snapshot.</summary>
internal static class FixtureRefresh
{
    private static readonly RefreshFileOperations DefaultFileOperations = new(
        path => new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None),
        (source, destination) => File.Move(source, destination, overwrite: true),
        File.Delete);

    /// <summary>Writes a stable fixture body from a validated JSON response.</summary>
    internal static string Normalize(JsonElement response)
    {
        ArrayBufferWriter<byte> utf8 = new();
        using (Utf8JsonWriter writer = new(utf8, new JsonWriterOptions
        {
            Indented = true,
            IndentSize = 2,
            IndentCharacter = ' ',
            NewLine = "\n",
        }))
        {
            WriteValue(writer, response, isRoot: true);
        }

        return Encoding.UTF8.GetString(utf8.WrittenSpan);
    }

    /// <summary>Replaces a changed source under a sibling lock, or verifies an unchanged snapshot without writing.</summary>
    /// <exception cref="FixtureLockRemovalException">The replacement committed and lock removal failed.</exception>
    internal static bool ReplaceFile(string path, byte[] original, byte[] candidate, RefreshFileOperations? fileOperations = null)
    {
        RefreshFileOperations files = fileOperations ?? DefaultFileOperations;
        try
        {
            if (original.AsSpan().SequenceEqual(candidate))
            {
                RequireSnapshot(path, original);
                return false;
            }

            string prefix = Path.Combine(Path.GetDirectoryName(path)!, $".{Path.GetFileName(path)}.fixture-capture");
            string lockPath = prefix + ".lock";
            Stream replacementLock;
            try
            {
                replacementLock = files.CreateNew(lockPath);
            }
            catch (IOException) when (File.Exists(lockPath))
            {
                throw new FixtureReplacementException("Another refresh is replacing Fixtures.cs.");
            }

            bool committed = false;
            bool lockRemovalFailed = false;
            try
            {
                using (replacementLock)
                {
                    RequireSnapshot(path, original);
                    ReplaceUnderLock(path, original, candidate, $"{prefix}-{Guid.NewGuid():D}.tmp", files);
                    committed = true;
                }
            }
            finally
            {
                try
                {
                    files.Delete(lockPath);
                }
                catch (Exception exception) when (committed && exception is (IOException or UnauthorizedAccessException))
                {
                    lockRemovalFailed = true;
                }
            }

            if (lockRemovalFailed)
            {
                throw new FixtureLockRemovalException();
            }

            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new FixtureReplacementException("Could not replace Fixtures.cs.");
        }
    }

    private static void ReplaceUnderLock(string path, byte[] original, byte[] candidate, string temporaryPath,
        RefreshFileOperations files)
    {
        Stream temp = files.CreateNew(temporaryPath);
        bool moved = false;
        try
        {
            using (temp)
            {
                temp.Write(candidate);
            }

            // An editor can change the source while the candidate is being written.
            RequireSnapshot(path, original);
            files.MoveOverwriting(temporaryPath, path);
            moved = true;
        }
        finally
        {
            if (!moved)
            {
                files.Delete(temporaryPath);
            }
        }
    }

    private static void RequireSnapshot(string path, byte[] original)
    {
        if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(original))
        {
            throw new FixtureReplacementException("Fixtures.cs changed during refresh.");
        }
    }

    private static void WriteValue(Utf8JsonWriter writer, JsonElement value, bool isRoot = false)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (JsonProperty property in value.EnumerateObject().OrderBy(property => property.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(property.Name);
                    string? sentinel = (isRoot, property.Value.ValueKind, property.Name) switch
                    {
                        (true, JsonValueKind.String, "request_id") => "fixture-capture",
                        (true, JsonValueKind.String, "next_url") => "https://api.massive.com/?cursor=fixture-capture",
                        _ => null,
                    };
                    if (sentinel is not null)
                    {
                        writer.WriteStringValue(sentinel);
                    }
                    else
                    {
                        WriteValue(writer, property.Value);
                    }
                }

                writer.WriteEndObject();
                break;

            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (JsonElement item in value.EnumerateArray())
                {
                    WriteValue(writer, item);
                }

                writer.WriteEndArray();
                break;

            case JsonValueKind.Number:
                writer.WriteRawValue(value.GetRawText(), skipInputValidation: true);
                break;

            default:
                value.WriteTo(writer);
                break;
        }
    }
}

/// <summary>Mutations made while replacing a fixture source file.</summary>
internal sealed record RefreshFileOperations(Func<string, Stream> CreateNew, Action<string, string> MoveOverwriting,
    Action<string> Delete);

/// <summary>A replacement failure with a fixed diagnostic.</summary>
internal sealed class FixtureReplacementException(string message) : Exception(message);

/// <summary>Signals that the source was replaced and the lock needs operator attention.</summary>
internal sealed class FixtureLockRemovalException() : Exception(
    "Could not remove .Fixtures.cs.fixture-capture.lock. Remove it before refreshing again.");
