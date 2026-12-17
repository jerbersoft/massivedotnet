using System.Text.Json;
using MassiveDotNet.Http;
using MassiveDotNet.Rest.Models;
using NodaTime;
using Xunit;

namespace MassiveDotNet.Rest.Tests;

/// <summary>
/// The first mapped operation with nested objects: a required <c>publisher</c>, an optional array
/// of <c>insights</c>, arrays of strings, and an RFC 3339 timestamp, end to end through the stub.
/// </summary>
public sealed class ReferenceNewsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>An article carrying only the schema-required scalars: no publisher at all.</summary>
    private const string ArticleWithoutPublisher = """
        {
          "results": [
            {
              "id": "1",
              "title": "Title",
              "author": "Author",
              "article_url": "https://example.com/a",
              "published_utc": "2024-06-24T18:33:53Z",
              "tickers": ["UBS"]
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>An article with its required publisher and nothing optional.</summary>
    private const string ArticleWithoutInsights = """
        {
          "results": [
            {
              "id": "1",
              "title": "Title",
              "author": "Author",
              "article_url": "https://example.com/a",
              "published_utc": "2024-06-24T18:33:53Z",
              "tickers": ["UBS"],
              "publisher": { "name": "Example", "homepage_url": "https://example.com/", "logo_url": "https://example.com/l.png" }
            }
          ],
          "status": "OK"
        }
        """;

    private static (MassiveRestClient Client, MassiveHttpTransport Transport) Create(HttpMessageHandler handler)
    {
        HttpClient httpClient = new(handler) { BaseAddress = MassiveEndpoints.Production };
        MassiveHttpTransport transport = new(httpClient);
        return (new MassiveRestClient(transport), transport);
    }

    [Fact]
    public async Task BuildsTheDocumentedRequestPathWithNoFilters()
    {
        StubHandler handler = new(Fixtures.ReferenceNews);
        (MassiveRestClient client, MassiveHttpTransport transport) = Create(handler);

        using (client)
        using (transport)
        {
            await client.Reference.ListNewsAsync(cancellationToken: Ct);
        }

        Assert.Equal("https://api.massive.com/v2/reference/news", handler.LastRequestUri?.ToString());
    }

    [Fact]
    public async Task RendersATickerAndADateWindowInDeclarationOrder()
    {
        StubHandler handler = new(Fixtures.ReferenceNews);
        (MassiveRestClient client, MassiveHttpTransport transport) = Create(handler);

        using (client)
        using (transport)
        {
            await client.Reference.ListNewsAsync(
                ticker: "AAPL",
                publishedUtc: RangeFilter.Between(new LocalDate(2024, 6, 1), new LocalDate(2024, 6, 30)),
                order: SortOrder.Descending,
                limit: 10,
                cancellationToken: Ct);
        }

        Assert.Equal(
            "https://api.massive.com/v2/reference/news"
                + "?ticker=AAPL"
                + "&published_utc.gte=2024-06-01&published_utc.lte=2024-06-30"
                + "&order=desc"
                + "&limit=10",
            handler.LastRequestUri?.ToString());
    }

    [Fact]
    public async Task DeserializesTheLiveCapture()
    {
        StubHandler handler = new(Fixtures.ReferenceNews);
        (MassiveRestClient client, MassiveHttpTransport transport) = Create(handler);

        MassivePage<NewsArticle> page;

        using (client)
        using (transport)
        {
            page = await client.Reference.ListNewsAsync(ticker: "UBS", cancellationToken: Ct);
        }

        NewsArticle article = Assert.Single(page.Results);

        Assert.Equal("e8ac4f9709317d939cb15fa358a1d8434819f0ea0f892b8a5adfcb39610a4dac", article.Id);
        Assert.Equal("Why Helmerich & Payne Plunged Today", article.Title);
        Assert.Equal("Billy Duberstein", article.Author);
        Assert.Equal("https://www.fool.com/investing/2026/12/11/why-helmerich-and-payne-plunged-today/?source=iedfolrf0000001", article.ArticleUrl);
        Assert.Null(article.AmpUrl);
        Assert.Equal(
            "https://g.foolcdn.com/image/?url=https%3A%2F%2Fcdn.content.foolcdn.com%2Fimages%2F1umn9qeh%2Fproduction%2Fa08dda2ef1db0b1a4b2a06b95162563f921c9d87-2121x1414.jpg&w=1200&op=resize",
            article.ImageUrl);
        Assert.StartsWith("Helmerich & Payne (HP) fell about 9%", article.Description, StringComparison.Ordinal);
        Assert.Equal(Instant.FromUtc(2026, 12, 11, 20, 57, 7), article.PublishedUtc);
        Assert.Equal(["HP", "UBS"], article.Tickers);
        Assert.Equal(
            ["Helmerich & Payne", "oil prices", "Iran", "drilling equipment", "price target cut", "UBS", "Saudi Arabia", "Houthis", "War Powers resolution", "energy stocks"],
            article.Keywords!);

        Assert.Equal("The Motley Fool", article.Publisher.Name);
        Assert.Equal("https://www.fool.com/", article.Publisher.HomepageUrl);
        Assert.Equal("https://s3.massive.com/public/assets/news/logos/themotleyfool.svg", article.Publisher.LogoUrl);
        Assert.Equal("https://s3.massive.com/public/assets/news/favicons/themotleyfool.ico", article.Publisher.FaviconUrl);

        Assert.Collection(
            article.Insights!,
            insight =>
            {
                Assert.Equal("HP", insight.Ticker);
                Assert.Equal("negative", insight.Sentiment);
                Assert.StartsWith("Shares fell about 9% as oil prices dropped", insight.SentimentReasoning, StringComparison.Ordinal);
            },
            insight =>
            {
                Assert.Equal("UBS", insight.Ticker);
                Assert.Equal("negative", insight.Sentiment);
                Assert.StartsWith("UBS lowered its HP price target from $50 to $47", insight.SentimentReasoning, StringComparison.Ordinal);
            });

        Assert.True(page.HasMore);
        Assert.Equal("fixture-capture", page.RequestId);
    }

    [Fact]
    public async Task AnArticleWithoutAPublisherIsRejected()
    {
        // publisher is required by the schema, so NewsArticle.Publisher carries the required
        // modifier (D-F10 through D-N2). Its absence is a JsonException wrapped in a
        // MassiveApiException, not a null reference discovered later by the caller.
        StubHandler handler = new(ArticleWithoutPublisher);
        (MassiveRestClient client, MassiveHttpTransport transport) = Create(handler);

        using (client)
        using (transport)
        {
            MassiveApiException exception = await Assert.ThrowsAsync<MassiveApiException>(
                () => client.Reference.ListNewsAsync(cancellationToken: Ct));

            Assert.IsType<JsonException>(exception.InnerException);
        }
    }

    [Fact]
    public async Task OptionalNestedMembersAreNullWhenAbsent()
    {
        StubHandler handler = new(ArticleWithoutInsights);
        (MassiveRestClient client, MassiveHttpTransport transport) = Create(handler);

        MassivePage<NewsArticle> page;

        using (client)
        using (transport)
        {
            page = await client.Reference.ListNewsAsync(cancellationToken: Ct);
        }

        NewsArticle article = Assert.Single(page.Results);
        Assert.Null(article.Insights);
        Assert.Null(article.Keywords);
        Assert.Null(article.Publisher.FaviconUrl);
        Assert.Equal("Example", article.Publisher.Name);
    }

    [Fact]
    public async Task RejectsAMalformedTimestampInjectedIntoTheLiveCapture()
    {
        const string MalformedTimestamp = "2026-12-11 20:57:07";
        string body = Fixtures.ReferenceNews.Replace("2026-12-11T20:57:07Z", MalformedTimestamp, StringComparison.Ordinal);
        Assert.NotEqual(Fixtures.ReferenceNews, body);

        StubHandler handler = new(body);
        (MassiveRestClient client, MassiveHttpTransport transport) = Create(handler);

        using (client)
        using (transport)
        {
            MassiveApiException exception = await Assert.ThrowsAsync<MassiveApiException>(
                () => client.Reference.ListNewsAsync(cancellationToken: Ct));

            JsonException jsonException = Assert.IsType<JsonException>(exception.InnerException);
            Assert.Contains($"found '{MalformedTimestamp}'", jsonException.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EnumerateFollowsTheLiveCaptureCursorVerbatim(bool includeDefaultPort)
    {
        using JsonDocument firstPage = JsonDocument.Parse(Fixtures.ReferenceNews);
        string capturedCursor = firstPage.RootElement.GetProperty("next_url").GetString()!;
        Uri nextUrl = new(capturedCursor);
        string body = Fixtures.ReferenceNews;

        if (includeDefaultPort)
        {
            // D14 treats an explicitly written HTTPS default port as the same origin.
            string cursorWithPort = $"{nextUrl.Scheme}://{nextUrl.Host}:443{nextUrl.PathAndQuery}";
            body = body.Replace(capturedCursor, cursorWithPort, StringComparison.Ordinal);
            Assert.NotEqual(Fixtures.ReferenceNews, body);
        }

        PagingStubHandler handler = new(body, Fixtures.ReferenceNewsLastPage);
        (MassiveRestClient client, MassiveHttpTransport transport) = Create(handler);

        List<string> ids = [];

        using (client)
        using (transport)
        {
            await foreach (NewsArticle article in client.Reference.EnumerateNewsAsync(ticker: "UBS", cancellationToken: Ct))
            {
                ids.Add(article.Id);
            }
        }

        Assert.Equal(["e8ac4f9709317d939cb15fa358a1d8434819f0ea0f892b8a5adfcb39610a4dac", "second"], ids);
        Assert.Equal(2, handler.Requests.Count);

        // Comparing the normalized URI includes the full path and query (D14).
        Assert.Equal(nextUrl.AbsoluteUri, handler.Requests[1].AbsoluteUri);
    }
}
