using System.Net;
using MassiveDotNet.Rest.Models;
using NodaTime;
using Xunit;

namespace MassiveDotNet.IntegrationTests;

/// <summary>Verifies the universal snapshot's entitlements, filter restriction, and pagination.</summary>
public sealed class SnapshotsLiveTests : LiveApiTest
{
    [Fact]
    public async Task MixedTickersReturnEntitledDataBesidePerTickerErrors()
    {
        string[] requestedTickers = ["AAPL", "O:AAPL270115C00200000", "X:BTCUSD", "C:EURUSD", "I:SPX"];
        MassivePage<UniversalSnapshot> page = await Client.Snapshots.ListUniversalSnapshotsAsync(
            ticker: SetFilter.AnyOf(requestedTickers), cancellationToken: Ct);

        Assert.Equal(
            requestedTickers.Order(StringComparer.Ordinal),
            page.Results.Select(snapshot => snapshot.Ticker).Order(StringComparer.Ordinal));

        foreach (UniversalSnapshot snapshot in page.Results)
        {
            bool hasData = snapshot is
                { Session: not null } or { LastMinute: not null } or { LastQuote: not null } or { LastTrade: not null }
                or { FairMarketValue: not null } or { Value: not null } or { Details: not null } or { UnderlyingAsset: not null }
                or { Greeks: not null } or { ImpliedVolatility: not null } or { OpenInterest: not null } or { BreakEvenPrice: not null };

            if (snapshot.Error is { } error)
            {
                Assert.False(string.IsNullOrWhiteSpace(error), $"Expected an error code for {snapshot.Ticker}.");
                Assert.False(hasData, $"Expected an error-only row for {snapshot.Ticker}.");
            }
            else
            {
                Assert.True(hasData, $"Expected snapshot data for {snapshot.Ticker}.");
            }
        }

        // On 2026-12-17 the Stocks Business key returned AAPL data and four NOT_ENTITLED rows.
        if (LiveCredentials.Plan == LivePlan.Business)
        {
            UniversalSnapshot apple = Assert.Single(page.Results, snapshot => snapshot.Ticker == "AAPL");
            Assert.Null(apple.Error);
            Assert.NotNull(apple.Session?.PreviousClose);
            Assert.All(
                page.Results.Where(snapshot => snapshot.Ticker != "AAPL"),
                snapshot => Assert.Equal("NOT_ENTITLED", snapshot.Error));
        }
    }

    /// <summary>On 2026-12-17, a Stocks Business key returned a current value and update timestamp for AAPL.</summary>
    [Fact]
    public async Task ABusinessPlanReturnsFairMarketValueWithARecentTimestamp()
    {
        LiveCredentials.Require(LivePlan.Business);

        MassivePage<UniversalSnapshot> page = await Client.Snapshots.ListUniversalSnapshotsAsync(
            ticker: "AAPL", cancellationToken: Ct);
        UniversalSnapshot apple = Assert.Single(page.Results);

        Assert.Equal("AAPL", apple.Ticker);
        Assert.True(apple.FairMarketValue > 0);
        Assert.NotNull(apple.FairMarketValueUpdated);
        Instant now = SystemClock.Instance.GetCurrentInstant();
        Assert.InRange(apple.FairMarketValueUpdated.Value, now - Duration.FromDays(5), now);
    }

    /// <summary>On 2026-12-17, combining <c>ticker.any_of</c> with <c>type</c> returned HTTP 400 (D21).</summary>
    [Fact]
    public async Task RejectsATickerSetCombinedWithType()
    {
        MassiveApiException exception = await Assert.ThrowsAsync<MassiveApiException>(() =>
            Client.Snapshots.ListUniversalSnapshotsAsync(
                ticker: SetFilter.AnyOf("AAPL", "MSFT"), type: MarketType.Stocks, cancellationToken: Ct));

        Assert.Equal(HttpStatusCode.BadRequest, exception.StatusCode);
        Assert.Equal("Cannot specify tickers and type.", exception.Message);
    }

    [Fact]
    public async Task EnumerateCrossesARealPageBoundary()
    {
        MassivePage<UniversalSnapshot> firstPage = await Client.Snapshots.ListUniversalSnapshotsAsync(
            type: MarketType.Stocks, order: SortOrder.Ascending, limit: 2, sort: "ticker", cancellationToken: Ct);

        Assert.Equal(2, firstPage.Results.Length);
        Assert.True(firstPage.HasMore);

        List<string> tickers = [];

        await foreach (UniversalSnapshot snapshot in Client.Snapshots.EnumerateUniversalSnapshotsAsync(
            type: MarketType.Stocks, order: SortOrder.Ascending, limit: 2, sort: "ticker", cancellationToken: Ct))
        {
            tickers.Add(snapshot.Ticker);

            if (tickers.Count == 3)
            {
                break;
            }
        }

        Assert.Equal(3, tickers.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(tickers.Order(StringComparer.Ordinal), tickers);
        Assert.Equal(firstPage.Results.Select(snapshot => snapshot.Ticker), tickers.Take(2));
    }
}
