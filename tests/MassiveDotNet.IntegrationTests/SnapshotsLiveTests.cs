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
        MassivePage<UniversalSnapshot> page = await Client.Snapshots.ListUniversalSnapshotsAsync(
            ticker: SetFilter.AnyOf("AAPL", "O:AAPL270115C00200000", "X:BTCUSD", "C:EURUSD", "I:SPX"),
            cancellationToken: Ct);

        UniversalSnapshot apple = Assert.Single(page.Results, snapshot => snapshot.Ticker == "AAPL");
        Assert.Null(apple.Error);
        Assert.NotNull(apple.Session);
        Assert.NotNull(apple.Session.Value.PreviousClose);
        Assert.Contains(page.Results, snapshot => snapshot.Ticker != "AAPL" && snapshot.Error == "NOT_ENTITLED");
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
    }
}
