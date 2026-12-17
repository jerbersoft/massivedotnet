using System.Text;
using System.Text.RegularExpressions;

namespace MassiveDotNet.FixtureCapture;

/// <summary>Reads and splices the raw string constants backing the REST fixture tests.</summary>
internal sealed partial class FixtureSource
{
    internal const string NamePattern = "[A-Za-z_][A-Za-z0-9_]*";

    private const string BodyIndent = "        ";
    private const string LineComment = @"//[^\r\n]*";
    private const string BlockComment = @"/\*(?>[\s\S]*?\*/)";
    private const string Trivia = @"(?:\s|" + LineComment + "|" + BlockComment + ")";
    private const string OptionalTrivia = Trivia + "*";
    private const string TokenGap = Trivia + "+";
    private const string OptionalNew = "(?:new" + TokenGap + ")?";
    private const string StringQualifier = "(?:(?:@?global" + OptionalTrivia + "::" + OptionalTrivia +
        ")?@?System" + OptionalTrivia + @"\." + OptionalTrivia + ")?";
    private const string StringType = @"(?<type>@?string|" + StringQualifier + @"@?String)\b";
    private const string OptionalName = "(?:" + TokenGap + "@?(?<name>" + NamePattern + @")\b)?";

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly string _source;
    private readonly int _bomLength;
    private readonly Dictionary<string, LiteralSpan> _literals;

    /// <summary>Gets the logical raw string bodies keyed by their fixture names.</summary>
    internal IReadOnlyDictionary<string, string> Bodies { get; }

    /// <summary>Gets the bytes used to check for concurrent source changes before replacement.</summary>
    internal byte[] OriginalBytes { get; }

    private FixtureSource(byte[] bytes, string source, int bomLength, Dictionary<string, string> bodies,
        Dictionary<string, LiteralSpan> literals)
    {
        OriginalBytes = bytes;
        _source = source;
        _bomLength = bomLength;
        Bodies = bodies;
        _literals = literals;
    }

    /// <summary>Inventories UTF-8 fixture source and refuses unsupported constant declarations.</summary>
    internal static FixtureSource Parse(byte[] bytes)
    {
        int bomLength = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
        string source;
        try
        {
            source = StrictUtf8.GetString(bytes.AsSpan(bomLength));
        }
        catch (DecoderFallbackException)
        {
            throw InvalidSource();
        }

        Dictionary<string, string> bodies = new(StringComparer.Ordinal);
        Dictionary<string, LiteralSpan> literals = new(StringComparer.Ordinal);
        int offset = 0;
        while (DeclarationsAndTrivia().Match(source, offset) is { Success: true } candidate)
        {
            offset = candidate.Index + candidate.Length;
            if (!candidate.Groups["declaration"].Success)
            {
                continue;
            }

            int lineStart = source.LastIndexOf('\n', candidate.Index) + 1;
            ReadOnlySpan<char> remaining = source.AsSpan(lineStart);
            Match opening = OpeningLine().Match(ReadLine(ref remaining, out string openingEnding).ToString());
            if (!opening.Success)
            {
                Group name = candidate.Groups["name"];
                throw candidate.Groups["type"].Value != "string" && name.Success
                    ? new FormatException($"Unsupported fixture declaration for '{name.Value}'.")
                    : InvalidSource();
            }

            Group quotes = opening.Groups["quotes"];
            string fixtureName = opening.Groups["name"].Value;
            int bodyStart = source.Length - remaining.Length;
            string body = ReadBody(ref remaining, quotes.Value, out int closingQuoteOffset);
            if (!bodies.TryAdd(fixtureName, body))
            {
                throw InvalidSource();
            }

            literals.Add(fixtureName, new(lineStart + quotes.Index, bodyStart + closingQuoteOffset + quotes.Length, openingEnding));

            // A fixture body can contain declaration-shaped text of its own.
            offset = source.Length - remaining.Length;
        }

        return new(bytes, source, bomLength, bodies, literals);
    }

    /// <summary>Replaces a single raw literal and copies the surrounding source bytes unchanged.</summary>
    internal byte[] Replace(string name, string body)
    {
        LiteralSpan literal = _literals[name];
        string quotes = ReplacementQuotes(body);
        string bodyLines = body.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace("\n", literal.LineEnding + BodyIndent, StringComparison.Ordinal);
        byte[] replacement = StrictUtf8.GetBytes($"{quotes}{literal.LineEnding}{BodyIndent}{bodyLines}{literal.LineEnding}{BodyIndent}{quotes}");

        int start = _bomLength + StrictUtf8.GetByteCount(_source.AsSpan(0, literal.Start));
        int end = start + StrictUtf8.GetByteCount(_source.AsSpan(literal.Start, literal.End - literal.Start));
        ReadOnlySpan<byte> suffix = OriginalBytes.AsSpan(end);
        byte[] candidate = new byte[start + replacement.Length + suffix.Length];
        OriginalBytes.AsSpan(0, start).CopyTo(candidate);
        replacement.CopyTo(candidate.AsSpan(start));
        suffix.CopyTo(candidate.AsSpan(start + replacement.Length));
        return candidate;
    }

    private static string ReplacementQuotes(string body)
    {
        int longest = 0;
        int run = 0;
        foreach (char character in body)
        {
            run = character == '"' ? run + 1 : 0;
            longest = Math.Max(longest, run);
        }

        return new string('"', Math.Max(3, longest + 1));
    }

    private static string ReadBody(ref ReadOnlySpan<char> remaining, string quotes, out int closingQuoteOffset)
    {
        int bodyLength = remaining.Length;
        string closing = BodyIndent + quotes + ";";
        StringBuilder body = new();
        string previousEnding = "";
        while (!remaining.IsEmpty)
        {
            int lineOffset = bodyLength - remaining.Length;
            ReadOnlySpan<char> line = ReadLine(ref remaining, out string lineEnding);
            if (line.SequenceEqual(closing))
            {
                closingQuoteOffset = lineOffset + BodyIndent.Length;
                return body.ToString();
            }

            if (!line.StartsWith(BodyIndent, StringComparison.Ordinal) || line.Contains('\r') ||
                line.Contains(quotes, StringComparison.Ordinal))
            {
                throw InvalidSource();
            }

            body.Append(previousEnding).Append(line[BodyIndent.Length..]);
            previousEnding = lineEnding;
        }

        throw InvalidSource();
    }

    private static ReadOnlySpan<char> ReadLine(ref ReadOnlySpan<char> remaining, out string lineEnding)
    {
        int newline = remaining.IndexOf('\n');
        if (newline < 0)
        {
            ReadOnlySpan<char> lastLine = remaining;
            remaining = [];
            lineEnding = "";
            return lastLine;
        }

        bool crlf = newline > 0 && remaining[newline - 1] == '\r';
        ReadOnlySpan<char> line = remaining[..(crlf ? newline - 1 : newline)];
        remaining = remaining[(newline + 1)..];
        lineEnding = crlf ? "\r\n" : "\n";
        return line;
    }

    private static FormatException InvalidSource() => new("Invalid fixture source.");

    private readonly record struct LiteralSpan(int Start, int End, string LineEnding);

    // Recognize declarations with other spacing or placement so unsupported syntax fails closed.
    [GeneratedRegex(LineComment + "|" + BlockComment +
        """|@"(?:""|[^"])*"|"(?:\\[^\r\n]|[^"\\\r\n])*"|(?<declaration>\b(?:public""" + TokenGap +
        OptionalNew + "const|const" + TokenGap + "public)" + TokenGap + StringType + OptionalName + ")",
        RegexOptions.CultureInvariant)]
    private static partial Regex DeclarationsAndTrivia();

    [GeneratedRegex("\\A    public const string (?<name>" + NamePattern + ") = (?<quotes>\"{3,})\\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex OpeningLine();
}
