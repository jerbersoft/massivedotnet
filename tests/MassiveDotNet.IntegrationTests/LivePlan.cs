namespace MassiveDotNet.IntegrationTests;

/// <summary>The Massive plan the live tier's key belongs to, read from <c>MASSIVE_PLAN</c>.</summary>
/// <remarks>
/// The two plans entitle different data, and a refusal the SDK did not cause would otherwise read as
/// a regression. A test that needs one plan's data skips under the other with a reason naming this
/// variable, rather than failing.
/// </remarks>
public enum LivePlan
{
    /// <summary>
    /// An individual plan: real-time SIP streaming and the financial statements. The default when
    /// <c>MASSIVE_PLAN</c> is unset, since every setup before the variable existed held one.
    /// </summary>
    Personal,

    /// <summary>
    /// A business plan: fair market value and minute aggregates on the business feed, without
    /// real-time SIP trades and quotes.
    /// </summary>
    Business,
}
