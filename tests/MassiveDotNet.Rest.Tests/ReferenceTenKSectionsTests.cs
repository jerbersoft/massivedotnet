using MassiveDotNet.Http;
using MassiveDotNet.Rest.Models;
using NodaTime;
using Xunit;

namespace MassiveDotNet.Rest.Tests;

/// <summary>
/// The 10-K sections: three filter shapes derived from the spec's suffix sets (D15), two
/// calendar-date ranges bound from the map (D-R9), and two revisions of one route sharing a
/// model, of which the served one keeps the plain name (D26).
/// </summary>
public sealed class ReferenceTenKSectionsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static (MassiveRestClient Client, MassiveHttpTransport Transport) Create(HttpMessageHandler handler)
    {
        HttpClient httpClient = new(handler) { BaseAddress = MassiveEndpoints.Production };
        MassiveHttpTransport transport = new(httpClient);
        return (new MassiveRestClient(transport), transport);
    }

    [Fact]
    public async Task RendersEveryFilterInDeclarationOrder()
    {
        StubHandler handler = new(Fixtures.ReferenceTenKSections);
        (MassiveRestClient client, MassiveHttpTransport transport) = Create(handler);

        using (client)
        using (transport)
        {
            await client.Reference.List10KSectionsAsync(
                cik: SetFilter.AnyOf("0000320193", "0000789019"),
                ticker: RangeFilter.Between("A", "N"),
                section: SetFilter.AnyOf("business", "risk_factors"),
                filingDate: RangeFilter.Gte(new LocalDate(2023, 1, 1)),
                periodEnd: RangeFilter.Lt(new LocalDate(2024, 1, 1)),
                limit: 2,
                sort: "period_end.desc",
                cancellationToken: Ct);
        }

        Assert.Equal(
            "https://api.massive.com/stocks/filings/10-K/vX/sections"
                + "?cik.any_of=0000320193,0000789019"
                + "&ticker.gte=A&ticker.lte=N"
                + "&section.any_of=business,risk_factors"
                + "&filing_date.gte=2023-01-01"
                + "&period_end.lt=2024-01-01"
                + "&limit=2&sort=period_end.desc",
            handler.LastRequestUri?.ToString());
    }

    [Fact]
    public async Task DeserializesTheLiveCapture()
    {
        StubHandler handler = new(Fixtures.ReferenceTenKSections);
        (MassiveRestClient client, MassiveHttpTransport transport) = Create(handler);

        MassivePage<TenKSection> page;

        using (client)
        using (transport)
        {
            page = await client.Reference.List10KSectionsAsync(ticker: "AAPL", section: "business", cancellationToken: Ct);
        }

        TenKSection section = Assert.Single(page.Results);
        Assert.True(page.HasMore);
        Assert.Equal("fixture-capture", page.RequestId);

        Assert.Equal("0000320193", section.Cik);
        Assert.Equal("AAPL", section.Ticker);
        Assert.Equal("business", section.Section);
        Assert.Equal(new LocalDate(2023, 11, 3), section.FilingDate);
        Assert.Equal(new LocalDate(2023, 9, 30), section.PeriodEnd);
        Assert.Equal("https://www.sec.gov/Archives/edgar/data/320193/0000320193-23-000106.txt", section.FilingUrl);
        Assert.StartsWith("Item 1.    Business\nCompany Background\n", section.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheVx0RevisionBuildsItsOwnPathOverTheSameModel()
    {
        // Both revisions are declared, so both ship (rule 2); the vX_0 one carries its segment in
        // its name because the vX one is served (D26), and its path is its own.
        StubHandler handler = new(Fixtures.ReferenceTenKSections);
        (MassiveRestClient client, MassiveHttpTransport transport) = Create(handler);

        MassivePage<TenKSection> page;

        using (client)
        using (transport)
        {
            page = await client.Reference.List10KSectionsVx0Async(ticker: "AAPL", limit: 1, cancellationToken: Ct);
        }

        Assert.Equal("https://api.massive.com/stocks/filings/10-K/vX_0/sections?ticker=AAPL&limit=1", handler.LastRequestUri?.ToString());
        Assert.Equal("AAPL", page.Results[0].Ticker);
    }

    [Fact]
    public async Task EnumerateFollowsTheLiveCaptureCursorThenRejectsItsRepetition()
    {
        // The stub replays the capture, so the traversal follows its same-origin cursor once
        // (D14) and rejects the repeated cursor after yielding the second page (D29).
        PagingStubHandler handler = new(Fixtures.ReferenceTenKSections);
        (MassiveRestClient client, MassiveHttpTransport transport) = Create(handler);

        List<string?> tickers = [];

        using (client)
        using (transport)
        {
            MassiveApiException exception = await Assert.ThrowsAsync<MassiveApiException>(async () =>
            {
                await foreach (TenKSection section in client.Reference.Enumerate10KSectionsAsync(section: "business", cancellationToken: Ct))
                {
                    tickers.Add(section.Ticker);

                    // Bound the enumeration if the repeated-cursor guard regresses.
                    if (tickers.Count == 3)
                    {
                        break;
                    }
                }
            });

            Assert.Contains("same 'next_url' cursor twice in a row", exception.Message, StringComparison.Ordinal);
        }

        Assert.Equal(["AAPL", "AAPL"], tickers);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal("https://api.massive.com/?cursor=fixture-capture", handler.Requests[1].AbsoluteUri);
    }
}
