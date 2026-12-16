using Xunit;

namespace MassiveDotNet.IntegrationTests;

/// <summary>
/// Locates the Massive API key for locally run integration tests, and the plan that key belongs to.
/// </summary>
/// <remarks>
/// Each is looked up from its environment variable first — <c>MASSIVE_API_KEY</c> and
/// <c>MASSIVE_PLAN</c> — then from a gitignored <c>.env</c> at the repository root. The key is never
/// committed and never reaches CI (constitution rule 13).
/// </remarks>
internal static class LiveCredentials
{
    private const string KeyVariable = "MASSIVE_API_KEY";
    private const string PlanVariable = "MASSIVE_PLAN";

    private static readonly Lazy<string?> Key =
        new(() => Resolve(KeyVariable), LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly Lazy<LivePlan> SelectedPlan =
        new(() => ParsePlan(Resolve(PlanVariable)), LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The resolved API key, or <see langword="null"/> when none is available.</summary>
    public static string? ApiKey => Key.Value;

    /// <summary>Whether a key was found, and integration tests can therefore run.</summary>
    public static bool IsAvailable => !string.IsNullOrWhiteSpace(Key.Value);

    /// <summary>
    /// The plan the key belongs to. Throws when <c>MASSIVE_PLAN</c> names neither plan.
    /// </summary>
    public static LivePlan Plan => SelectedPlan.Value;

    /// <summary>Explains how to supply a key, for the skip message when none is present.</summary>
    public const string MissingKeyReason =
        "No Massive API key found. These tests call the live API and are intended to be run "
        + "locally: set MASSIVE_API_KEY, or place it in a .env file at the repository root. "
        + "CI never runs them (constitution rule 13).";

    /// <summary>
    /// Skips the running test unless a key is configured and, when <paramref name="plan"/> is given,
    /// unless the key belongs to that plan.
    /// </summary>
    /// <remarks>
    /// The plan is read even when <paramref name="plan"/> is <see langword="null"/>, so a misspelt
    /// <c>MASSIVE_PLAN</c> fails every live test rather than only the ones that name a plan — a typo
    /// that quietly ran the wrong set would read as green.
    /// </remarks>
    /// <param name="plan">The plan the test needs, or <see langword="null"/> when any plan serves.</param>
    public static void Require(LivePlan? plan = null)
    {
        Assert.SkipUnless(IsAvailable, MissingKeyReason);

        LivePlan selected = Plan;

        if (plan is { } required && selected != required)
        {
            Assert.Skip(
                $"Needs a {Name(required)}-plan key, and MASSIVE_PLAN is {Name(selected)}. Set "
                + $"MASSIVE_PLAN={Name(required)} with a key on that plan to run it.");
        }
    }

    /// <summary>Reads a <c>MASSIVE_PLAN</c> value: unset means personal, and case is ignored.</summary>
    /// <remarks>
    /// An unknown value is refused rather than defaulted, and is not repeated in the message: the
    /// likeliest wrong value here is a key pasted onto the wrong line (rule 11).
    /// </remarks>
    /// <param name="value">The raw value, or <see langword="null"/> when the variable is unset.</param>
    /// <returns>The plan the value names.</returns>
    /// <exception cref="InvalidOperationException">The value names neither plan.</exception>
    internal static LivePlan ParsePlan(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return LivePlan.Personal;
        }

        string trimmed = value.Trim();

        if (trimmed.Equals("personal", StringComparison.OrdinalIgnoreCase))
        {
            return LivePlan.Personal;
        }

        if (trimmed.Equals("business", StringComparison.OrdinalIgnoreCase))
        {
            return LivePlan.Business;
        }

        throw new InvalidOperationException(
            "MASSIVE_PLAN names neither plan: set it to 'personal' or 'business', or remove it for "
            + "personal. The value is not repeated here, in case a key landed on the wrong line.");
    }

    private static string Name(LivePlan plan) => plan == LivePlan.Business ? "business" : "personal";

    private static string? Resolve(string variableName)
    {
        string? fromEnvironment = Environment.GetEnvironmentVariable(variableName);

        if (!string.IsNullOrWhiteSpace(fromEnvironment))
        {
            return fromEnvironment.Trim();
        }

        string? envFile = FindEnvFile();

        if (envFile is null)
        {
            return null;
        }

        foreach (string line in File.ReadLines(envFile))
        {
            string trimmed = line.Trim();

            if (trimmed.Length == 0 || trimmed[0] == '#')
            {
                continue;
            }

            int separator = trimmed.IndexOf('=');

            if (separator <= 0 || !trimmed.AsSpan(0, separator).Trim().SequenceEqual(variableName))
            {
                continue;
            }

            return trimmed[(separator + 1)..].Trim().Trim('"', '\'');
        }

        return null;
    }

    private static string? FindEnvFile()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);

        while (directory is not null)
        {
            string candidate = Path.Combine(directory.FullName, ".env");

            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        return null;
    }
}
