using MassiveDotNet.Http;
using MassiveDotNet.Rest.Models;
using NodaTime;
using Xunit;

namespace MassiveDotNet.Rest.Tests;

/// <summary>
/// The 8-K disclosures and text: an array filter over <c>tickers</c>, a set filter over
/// <c>cik</c>, a date bound from the map as a full filter on one route and a range on the other
/// (D-R9), and deserialization of the live captures.
/// </summary>
public sealed class ReferenceEightKTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static (MassiveRestClient Client, MassiveHttpTransport Transport) Create(HttpMessageHandler handler)
    {
        HttpClient httpClient = new(handler) { BaseAddress = MassiveEndpoints.Production };
        MassiveHttpTransport transport = new(httpClient);
        return (new MassiveRestClient(transport), transport);
    }

    [Fact]
    public async Task DisclosuresRenderEveryFilterInDeclarationOrder()
    {
        StubHandler handler = new(Fixtures.ReferenceEightKDisclosures);
        (MassiveRestClient client, MassiveHttpTransport transport) = Create(handler);

        using (client)
        using (transport)
        {
            await client.Reference.List8KDisclosuresAsync(
                cik: SetFilter.AnyOf("0000320193", "0000004962"),
                tickers: ArrayFilter.AllOf("AAPL", "AXP"),
                filingDate: RangeFilter.Between(new LocalDate(2025, 1, 1), new LocalDate(2025, 1, 31)),
                tertiaryCategory: "quarterly_results",
                limit: 2,
                sort: "filing_date.desc",
                cancellationToken: Ct);
        }

        Assert.Equal(
            "https://api.massive.com/stocks/filings/8-K/vX/disclosures"
                + "?cik.any_of=0000320193,0000004962"
                + "&tickers.all_of=AAPL,AXP"
                + "&filing_date.gte=2025-01-01&filing_date.lte=2025-01-31"
                + "&tertiary_category=quarterly_results"
                + "&limit=2&sort=filing_date.desc",
            handler.LastRequestUri?.ToString());
    }

    [Fact]
    public async Task DisclosuresRenderTheEqualityForms()
    {
        StubHandler handler = new(Fixtures.ReferenceEightKDisclosures);
        (MassiveRestClient client, MassiveHttpTransport transport) = Create(handler);

        using (client)
        using (transport)
        {
            await client.Reference.List8KDisclosuresAsync(
                cik: "0000320193",
                tickers: ArrayFilter.Contains("AAPL"),
                filingDate: new LocalDate(2025, 1, 14),
                cancellationToken: Ct);
        }

        Assert.Equal(
            "https://api.massive.com/stocks/filings/8-K/vX/disclosures?cik=0000320193&tickers=AAPL&filing_date=2025-01-14",
            handler.LastRequestUri?.ToString());
    }

    [Fact]
    public async Task DisclosuresDeserializeTheLiveCapture()
    {
        StubHandler handler = new(Fixtures.ReferenceEightKDisclosures);
        (MassiveRestClient client, MassiveHttpTransport transport) = Create(handler);

        MassivePage<EightKDisclosure> page;

        using (client)
        using (transport)
        {
            page = await client.Reference.List8KDisclosuresAsync(tickers: ArrayFilter.Contains("AAPL"), cancellationToken: Ct);
        }

        Assert.Equal(2, page.Results.Length);
        Assert.True(page.HasMore);

        EightKDisclosure disclosure = page.Results[0];
        Assert.Equal("0001140361-26-042798", disclosure.AccessionNumber);
        Assert.Equal("0000320193", disclosure.Cik);
        Assert.Equal(new LocalDate(2026, 11, 9), disclosure.FilingDate);
        Assert.Equal("capital_and_financing", disclosure.PrimaryCategory);
        Assert.Equal("debt_activity", disclosure.SecondaryCategory);
        Assert.Equal("debt_issuance", disclosure.TertiaryCategory);
        Assert.Equal(["AAPL"], disclosure.Tickers!);
        Assert.StartsWith("On November 9, 2026, Apple Inc.", disclosure.SupportingText, StringComparison.Ordinal);

        Assert.Equal(["AAPL"], page.Results[1].Tickers!);
        Assert.Equal("underwriting_agreement", page.Results[1].TertiaryCategory);
    }

    [Fact]
    public async Task TextRendersEveryFilterInDeclarationOrder()
    {
        StubHandler handler = new(Fixtures.ReferenceEightKText);
        (MassiveRestClient client, MassiveHttpTransport transport) = Create(handler);

        using (client)
        using (transport)
        {
            await client.Reference.List8KTextAsync(
                cik: "0000004962",
                ticker: RangeFilter.Gte("A"),
                formType: SetFilter.AnyOf("8-K", "10-K"),
                filingDate: RangeFilter.Lte(new LocalDate(2025, 1, 31)),
                limit: 2,
                sort: "filing_date.desc",
                cancellationToken: Ct);
        }

        Assert.Equal(
            "https://api.massive.com/stocks/filings/8-K/vX/text"
                + "?cik=0000004962&ticker.gte=A&form_type.any_of=8-K,10-K&filing_date.lte=2025-01-31&limit=2&sort=filing_date.desc",
            handler.LastRequestUri?.ToString());
    }

    [Fact]
    public async Task TextDeserializesTheLiveCapture()
    {
        StubHandler handler = new(Fixtures.ReferenceEightKText);
        (MassiveRestClient client, MassiveHttpTransport transport) = Create(handler);

        MassivePage<EightKText> page;

        using (client)
        using (transport)
        {
            page = await client.Reference.List8KTextAsync(ticker: "AAPL", cancellationToken: Ct);
        }

        Assert.Equal(2, page.Results.Length);
        Assert.True(page.HasMore);

        EightKText text = page.Results[0];
        Assert.Equal("0001140361-26-042798", text.AccessionNumber);
        Assert.Equal("AAPL", text.Ticker);
        Assert.Equal("8-K", text.FormType);
        Assert.Equal(new LocalDate(2026, 11, 9), text.FilingDate);
        Assert.StartsWith("Item 8.01\nOther Events.\n", text.ItemsText, StringComparison.Ordinal);

        Assert.Equal("AAPL", page.Results[1].Ticker);
        Assert.Equal("0000320193-26-000024", page.Results[1].AccessionNumber);
    }

    [Fact]
    public async Task EnumerateTextYieldsTheFirstPageOfTheLiveCaptureInOrder()
    {
        PagingStubHandler handler = new(Fixtures.ReferenceEightKText);
        (MassiveRestClient client, MassiveHttpTransport transport) = Create(handler);

        List<(string? Ticker, string? AccessionNumber)> filings = [];

        using (client)
        using (transport)
        {
            await foreach (EightKText text in client.Reference.Enumerate8KTextAsync(cancellationToken: Ct))
            {
                filings.Add((text.Ticker, text.AccessionNumber));

                if (filings.Count == 2)
                {
                    break;
                }
            }
        }

        Assert.Equal([("AAPL", "0001140361-26-042798"), ("AAPL", "0000320193-26-000024")], filings);
        Assert.Single(handler.Requests);
    }
}
