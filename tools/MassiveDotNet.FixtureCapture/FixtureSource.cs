using System.Text;
using System.Text.RegularExpressions;

namespace MassiveDotNet.FixtureCapture;

/// <summary>Reads the raw string constants backing the REST fixture tests.</summary>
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

    /// <summary>Gets the logical raw string bodies keyed by their fixture names.</summary>
    internal IReadOnlyDictionary<string, string> Bodies { get; }

    private FixtureSource(IReadOnlyDictionary<string, string> bodies) => Bodies = bodies;

    /// <summary>Inventories UTF-8 fixture source and refuses unsupported constant declarations.</summary>
    internal static FixtureSource Parse(byte[] bytes)
    {
        string source;
        try
        {
            source = StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            throw InvalidSource();
        }

        if (source.StartsWith('\uFEFF'))
        {
            source = source[1..];
        }

        Dictionary<string, string> bodies = new(StringComparer.Ordinal);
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
            Match opening = OpeningLine().Match(ReadLine(ref remaining, out _).ToString());
            if (!opening.Success)
            {
                Group name = candidate.Groups["name"];
                throw candidate.Groups["type"].Value != "string" && name.Success
                    ? new FormatException($"Unsupported fixture declaration for '{name.Value}'.")
                    : InvalidSource();
            }

            string body = ReadBody(ref remaining, opening.Groups["quotes"].Value);
            if (!bodies.TryAdd(opening.Groups["name"].Value, body))
            {
                throw InvalidSource();
            }

            // A fixture body can contain declaration-shaped text of its own.
            offset = source.Length - remaining.Length;
        }

        return new(bodies);
    }

    private static string ReadBody(ref ReadOnlySpan<char> remaining, string quotes)
    {
        string closing = BodyIndent + quotes + ";";
        StringBuilder body = new();
        string previousEnding = "";
        while (!remaining.IsEmpty)
        {
            ReadOnlySpan<char> line = ReadLine(ref remaining, out string lineEnding);
            if (line.SequenceEqual(closing))
            {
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
