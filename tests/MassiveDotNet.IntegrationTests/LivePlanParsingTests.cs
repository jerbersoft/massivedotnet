using Xunit;

namespace MassiveDotNet.IntegrationTests;

/// <summary>
/// How <c>MASSIVE_PLAN</c> is read. Pure parsing, needing no key and no network, but it lives with
/// the live tier it configures, so it carries that tier's category and CI never runs it.
/// </summary>
[Trait("Category", "Integration")]
public sealed class LivePlanParsingTests
{
    /// <summary>An unset plan keeps every existing setup on the plan it has always tested.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AnUnsetPlanMeansPersonal(string? value) =>
        Assert.Equal(LivePlan.Personal, LiveCredentials.ParsePlan(value));

    [Theory]
    [InlineData("personal", LivePlan.Personal)]
    [InlineData("Personal", LivePlan.Personal)]
    [InlineData("business", LivePlan.Business)]
    [InlineData("BUSINESS", LivePlan.Business)]
    public void PlanNamesAreReadWithoutRegardToCase(string value, LivePlan expected) =>
        Assert.Equal(expected, LiveCredentials.ParsePlan(value));

    /// <summary>
    /// A typo must not quietly pick a plan, and the value is not echoed: the likeliest wrong value in
    /// this variable is a key pasted onto the line below the one it belonged on (rule 11).
    /// </summary>
    [Fact]
    public void AnUnknownPlanFailsWithoutEchoingTheValue()
    {
        InvalidOperationException error =
            Assert.Throws<InvalidOperationException>(() => LiveCredentials.ParsePlan("buisness"));

        Assert.Contains("personal", error.Message, StringComparison.Ordinal);
        Assert.Contains("business", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("buisness", error.Message, StringComparison.Ordinal);
    }
}
