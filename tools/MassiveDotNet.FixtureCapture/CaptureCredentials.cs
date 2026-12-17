namespace MassiveDotNet.FixtureCapture;

/// <summary>Resolves credentials for local capture from the environment and checkout settings.</summary>
internal sealed class CaptureCredentials(Func<string, string?> environment, Func<IEnumerable<string>> settings)
{
    private readonly Lazy<string[]> _settings = new(() => settings().ToArray());

    /// <summary>Resolves the selected plan, defaulting to personal when no plan is set.</summary>
    internal string ResolvePlan()
    {
        string? plan = Resolve("MASSIVE_PLAN");
        if (plan is null || plan.Equals("personal", StringComparison.OrdinalIgnoreCase))
        {
            return "personal";
        }

        if (plan.Equals("business", StringComparison.OrdinalIgnoreCase))
        {
            return "business";
        }

        throw new CaptureCredentialsException("MASSIVE_PLAN must be personal or business.");
    }

    /// <summary>Resolves a key that can be placed in a Bearer header.</summary>
    internal string RequireKey()
    {
        string key = ResolveKey() ?? throw new CaptureCredentialsException("MASSIVE_API_KEY is required.");
        if (!IsBearerToken(key))
        {
            throw new CaptureCredentialsException("MASSIVE_API_KEY has an invalid Bearer token format.");
        }

        return key;
    }

    /// <summary>Resolves the configured key for diagnostic redaction, even if a request will be skipped.</summary>
    internal string? ResolveKey() => Resolve("MASSIVE_API_KEY");

    private string? Resolve(string name)
    {
        string? fromEnvironment = environment(name)?.Trim();
        if (!string.IsNullOrEmpty(fromEnvironment))
        {
            return fromEnvironment;
        }

        foreach (string line in _settings.Value)
        {
            ReadOnlySpan<char> assignment = line.AsSpan().Trim();
            if (assignment.IsEmpty || assignment[0] == '#')
            {
                continue;
            }

            int separator = assignment.IndexOf('=');
            if (separator < 0 || !assignment[..separator].Trim().SequenceEqual(name))
            {
                continue;
            }

            ReadOnlySpan<char> value = assignment[(separator + 1)..].Trim();
            if (value.Length >= 2 && value[0] is '\'' or '"' && value[^1] == value[0])
            {
                value = value[1..^1];
            }

            return value.IsWhiteSpace() ? null : value.ToString();
        }

        return null;
    }

    private static bool IsBearerToken(ReadOnlySpan<char> key)
    {
        int padding = key.IndexOf('=');
        if (padding >= 0 && key[padding..].IndexOfAnyExcept('=') >= 0)
        {
            return false;
        }

        ReadOnlySpan<char> token = padding < 0 ? key : key[..padding];
        foreach (char character in token)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character is not ('-' or '.' or '_' or '~' or '+' or '/'))
            {
                return false;
            }
        }

        return !token.IsEmpty;
    }
}

/// <summary>A credential failure with a diagnostic that can be displayed to the operator.</summary>
internal sealed class CaptureCredentialsException(string message) : Exception(message);
