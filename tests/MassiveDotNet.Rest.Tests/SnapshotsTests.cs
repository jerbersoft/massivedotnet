using MassiveDotNet.Http;
using MassiveDotNet.Rest.Models;
using NodaTime;
using Xunit;

namespace MassiveDotNet.Rest.Tests;

/// <summary>The universal snapshot's published shape, live wire data, and cursor traversal.</summary>
public sealed class SnapshotsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static HttpClient CreateHttpClient(HttpMessageHandler handler) =>
        new(handler) { BaseAddress = MassiveEndpoints.Production };

    private static async Task<MassivePage<UniversalSnapshot>> ReadPageAsync(string body)
    {
        using HttpClient httpClient = CreateHttpClient(new StubHandler(body));
        using MassiveHttpTransport transport = new(httpClient);
        using MassiveRestClient client = new(transport);

        return await client.Snapshots.ListUniversalSnapshotsAsync(cancellationToken: Ct);
    }

    [Fact]
    public async Task DeserializesThePublishedUniversalSnapshotSample()
    {
        MassivePage<UniversalSnapshot> page = await ReadPageAsync(Fixtures.SnapshotsUniversal);

        Assert.Equal("abc123", page.RequestId);
        Assert.False(page.HasMore);
        Assert.Collection(
            page.Results,
            option =>
            {
                Assert.Equal("O:NCLH221014C00005000", option.Ticker);
                Assert.Equal("options", option.Type);
                Assert.Equal(171.075, option.BreakEvenPrice);
                Assert.Equal(8921, option.OpenInterest);
                Assert.Equal(0.3048997097864957, option.ImpliedVolatility);
                Assert.NotNull(option.Details);
                Assert.Equal(new LocalDate(2022, 10, 14), option.Details.ExpirationDate);
                Assert.Equal(5, option.Details.StrikePrice);
                Assert.Equal(0.5520187372272933, option.Greeks?.Delta);
                Assert.Equal(21.075, option.LastQuote?.Midpoint);
                Assert.Equal(1636573458756383500L, option.LastQuote?.UpdatedNanoseconds);
                Assert.Equal(NodaConstants.UnixEpoch + Duration.FromNanoseconds(1636573458756383500), option.LastQuote?.Updated);
                Assert.Equal(209, Assert.Single(option.LastTrade?.Conditions ?? []));
                Assert.Equal(1675280958783136800L, option.LastTrade?.SipTimestampNanoseconds);
                Assert.Equal(NodaConstants.UnixEpoch + Duration.FromNanoseconds(1675280958783136800), option.LastTrade?.SipTimestamp);
                Assert.Equal(-0.894, option.Session?.RegularTradingChangePercent);
                Assert.Equal(147.951, option.UnderlyingAsset?.Price);
                Assert.Equal(1636573459862384600L, option.UnderlyingAsset?.UpdatedNanoseconds);
                Assert.Equal(NodaConstants.UnixEpoch + Duration.FromNanoseconds(1636573459862384600), option.UnderlyingAsset?.Updated);
            },
            stock =>
            {
                Assert.Equal("AAPL", stock.Ticker);
                Assert.Equal("stocks", stock.Type);
                Assert.Equal(0.05, stock.FairMarketValue);
                Assert.Equal(412.05, stock.LastMinute?.Close);
                Assert.Equal(610.0m, stock.LastMinute?.DecimalVolume);
                Assert.Null(stock.LastMinute?.Updated);
                Assert.Equal("4064", stock.LastTrade?.TradeId);
                Assert.Equal(2.0m, stock.LastTrade?.DecimalSize);
                Assert.Equal(1675280958783136800L, stock.LastTrade?.UpdatedNanoseconds);
                Assert.Equal(NodaConstants.UnixEpoch + Duration.FromNanoseconds(1675280958783136800), stock.LastTrade?.Updated);
                Assert.Equal(37.0m, stock.Session?.DecimalVolume);
                Assert.Null(stock.Details);
            },
            missing => Assert.Equal(
                new UniversalSnapshot { Ticker = "TSLAAPL", Error = "NOT_FOUND", Message = "Ticker not found." },
                missing));
    }

    [Fact]
    public async Task ReadsLiveFairMarketValuesWithNanosecondPrecision()
    {
        MassivePage<UniversalSnapshot> page = await ReadPageAsync(Fixtures.SnapshotsUniversalLive);

        Assert.Collection(
            page.Results,
            apple =>
            {
                Assert.Equal("AAPL", apple.Ticker);
                Assert.Equal(328.505, apple.FairMarketValue);
                Assert.Equal(1797495596452398336L, apple.FairMarketValueUpdatedNanoseconds);
                Assert.Equal(NodaConstants.UnixEpoch + Duration.FromNanoseconds(1797495596452398336), apple.FairMarketValueUpdated);
            },
            microsoft =>
            {
                Assert.Equal("MSFT", microsoft.Ticker);
                Assert.Equal(429.701, microsoft.FairMarketValue);
                Assert.Equal(1797495593572924928L, microsoft.FairMarketValueUpdatedNanoseconds);
                Assert.Equal(NodaConstants.UnixEpoch + Duration.FromNanoseconds(1797495593572924928), microsoft.FairMarketValueUpdated);
            });
    }

    [Fact]
    public async Task ReadsOvernightSessionAndMinuteUpdatesFromTheWire()
    {
        MassivePage<UniversalSnapshot> page = await ReadPageAsync(Fixtures.SnapshotsUniversalLive);
        UniversalSnapshot snapshot = page.Results[0];

        Assert.Equal("overnight_trading", snapshot.MarketStatus);
        Assert.Equal(1.935, snapshot.Session?.OvernightTradingChange);
        Assert.Equal(0.593, snapshot.Session?.OvernightTradingChangePercent);
        Assert.Equal(121648.344139m, snapshot.Session?.DecimalVolume);
        Assert.Equal(1797495541077527740L, snapshot.Session?.UpdatedNanoseconds);
        Assert.Equal(NodaConstants.UnixEpoch + Duration.FromNanoseconds(1797495541077527740), snapshot.Session?.Updated);
        Assert.Equal(1797495601079423465L, snapshot.LastMinute?.UpdatedNanoseconds);
        Assert.Equal(NodaConstants.UnixEpoch + Duration.FromNanoseconds(1797495601079423465), snapshot.LastMinute?.Updated);
    }

    [Fact]
    public async Task ReadsSnapshotAndParticipantTimestampsWhenPresent()
    {
        MassivePage<UniversalSnapshot> page = await ReadPageAsync("""
            {
              "status": "OK",
              "results": [
                {
                  "ticker": "AAPL",
                  "last_updated": 1675280958783136801,
                  "last_trade": { "price": 0.05, "size": 2, "participant_timestamp": 1675280958783136802 }
                }
              ]
            }
            """);

        UniversalSnapshot snapshot = Assert.Single(page.Results);
        Assert.Equal(1675280958783136801L, snapshot.UpdatedNanoseconds);
        Assert.Equal(NodaConstants.UnixEpoch + Duration.FromNanoseconds(1675280958783136801), snapshot.Updated);
        Assert.Equal(1675280958783136802L, snapshot.LastTrade?.ParticipantTimestampNanoseconds);
        Assert.Equal(NodaConstants.UnixEpoch + Duration.FromNanoseconds(1675280958783136802), snapshot.LastTrade?.ParticipantTimestamp);
    }

    [Fact]
    public async Task ReadsPerTickerErrorsBesideEntitledData()
    {
        MassivePage<UniversalSnapshot> page = await ReadPageAsync(Fixtures.SnapshotsUniversalMixedLive);

        Assert.Equal(["AAPL", "O:AAPL270115C00200000", "X:BTCUSD", "C:EURUSD", "I:SPX"],
            page.Results.Select(snapshot => snapshot.Ticker));

        UniversalSnapshot apple = page.Results[0];
        Assert.Equal("Apple Inc.", apple.Name);
        Assert.Null(apple.Error);
        Assert.Null(apple.Message);
        Assert.Equal(328.505, apple.Session?.Close);
        Assert.NotNull(apple.LastQuote);
        Assert.NotNull(apple.LastTrade);
        Assert.NotNull(apple.LastMinute);

        Assert.All(page.Results.Skip(1), snapshot =>
        {
            Assert.Equal(new UniversalSnapshot
            {
                Ticker = snapshot.Ticker,
                Error = "NOT_ENTITLED",
                Message = "Not entitled to this ticker.",
            }, snapshot);
            Assert.Null(snapshot.Updated);
            Assert.Null(snapshot.FairMarketValueUpdated);
        });
    }

    [Fact]
    public async Task RendersTheTickerSetAsOneEscapedQueryParameter()
    {
        StubHandler handler = new(Fixtures.SnapshotsUniversal);
        using HttpClient httpClient = CreateHttpClient(handler);
        using MassiveHttpTransport transport = new(httpClient);
        using MassiveRestClient client = new(transport);

        await client.Snapshots.ListUniversalSnapshotsAsync(
            ticker: SetFilter.AnyOf("AAPL", "O:AAPL270115C00200000"), cancellationToken: Ct);

        Assert.Equal(
            "https://api.massive.com/v3/snapshot?ticker.any_of=AAPL,O%3AAAPL270115C00200000",
            handler.LastRequestUri?.AbsoluteUri);
    }

    [Fact]
    public async Task RendersMarketAndPagingParametersAndReportsTheNextPage()
    {
        StubHandler handler = new(Fixtures.SnapshotsUniversalPageLive);
        using HttpClient httpClient = CreateHttpClient(handler);
        using MassiveHttpTransport transport = new(httpClient);
        using MassiveRestClient client = new(transport);

        MassivePage<UniversalSnapshot> page = await client.Snapshots.ListUniversalSnapshotsAsync(
            type: MarketType.Stocks, order: SortOrder.Ascending, limit: 2, sort: "ticker", cancellationToken: Ct);

        Assert.Equal(
            "https://api.massive.com/v3/snapshot?type=stocks&order=asc&limit=2&sort=ticker",
            handler.LastRequestUri?.AbsoluteUri);
        Assert.True(page.HasMore);
        Assert.Equal(["A", "AA"], page.Results.Select(snapshot => snapshot.Ticker));
    }

    [Fact]
    public async Task EnumeratesTwoPagesByFollowingTheCursorVerbatim()
    {
        PagingStubHandler handler = new(Fixtures.SnapshotsUniversalPageLive, Fixtures.SnapshotsUniversalLive);
        using HttpClient httpClient = CreateHttpClient(handler);
        using MassiveHttpTransport transport = new(httpClient);
        using MassiveRestClient client = new(transport);
        List<string> tickers = [];

        await foreach (UniversalSnapshot snapshot in client.Snapshots.EnumerateUniversalSnapshotsAsync(
            type: MarketType.Stocks, limit: 2, cancellationToken: Ct))
        {
            tickers.Add(snapshot.Ticker);
        }

        Assert.Equal(["A", "AA", "AAPL", "MSFT"], tickers);
        Assert.Equal(
            [
                "https://api.massive.com/v3/snapshot?type=stocks&limit=2",
                "https://api.massive.com/v3/snapshot?cursor="
                    + "bGltaXQ9MiZvcmRlcj1hc2Mmc29ydD10aWNrZXImdGlja2VyLmd0PUFBJnRpY2tlci5sdGU9JnR5cGU9c3RvY2tz",
            ],
            handler.Requests.Select(uri => uri.AbsoluteUri));
    }
}
