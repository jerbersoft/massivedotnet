namespace MassiveDotNet.Rest.Tests;

/// <summary>
/// Response bodies taken verbatim from the Massive endpoint catalog's published samples, so
/// deserialization is exercised against the shape the service actually documents.
/// </summary>
internal static class Fixtures
{
    /// <summary>The documented sample for GET /v2/aggs/ticker/{stocksTicker}/range/...</summary>
    public const string StocksAggregates = """
        {
          "adjusted": true,
          "next_url": "https://api.massive.com/v2/aggs/ticker/AAPL/range/1/day/1578114000000/2020-01-10?cursor=bGltaXQ9MiZzb3J0PWFzYw",
          "queryCount": 2,
          "request_id": "6a7e466379af0a71039d60cc78e72282",
          "results": [
            {
              "c": 75.0875,
              "h": 75.15,
              "l": 73.7975,
              "n": 1,
              "o": 74.06,
              "t": 1577941200000,
              "v": 135647456,
              "vw": 74.6099
            },
            {
              "c": 74.3575,
              "h": 75.145,
              "l": 74.125,
              "n": 1,
              "o": 74.2875,
              "t": 1578027600000,
              "v": 146535512,
              "vw": 74.7026
            }
          ],
          "resultsCount": 2,
          "status": "OK",
          "ticker": "AAPL"
        }
        """;

    /// <summary>
    /// The documented sample for GET /stocks/v1/dividends, with one departure from the published
    /// text: the sample shows <c>"request_id": 1</c>, a number, while the envelope schema declares
    /// a string and every other endpoint returns one. The fixture uses the string so it matches the
    /// schema the SDK is generated from; a numeric id would fail deserialization, which is the
    /// sample's error rather than the service's.
    /// </summary>
    public const string StocksDividends = """
        {
          "request_id": "1",
          "results": [
            {
              "cash_amount": 0.26,
              "currency": "USD",
              "declaration_date": "2025-07-31",
              "distribution_type": "recurring",
              "ex_dividend_date": "2025-08-11",
              "frequency": 4,
              "historical_adjustment_factor": 0.997899,
              "id": "Ed2c9da60abda1e3f0e99a43f6465863c137b671e1f5cd3f833d1fcb4f4eb27fe",
              "pay_date": "2025-08-14",
              "record_date": "2025-08-11",
              "split_adjusted_cash_amount": 0.26,
              "ticker": "AAPL"
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>
    /// Live capture from 2026-12-17 for GET /v2/reference/news. It replaces the published sample
    /// because the service omits <c>amp_url</c>.
    /// </summary>
    public const string ReferenceNews = """
        {
          "count": 1,
          "next_url": "https://api.massive.com/?cursor=fixture-capture",
          "request_id": "fixture-capture",
          "results": [
            {
              "article_url": "https://www.fool.com/investing/2026/12/11/why-helmerich-and-payne-plunged-today/?source=iedfolrf0000001",
              "author": "Billy Duberstein",
              "description": "Helmerich \u0026 Payne (HP) fell about 9% on December 11, 2026, tracking a roughly 6% drop in oil prices. Hopes for de-escalation of the Iran conflict, including Israel\u0027s new prime minister signaling reluctance to strike Iran again and a U.S. House War Powers resolution, pushed oil lower. UBS also cut its HP price target from $50 to $47, citing limited oil price upside in 2027. The company\u0027s Saudi Arabia operations, disrupted by the Saudi-Houthi conflict in Yemen, add lingering war-related exposure, though a possible resumption of drilling there could partly offset weaker oil prices.",
              "id": "e8ac4f9709317d939cb15fa358a1d8434819f0ea0f892b8a5adfcb39610a4dac",
              "image_url": "https://g.foolcdn.com/image/?url=https%3A%2F%2Fcdn.content.foolcdn.com%2Fimages%2F1umn9qeh%2Fproduction%2Fa08dda2ef1db0b1a4b2a06b95162563f921c9d87-2121x1414.jpg\u0026w=1200\u0026op=resize",
              "insights": [
                {
                  "sentiment": "negative",
                  "sentiment_reasoning": "Shares fell about 9% as oil prices dropped and UBS lowered its price target. The company is expected to trade in line with oil, and its Saudi Arabia operations remain disrupted by regional conflict, though a possible resumption of activity there could partly offset weaker oil prices.",
                  "ticker": "HP"
                },
                {
                  "sentiment": "negative",
                  "sentiment_reasoning": "UBS lowered its HP price target from $50 to $47, noting that oil prices likely have limited upside in 2027, which could weigh on equipment suppliers\u0027 earnings next year.",
                  "ticker": "UBS"
                }
              ],
              "keywords": [
                "Helmerich \u0026 Payne",
                "oil prices",
                "Iran",
                "drilling equipment",
                "price target cut",
                "UBS",
                "Saudi Arabia",
                "Houthis",
                "War Powers resolution",
                "energy stocks"
              ],
              "published_utc": "2026-12-11T20:57:07Z",
              "publisher": {
                "favicon_url": "https://s3.massive.com/public/assets/news/favicons/themotleyfool.ico",
                "homepage_url": "https://www.fool.com/",
                "logo_url": "https://s3.massive.com/public/assets/news/logos/themotleyfool.svg",
                "name": "The Motley Fool"
              },
              "tickers": [
                "HP",
                "UBS"
              ],
              "title": "Why Helmerich \u0026 Payne Plunged Today"
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>
    /// A hand-written final page in the news envelope's shape, with no <c>next_url</c>, so a
    /// traversal that starts from <see cref="ReferenceNews"/> ends after two requests. The service
    /// cannot be asked for "the page after the published sample", which is why this is written
    /// rather than captured.
    /// </summary>
    public const string ReferenceNewsLastPage = """
        {
          "count": 1,
          "request_id": "0d5b6f1e9f3c4a7b8e2d1c0f9a8b7c6d",
          "results": [
            {
              "article_url": "https://example.com/second",
              "author": "Second Author",
              "id": "second",
              "published_utc": "2024-06-25T09:00:00Z",
              "publisher": {
                "homepage_url": "https://example.com/",
                "logo_url": "https://example.com/logo.png",
                "name": "Example News"
              },
              "tickers": ["UBS"],
              "title": "Second article"
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>
    /// The documented sample for GET /v1/indicators/sma/{stockTicker}, verbatim. One value, and
    /// two underlying aggregates as <c>expand_underlying</c> returns them.
    /// </summary>
    public const string StocksSma = """
        {
          "next_url": "https://api.massive.com/v1/indicators/sma/AAPL?cursor=YWN0aXZlPXRydWUmZGF0ZT0yMDIxLTA0LTI1JmxpbWl0PTEmb3JkZXI9YXNjJnBhZ2VfbWFya2VyPUElN0M5YWRjMjY0ZTgyM2E1ZjBiOGUyNDc5YmZiOGE1YmYwNDVkYzU0YjgwMDcyMWE2YmI1ZjBjMjQwMjU4MjFmNGZiJnNvcnQ9dGlja2Vy",
          "request_id": "a47d1beb8c11b6ae897ab76cdbbf35a3",
          "results": {
            "underlying": {
              "aggregates": [
                {
                  "c": 75.0875,
                  "h": 75.15,
                  "l": 73.7975,
                  "n": 1,
                  "o": 74.06,
                  "t": 1577941200000,
                  "v": 135647456,
                  "vw": 74.6099
                },
                {
                  "c": 74.3575,
                  "h": 75.145,
                  "l": 74.125,
                  "n": 1,
                  "o": 74.2875,
                  "t": 1578027600000,
                  "v": 146535512,
                  "vw": 74.7026
                }
              ],
              "url": "https://api.massive.com/v2/aggs/ticker/AAPL/range/1/day/2003-01-01/2022-07-25"
            },
            "values": [
              {
                "timestamp": 1517562000016,
                "value": 140.139
              }
            ]
          },
          "status": "OK"
        }
        """;

    /// <summary>
    /// A hand-written final page in the SMA envelope's shape, with no <c>next_url</c> and only the
    /// underlying's URL, so a traversal that starts from <see cref="StocksSma"/> ends after two
    /// requests. The service cannot be asked for "the page after the published sample".
    /// </summary>
    public const string StocksSmaLastPage = """
        {
          "request_id": "0d5b6f1e9f3c4a7b8e2d1c0f9a8b7c6d",
          "results": {
            "underlying": {
              "url": "https://api.massive.com/v2/aggs/ticker/AAPL/range/1/day/2003-01-01/2022-07-24"
            },
            "values": [
              {
                "timestamp": 1517475600016,
                "value": 139.871
              }
            ]
          },
          "status": "OK"
        }
        """;

    /// <summary>The documented sample for GET /v2/last/trade/{stocksTicker}, verbatim.</summary>
    public const string StocksLastTrade = """
        {
          "request_id": "f05562305bd26ced64b98ed68b3c5d96",
          "results": {
            "T": "AAPL",
            "c": [
              37
            ],
            "ds": "25.0",
            "f": 1617901342969796400,
            "i": "118749",
            "p": 129.8473,
            "q": 3135876,
            "r": 202,
            "s": 25,
            "t": 1617901342969834000,
            "x": 4,
            "y": 1617901342968000000,
            "z": 3
          },
          "status": "OK"
        }
        """;

    /// <summary>
    /// The documented sample for GET /v1/open-close/{stocksTicker}/{date}, verbatim. The body is
    /// the payload: there is no <c>results</c> wrapper, and <c>status</c> sits beside the prices.
    /// </summary>
    public const string StocksOpenClose = """
        {
          "afterHours": 322.1,
          "close": 325.12,
          "from": "2023-01-09",
          "high": 326.2,
          "low": 322.3,
          "open": 324.66,
          "preMarket": 324.5,
          "status": "OK",
          "symbol": "AAPL",
          "volume": 26122646
        }
        """;

    /// <summary>
    /// The documented sample for GET /v1/marketstatus/upcoming, verbatim. The body is a bare array
    /// with no envelope at all; the early-close entries carry timestamps with a fraction.
    /// </summary>
    public const string MarketHolidays = """
        [
          {
            "date": "2020-11-26",
            "exchange": "NYSE",
            "name": "Thanksgiving",
            "status": "closed"
          },
          {
            "date": "2020-11-26",
            "exchange": "NASDAQ",
            "name": "Thanksgiving",
            "status": "closed"
          },
          {
            "date": "2020-11-26",
            "exchange": "OTC",
            "name": "Thanksgiving",
            "status": "closed"
          },
          {
            "close": "2020-11-27T18:00:00.000Z",
            "date": "2020-11-27",
            "exchange": "NASDAQ",
            "name": "Thanksgiving",
            "open": "2020-11-27T14:30:00.000Z",
            "status": "early-close"
          },
          {
            "close": "2020-11-27T18:00:00.000Z",
            "date": "2020-11-27",
            "exchange": "NYSE",
            "name": "Thanksgiving",
            "open": "2020-11-27T14:30:00.000Z",
            "status": "early-close"
          }
        ]
        """;

    /// <summary>
    /// The documented sample for GET /v2/aggs/grouped/locale/us/market/stocks/{date}, with one
    /// departure from the published text: the sample's <c>request_id</c> is a schema fragment (an
    /// object carrying a <c>description</c> and a <c>type</c>) pasted where a value belongs, while
    /// the envelope schema declares a string and every other endpoint returns one. The fixture
    /// uses a string; the object would fail deserialization, which is the sample's error rather
    /// than the service's.
    /// </summary>
    public const string StocksGroupedDaily = """
        {
          "adjusted": true,
          "queryCount": 3,
          "request_id": "6a7e466379af0a71039d60cc78e72282",
          "results": [
            {
              "T": "KIMpL",
              "c": 25.9102,
              "h": 26.25,
              "l": 25.91,
              "n": 74,
              "o": 26.07,
              "t": 1602705600000,
              "v": 4369,
              "vw": 26.0407
            },
            {
              "T": "TANH",
              "c": 23.4,
              "h": 24.763,
              "l": 22.65,
              "n": 1096,
              "o": 24.5,
              "t": 1602705600000,
              "v": 25933.6,
              "vw": 23.493
            },
            {
              "T": "VSAT",
              "c": 34.24,
              "h": 35.47,
              "l": 34.21,
              "n": 4966,
              "o": 34.9,
              "t": 1602705600000,
              "v": 312583,
              "vw": 34.4736
            }
          ],
          "resultsCount": 3,
          "status": "OK"
        }
        """;

    /// <summary>
    /// The documented sample for GET /v2/aggs/ticker/{stocksTicker}/prev, verbatim. The result
    /// carries a <c>T</c> the schema does not declare; the model follows the schema, so the field
    /// is ignored on the way in.
    /// </summary>
    public const string StocksPreviousClose = """
        {
          "adjusted": true,
          "queryCount": 1,
          "request_id": "6a7e466379af0a71039d60cc78e72282",
          "results": [
            {
              "T": "AAPL",
              "c": 115.97,
              "h": 117.59,
              "l": 114.13,
              "o": 115.55,
              "t": 1605042000000,
              "v": 131704427,
              "vw": 116.3058
            }
          ],
          "resultsCount": 1,
          "status": "OK",
          "ticker": "AAPL"
        }
        """;

    /// <summary>The documented sample for GET /v2/last/nbbo/{stocksTicker}, verbatim.</summary>
    public const string StocksLastQuote = """
        {
          "request_id": "b84e24636301f19f88e0dfbf9a45ed5c",
          "results": {
            "P": 127.98,
            "S": 7,
            "T": "AAPL",
            "X": 19,
            "p": 127.96,
            "q": 83480742,
            "s": 1,
            "t": 1617827221349730300,
            "x": 11,
            "y": 1617827221349366000,
            "z": 3
          },
          "status": "OK"
        }
        """;

    /// <summary>The documented sample for GET /v3/trades/{stockTicker}, verbatim.</summary>
    public const string StocksTrades = """
        {
          "next_url": "https://api.massive.com/v3/trades/AAPL?cursor=YWN0aXZlPXRydWUmZGF0ZT0yMDIxLTA0LTI1JmxpbWl0PTEmb3JkZXI9YXNjJnBhZ2VfbWFya2VyPUElN0M5YWRjMjY0ZTgyM2E1ZjBiOGUyNDc5YmZiOGE1YmYwNDVkYzU0YjgwMDcyMWE2YmI1ZjBjMjQwMjU4MjFmNGZiJnNvcnQ9dGlja2Vy",
          "request_id": "a47d1beb8c11b6ae897ab76cdbbf35a3",
          "results": [
            {
              "conditions": [
                12,
                41
              ],
              "decimal_size": "100.0",
              "exchange": 11,
              "id": "1",
              "participant_timestamp": 1517562000015577000,
              "price": 171.55,
              "sequence_number": 1063,
              "sip_timestamp": 1517562000016036600,
              "size": 100,
              "tape": 3
            },
            {
              "conditions": [
                12,
                41
              ],
              "decimal_size": "100.0",
              "exchange": 11,
              "id": "2",
              "participant_timestamp": 1517562000015577600,
              "price": 171.55,
              "sequence_number": 1064,
              "sip_timestamp": 1517562000016038100,
              "size": 100,
              "tape": 3
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>
    /// A hand-written final page in the trades envelope's shape, with no <c>next_url</c> and one
    /// trade later than the sample's, so a traversal that starts from <see cref="StocksTrades"/>
    /// ends after two requests. The service cannot be asked for "the page after the published
    /// sample".
    /// </summary>
    public const string StocksTradesLastPage = """
        {
          "request_id": "0d5b6f1e9f3c4a7b8e2d1c0f9a8b7c6d",
          "results": [
            {
              "conditions": [
                12
              ],
              "decimal_size": "50.0",
              "exchange": 11,
              "id": "3",
              "participant_timestamp": 1517562000015580000,
              "price": 171.56,
              "sequence_number": 1065,
              "sip_timestamp": 1517562000016040000,
              "size": 50,
              "tape": 3
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>The documented sample for GET /v3/quotes/{stockTicker}, verbatim.</summary>
    public const string StocksQuotes = """
        {
          "next_url": "https://api.massive.com/v3/quotes/AAPL?cursor=YWN0aXZlPXRydWUmZGF0ZT0yMDIxLTA0LTI1JmxpbWl0PTEmb3JkZXI9YXNjJnBhZ2VfbWFya2VyPUElN0M5YWRjMjY0ZTgyM2E1ZjBiOGUyNDc5YmZiOGE1YmYwNDVkYzU0YjgwMDcyMWE2YmI1ZjBjMjQwMjU4MjFmNGZiJnNvcnQ9dGlja2Vy",
          "request_id": "a47d1beb8c11b6ae897ab76cdbbf35a3",
          "results": [
            {
              "ask_exchange": 0,
              "ask_price": 0,
              "ask_size": 0,
              "bid_exchange": 11,
              "bid_price": 102.7,
              "bid_size": 60,
              "conditions": [
                1
              ],
              "participant_timestamp": 1517562000065321200,
              "sequence_number": 2060,
              "sip_timestamp": 1517562000065700400,
              "tape": 3
            },
            {
              "ask_exchange": 0,
              "ask_price": 0,
              "ask_size": 0,
              "bid_exchange": 11,
              "bid_price": 170,
              "bid_size": 2,
              "conditions": [
                1
              ],
              "participant_timestamp": 1517562000065408300,
              "sequence_number": 2061,
              "sip_timestamp": 1517562000065791500,
              "tape": 3
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>
    /// A hand-written final page in the quotes envelope's shape, with no <c>next_url</c> and one
    /// quote later than the sample's, so a traversal that starts from <see cref="StocksQuotes"/>
    /// ends after two requests. The service cannot be asked for "the page after the published
    /// sample", since its own last page depends on the day's data.
    /// </summary>
    public const string StocksQuotesLastPage = """
        {
          "request_id": "0d5b6f1e9f3c4a7b8e2d1c0f9a8b7c6d",
          "results": [
            {
              "ask_exchange": 0,
              "ask_price": 0,
              "ask_size": 0,
              "bid_exchange": 11,
              "bid_price": 170.1,
              "bid_size": 3,
              "conditions": [
                1
              ],
              "participant_timestamp": 1517562000065500000,
              "sequence_number": 2062,
              "sip_timestamp": 1517562000065900000,
              "tape": 3
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>The documented sample for GET /v2/snapshot/locale/us/markets/stocks/tickers/{stocksTicker}, verbatim.</summary>
    public const string StocksSnapshot = """
        {
          "request_id": "657e430f1ae768891f018e08e03598d8",
          "status": "OK",
          "ticker": {
            "day": {
              "c": 120.4229,
              "dv": "28727868.0",
              "h": 120.53,
              "l": 118.81,
              "o": 119.62,
              "v": 28727868,
              "vw": 119.725
            },
            "lastQuote": {
              "P": 120.47,
              "S": 4,
              "p": 120.46,
              "s": 8,
              "t": 1605195918507251700
            },
            "lastTrade": {
              "c": [
                14,
                41
              ],
              "ds": "236.0",
              "i": "4046",
              "p": 120.47,
              "s": 236,
              "t": 1605195918306274000,
              "x": 10
            },
            "min": {
              "av": 28724441,
              "c": 120.4201,
              "dav": "28724441.0",
              "dv": "270796.0",
              "h": 120.468,
              "l": 120.37,
              "n": 762,
              "o": 120.435,
              "t": 1684428720000,
              "v": 270796,
              "vw": 120.4129
            },
            "prevDay": {
              "c": 119.49,
              "h": 119.63,
              "l": 116.44,
              "o": 117.19,
              "v": 110597265,
              "vw": 118.4998
            },
            "ticker": "AAPL",
            "todaysChange": 0.98,
            "todaysChangePerc": 0.82,
            "updated": 1605195918306274000
          }
        }
        """;

    /// <summary>
    /// The response to GET /v2/snapshot/locale/us/markets/stocks/tickers/AAPL,
    /// captured live on 2026-12-16 with a Business-plan key.
    /// Reviewed before committing. The response contains no account identifier or URL.
    /// </summary>
    public const string StocksSnapshotLive = """
        {
          "ticker": {
            "ticker": "AAPL",
            "todaysChangePerc": -0.35400390625000766,
            "todaysChange": -1.160000000000025,
            "updated": 1797462720000000000,
            "day": {
              "dv": "37048353.841976",
              "o": 326.58,
              "h": 329.585,
              "l": 323.324,
              "c": 326.57,
              "v": 3.7048353e+07,
              "vw": 325.97853
            },
            "lastQuote": {
              "P": 343.1,
              "S": 40,
              "p": 310.12,
              "s": 40,
              "t": 1797454800015210849
            },
            "lastTrade": {
              "i": "32846",
              "p": 326.52,
              "s": 120,
              "t": 1797454799998378128,
              "x": 15,
              "ds": "120.0"
            },
            "fmv": 327.285,
            "min": {
              "dv": "240.584054",
              "dav": "37048353.841976",
              "av": 37048353,
              "t": 1797462660000,
              "n": 27,
              "o": 327.349,
              "h": 327.353,
              "l": 327.285,
              "c": 327.285,
              "v": 240,
              "vw": 327.29022
            },
            "prevDay": {
              "o": 332.21,
              "h": 333.38,
              "l": 327.63,
              "c": 327.68,
              "v": 3.999063185419e+07,
              "vw": 329.2492
            }
          },
          "status": "OK",
          "request_id": "34344d72d0330831821b401cd46fcc2e"
        }
        """;

    /// <summary>
    /// The documented sample for GET /v2/snapshot/locale/us/markets/stocks/tickers, verbatim. The
    /// envelope carries a <c>count</c> and no <c>request_id</c>.
    /// </summary>
    public const string StocksSnapshots = """
        {
          "count": 1,
          "status": "OK",
          "tickers": [
            {
              "day": {
                "c": 20.506,
                "dv": "37216.0",
                "h": 20.64,
                "l": 20.506,
                "o": 20.64,
                "v": 37216,
                "vw": 20.616
              },
              "lastQuote": {
                "P": 20.6,
                "S": 22,
                "p": 20.5,
                "s": 13,
                "t": 1605192959994246100
              },
              "lastTrade": {
                "c": [
                  14,
                  41
                ],
                "ds": "2416.0",
                "i": "71675577320245",
                "p": 20.506,
                "s": 2416,
                "t": 1605192894630916600,
                "x": 4
              },
              "min": {
                "av": 37216,
                "c": 20.506,
                "dav": "37216.0",
                "dv": "5000.0",
                "h": 20.506,
                "l": 20.506,
                "n": 1,
                "o": 20.506,
                "t": 1684428600000,
                "v": 5000,
                "vw": 20.5105
              },
              "prevDay": {
                "c": 20.63,
                "h": 21,
                "l": 20.5,
                "o": 20.79,
                "v": 292738,
                "vw": 20.6939
              },
              "ticker": "BCAT",
              "todaysChange": -0.124,
              "todaysChangePerc": -0.601,
              "updated": 1605192894630916600
            }
          ]
        }
        """;

    /// <summary>
    /// The response to GET /v2/snapshot/locale/us/markets/stocks/tickers?tickers=AAPL,MSFT,
    /// captured live on 2026-12-16 with a Business-plan key.
    /// Reviewed before committing. The response contains no account identifier or URL.
    /// </summary>
    public const string StocksSnapshotsLive = """
        {
          "tickers": [
            {
              "ticker": "AAPL",
              "todaysChangePerc": -0.35400390625000766,
              "todaysChange": -1.160000000000025,
              "updated": 1797462720000000000,
              "day": {
                "dv": "37048353.841976",
                "o": 326.58,
                "h": 329.585,
                "l": 323.324,
                "c": 326.57,
                "v": 3.7048353e+07,
                "vw": 325.97853
              },
              "lastQuote": {
                "P": 343.1,
                "S": 40,
                "p": 310.12,
                "s": 40,
                "t": 1797454800015210849
              },
              "lastTrade": {
                "i": "32846",
                "p": 326.52,
                "s": 120,
                "t": 1797454799998378128,
                "x": 15,
                "ds": "120.0"
              },
              "fmv": 327.285,
              "min": {
                "dv": "240.584054",
                "dav": "37048353.841976",
                "av": 37048353,
                "t": 1797462660000,
                "n": 27,
                "o": 327.349,
                "h": 327.353,
                "l": 327.285,
                "c": 327.285,
                "v": 240,
                "vw": 327.29022
              },
              "prevDay": {
                "o": 332.21,
                "h": 333.38,
                "l": 327.63,
                "c": 327.68,
                "v": 3.999063185419e+07,
                "vw": 329.2492
              }
            },
            {
              "ticker": "MSFT",
              "todaysChangePerc": -0.15155820782418924,
              "todaysChange": -0.6399999999999864,
              "updated": 1797462720000000000,
              "day": {
                "dv": "20322968.579069",
                "o": 423.395,
                "h": 426.204,
                "l": 418.732,
                "c": 421.853,
                "v": 2.0322968e+07,
                "vw": 423.00624
              },
              "lastQuote": {
                "P": 444.75,
                "S": 40,
                "p": 402.05,
                "s": 40,
                "t": 1797454800014581585
              },
              "lastTrade": {
                "i": "24298",
                "p": 421.64,
                "s": 100,
                "t": 1797454798569096652,
                "x": 15,
                "ds": "100.0"
              },
              "fmv": 423.875,
              "min": {
                "dv": "183.0",
                "dav": "20322968.579069",
                "av": 20322968,
                "t": 1797462660000,
                "n": 43,
                "o": 423.996,
                "h": 424,
                "l": 423.777,
                "c": 423.867,
                "v": 183,
                "vw": 423.8429
              },
              "prevDay": {
                "o": 434.045,
                "h": 436.3,
                "l": 421.42,
                "c": 422.28,
                "v": 3.1120702283224e+07,
                "vw": 425.6837
              }
            }
          ],
          "status": "OK",
          "request_id": "504ac82d4b3eed56ee4758a1d39a4d53",
          "count": 2
        }
        """;

    /// <summary>The documented sample for GET /v2/snapshot/locale/us/markets/stocks/{direction}, verbatim.</summary>
    public const string StocksMovers = """
        {
          "status": "OK",
          "tickers": [
            {
              "day": {
                "c": 14.2284,
                "dv": "133963.0",
                "h": 15.09,
                "l": 14.2,
                "o": 14.33,
                "v": 133963,
                "vw": 14.5311
              },
              "lastQuote": {
                "P": 14.44,
                "S": 11,
                "p": 14.2,
                "s": 25,
                "t": 1605195929997325600
              },
              "lastTrade": {
                "c": [
                  63
                ],
                "ds": "536.0",
                "i": "79372124707124",
                "p": 14.2284,
                "s": 536,
                "t": 1605195848258266000,
                "x": 4
              },
              "min": {
                "av": 133963,
                "c": 14.2284,
                "dav": "133963.0",
                "dv": "6108.0",
                "h": 14.325,
                "l": 14.2,
                "n": 5,
                "o": 14.28,
                "t": 1684428600000,
                "v": 6108,
                "vw": 14.2426
              },
              "prevDay": {
                "c": 0.73,
                "h": 0.799,
                "l": 0.73,
                "o": 0.75,
                "v": 1568097,
                "vw": 0.7721
              },
              "ticker": "PDS",
              "todaysChange": 13.498,
              "todaysChangePerc": 1849.096,
              "updated": 1605195848258266000
            }
          ]
        }
        """;

    /// <summary>
    /// The response to GET /v2/snapshot/locale/us/markets/stocks/gainers,
    /// captured live on 2026-12-16 with a Business-plan key.
    /// Trimmed to the first two tickers.
    /// Reviewed before committing. The response contains no account identifier or URL.
    /// </summary>
    public const string StocksMoversLive = """
        {
          "tickers": [
            {
              "ticker": "AMODW",
              "todaysChangePerc": 355.2083333333334,
              "todaysChange": 0.034100000000000005,
              "updated": 1797459060000000000,
              "day": {
                "dv": "945692.0",
                "o": 0.0081,
                "h": 0.0609,
                "l": 0.0081,
                "c": 0.04,
                "v": 945692,
                "vw": 0.033243
              },
              "lastQuote": {
                "P": 0.0456,
                "S": 100,
                "p": 0.0267,
                "s": 100,
                "t": 1797454722779081463
              },
              "lastTrade": {
                "i": "26",
                "p": 0.0437,
                "s": 100,
                "t": 1797454598399755934,
                "x": 15,
                "ds": "100.0"
              },
              "fmv": 0.0233,
              "min": {
                "dv": "16.0",
                "dav": "945692.0",
                "av": 945692,
                "t": 1797459000000,
                "n": 1,
                "o": 0.0233,
                "h": 0.0233,
                "l": 0.0233,
                "c": 0.0233,
                "v": 16,
                "vw": 0.0233
              },
              "prevDay": {
                "o": 0.0095,
                "h": 0.0097,
                "l": 0.0078,
                "c": 0.0096,
                "v": 122133,
                "vw": 0.009508
              }
            },
            {
              "ticker": "CSAI",
              "todaysChangePerc": 144.2931937172775,
              "todaysChange": 0.5512,
              "updated": 1797462720000000000,
              "day": {
                "dv": "115782801.667548",
                "o": 0.3989,
                "h": 0.931,
                "l": 0.364,
                "c": 0.8245,
                "v": 1.15782801e+08,
                "vw": 0.8091
              },
              "lastQuote": {
                "P": 1.02,
                "S": 100,
                "p": 1.01,
                "s": 100,
                "t": 1797456671747685482
              },
              "lastTrade": {
                "c": [
                  12
                ],
                "i": "953",
                "p": 0.9332,
                "s": 100,
                "t": 1797458236122351711,
                "x": 15,
                "ds": "100.0"
              },
              "fmv": 0.942,
              "min": {
                "dv": "26384.0",
                "dav": "115782801.667548",
                "av": 115782801,
                "t": 1797462660000,
                "n": 25,
                "o": 0.936,
                "h": 0.941,
                "l": 0.935,
                "c": 0.941,
                "v": 26384,
                "vw": 0.93759
              },
              "prevDay": {
                "o": 0.399,
                "h": 0.4239,
                "l": 0.3801,
                "c": 0.382,
                "v": 33348.6301,
                "vw": 0.3938
              }
            }
          ],
          "status": "OK",
          "request_id": "4748d4f876dde88174f6598b7de4c688"
        }
        """;

    /// <summary>
    /// A live movers response captured on 2026-09-02 and trimmed to one ticker, kept because the
    /// description marks <c>lastTrade.c</c> required while the service omits it.
    /// </summary>
    public const string StocksMoversWithoutConditions = """
        {
          "status": "OK",
          "request_id": "9620b682d70299e8f7d2a3983e388728",
          "tickers": [
            {
              "ticker": "KTTAW",
              "todaysChangePerc": 174.07407407407408,
              "todaysChange": 0.0047,
              "updated": 1788364320000000000,
              "day": {
                "dv": "10900.0",
                "o": 0.0035,
                "h": 0.0074,
                "l": 0.0035,
                "c": 0.0074,
                "v": 10900,
                "vw": 0.0037
              },
              "lastQuote": {
                "P": 0.0074,
                "S": 17900,
                "p": 0.0036,
                "s": 10000,
                "t": 1788379210421010190
              },
              "lastTrade": {
                "i": "1",
                "p": 0.0074,
                "s": 200,
                "t": 1788364314024650914,
                "x": 11,
                "ds": "200.0"
              },
              "min": {
                "dv": "200.0",
                "dav": "10900.0",
                "av": 10900,
                "t": 1788364260000,
                "n": 1,
                "o": 0.0074,
                "h": 0.0074,
                "l": 0.0074,
                "c": 0.0074,
                "v": 200,
                "vw": 0.0074
              },
              "prevDay": {
                "o": 0.0049,
                "h": 0.0049,
                "l": 0.0027,
                "c": 0.0027,
                "v": 30000,
                "vw": 0.003096
              }
            }
          ]
        }
        """;

    /// <summary>
    /// A live whole-market snapshot captured on 2026-09-02 and trimmed to one ticker, kept because
    /// the description marks <c>lastTrade.ds</c> and <c>min.dav</c> required while the service
    /// omits them, along with <c>lastTrade.c</c>, on a ticker that has not traded.
    /// </summary>
    public const string StocksSnapshotsMissingDecimals = """
        {
          "status": "OK",
          "request_id": "c9b98c194a3c8563199e44ed6238f13d",
          "count": 1,
          "tickers": [
            {
              "ticker": "AACI",
              "todaysChangePerc": 0,
              "todaysChange": 0,
              "updated": 0,
              "day": {
                "o": 0,
                "h": 0,
                "l": 0,
                "c": 0,
                "v": 0,
                "vw": 0
              },
              "lastQuote": {
                "P": 10.14,
                "S": 100,
                "p": 4.02,
                "s": 200,
                "t": 1788385980252379425
              },
              "lastTrade": {
                "i": "",
                "p": 0,
                "s": 0,
                "t": 0,
                "x": 0
              },
              "min": {
                "av": 0,
                "t": 0,
                "n": 0,
                "o": 0,
                "h": 0,
                "l": 0,
                "c": 0,
                "v": 0,
                "vw": 0
              },
              "prevDay": {
                "o": 10.03,
                "h": 10.05,
                "l": 10.03,
                "c": 10.0499,
                "v": 553,
                "vw": 10.0436
              }
            }
          ]
        }
        """;

    /// <summary>The published sample for GET /v3/snapshot in specs/openapi.json.</summary>
    public const string SnapshotsUniversal = """
        {
          "request_id": "abc123",
          "results": [
            {
              "break_even_price": 171.075,
              "details": {
                "contract_type": "call",
                "exercise_style": "american",
                "expiration_date": "2022-10-14",
                "shares_per_contract": 100,
                "strike_price": 5,
                "underlying_ticker": "NCLH"
              },
              "fmv": 0.05,
              "fmv_last_updated": 1636573458757383400,
              "greeks": {
                "delta": 0.5520187372272933,
                "gamma": 0.00706756515659829,
                "theta": -0.018532772783847958,
                "vega": 0.7274811132998142
              },
              "implied_volatility": 0.3048997097864957,
              "last_quote": {
                "ask": 21.25,
                "ask_exchange": 12,
                "ask_size": 110,
                "bid": 20.9,
                "bid_exchange": 10,
                "bid_size": 172,
                "last_updated": 1636573458756383500,
                "midpoint": 21.075,
                "timeframe": "REAL-TIME"
              },
              "last_trade": {
                "conditions": [
                  209
                ],
                "exchange": 316,
                "price": 0.05,
                "sip_timestamp": 1675280958783136800,
                "size": 2,
                "timeframe": "REAL-TIME"
              },
              "market_status": "closed",
              "name": "NCLH $5 Call",
              "open_interest": 8921,
              "session": {
                "change": -0.06,
                "change_percent": -0.894,
                "close": 6.65,
                "decimal_volume": "67.0",
                "early_trading_change": -0.01,
                "early_trading_change_percent": -0.149,
                "high": 7.01,
                "late_trading_change": 0.05,
                "late_trading_change_percent": 0.752,
                "low": 5.42,
                "open": 6.7,
                "previous_close": 6.71,
                "regular_trading_change": -0.06,
                "regular_trading_change_percent": -0.894,
                "volume": 67
              },
              "ticker": "O:NCLH221014C00005000",
              "type": "options",
              "underlying_asset": {
                "change_to_break_even": 23.123999999999995,
                "last_updated": 1636573459862384600,
                "price": 147.951,
                "ticker": "AAPL",
                "timeframe": "REAL-TIME"
              }
            },
            {
              "fmv": 0.05,
              "fmv_last_updated": 1636573458757383400,
              "last_minute": {
                "close": 412.05,
                "decimal_volume": "610.0",
                "high": 412.1,
                "low": 412.05,
                "open": 412.1,
                "transactions": 26,
                "volume": 610,
                "vwap": 412.0881
              },
              "last_quote": {
                "ask": 21.25,
                "ask_exchange": 300,
                "ask_size": 110,
                "bid": 20.9,
                "bid_exchange": 323,
                "bid_size": 172,
                "last_updated": 1636573458756383500,
                "timeframe": "REAL-TIME"
              },
              "last_trade": {
                "conditions": [
                  209
                ],
                "decimal_size": "2.0",
                "exchange": 316,
                "id": "4064",
                "last_updated": 1675280958783136800,
                "price": 0.05,
                "size": 2,
                "timeframe": "REAL-TIME"
              },
              "market_status": "closed",
              "name": "Apple Inc.",
              "session": {
                "change": -1.05,
                "change_percent": -4.67,
                "close": 21.4,
                "decimal_volume": "37.0",
                "early_trading_change": -0.39,
                "early_trading_change_percent": -0.07,
                "high": 22.49,
                "late_trading_change": 1.2,
                "late_trading_change_percent": 3.92,
                "low": 21.35,
                "open": 22.49,
                "previous_close": 22.45,
                "volume": 37
              },
              "ticker": "AAPL",
              "type": "stocks"
            },
            {
              "error": "NOT_FOUND",
              "message": "Ticker not found.",
              "ticker": "TSLAAPL"
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>GET /v3/snapshot for AAPL and MSFT, captured on a Business plan on 2026-12-17.</summary>
    public const string SnapshotsUniversalLive = """
        {
          "results": [
            {
              "market_status": "overnight_trading",
              "name": "Apple Inc.",
              "ticker": "AAPL",
              "type": "stocks",
              "session": {
                "overnight_trading_change": 1.935,
                "overnight_trading_change_percent": 0.593,
                "close": 328.46,
                "high": 329.125,
                "low": 326.521,
                "open": 326.831,
                "volume": 121648,
                "previous_close": 326.57,
                "last_updated": 1797495541077527740,
                "vwap": 328.13675,
                "decimal_volume": "121648.344139"
              },
              "last_quote": {
                "last_updated": 1797454800015210849,
                "timeframe": "DELAYED",
                "ask": 343.1,
                "ask_size": 40,
                "ask_exchange": 15,
                "bid": 310.12,
                "bid_size": 40,
                "bid_exchange": 15
              },
              "last_trade": {
                "last_updated": 1797454817768064356,
                "timeframe": "DELAYED",
                "id": "32847",
                "price": 325.78,
                "size": 1,
                "exchange": 15,
                "conditions": [
                  12,
                  37
                ],
                "decimal_size": "1.0"
              },
              "last_minute": {
                "close": 328.505,
                "high": 328.505,
                "low": 328.46,
                "transactions": 20,
                "open": 328.46,
                "volume": 220,
                "vwap": 328.50219,
                "last_updated": 1797495601079423465,
                "decimal_volume": "220.500000"
              },
              "fmv": 328.505,
              "fmv_last_updated": 1797495596452398336
            },
            {
              "market_status": "overnight_trading",
              "name": "Microsoft Corp",
              "ticker": "MSFT",
              "type": "stocks",
              "session": {
                "overnight_trading_change": 7.411,
                "overnight_trading_change_percent": 1.755,
                "close": 429.701,
                "high": 429.725,
                "low": 424.541,
                "open": 424.541,
                "volume": 131953,
                "previous_close": 422.29,
                "last_updated": 1797495601074934060,
                "vwap": 427.45238,
                "decimal_volume": "131953.460387"
              },
              "last_quote": {
                "last_updated": 1797454800014581585,
                "timeframe": "DELAYED",
                "ask": 444.75,
                "ask_size": 40,
                "ask_exchange": 15,
                "bid": 402.05,
                "bid_size": 40,
                "bid_exchange": 15
              },
              "last_trade": {
                "last_updated": 1797454798569096652,
                "timeframe": "DELAYED",
                "id": "24298",
                "price": 421.64,
                "size": 100,
                "exchange": 15,
                "decimal_size": "100.0"
              },
              "last_minute": {
                "close": 429.701,
                "high": 429.725,
                "low": 429.701,
                "transactions": 15,
                "open": 429.725,
                "volume": 275,
                "vwap": 429.7099,
                "last_updated": 1797495601075402716,
                "decimal_volume": "275.0"
              },
              "fmv": 429.701,
              "fmv_last_updated": 1797495593572924928
            }
          ],
          "status": "OK",
          "request_id": "3c1a81659beb96b0ed2a3cdf38084291"
        }
        """;

    /// <summary>GET /v3/snapshot for five asset classes, captured on a Business plan on 2026-12-17.</summary>
    public const string SnapshotsUniversalMixedLive = """
        {
          "results": [
            {
              "market_status": "overnight_trading",
              "name": "Apple Inc.",
              "ticker": "AAPL",
              "type": "stocks",
              "session": {
                "overnight_trading_change": 1.935,
                "overnight_trading_change_percent": 0.593,
                "close": 328.505,
                "high": 329.125,
                "low": 326.521,
                "open": 326.831,
                "volume": 121868,
                "previous_close": 326.57,
                "last_updated": 1797495601086813952,
                "vwap": 328.13741,
                "decimal_volume": "121868.844139"
              },
              "last_quote": {
                "last_updated": 1797454800015210849,
                "timeframe": "DELAYED",
                "ask": 343.1,
                "ask_size": 40,
                "ask_exchange": 15,
                "bid": 310.12,
                "bid_size": 40,
                "bid_exchange": 15
              },
              "last_trade": {
                "last_updated": 1797454817768064356,
                "timeframe": "DELAYED",
                "id": "32847",
                "price": 325.78,
                "size": 1,
                "exchange": 15,
                "conditions": [
                  12,
                  37
                ],
                "decimal_size": "1.0"
              },
              "last_minute": {
                "close": 328.505,
                "high": 328.505,
                "low": 328.46,
                "transactions": 20,
                "open": 328.46,
                "volume": 220,
                "vwap": 328.50219,
                "last_updated": 1797495601079423465,
                "decimal_volume": "220.500000"
              },
              "fmv": 328.505,
              "fmv_last_updated": 1797495596452398336
            },
            {
              "ticker": "O:AAPL270115C00200000",
              "error": "NOT_ENTITLED",
              "message": "Not entitled to this ticker."
            },
            {
              "ticker": "X:BTCUSD",
              "error": "NOT_ENTITLED",
              "message": "Not entitled to this ticker."
            },
            {
              "ticker": "C:EURUSD",
              "error": "NOT_ENTITLED",
              "message": "Not entitled to this ticker."
            },
            {
              "ticker": "I:SPX",
              "error": "NOT_ENTITLED",
              "message": "Not entitled to this ticker."
            }
          ],
          "status": "OK",
          "request_id": "736ef57c48bd5ed72f3c817906c6fa43"
        }
        """;

    /// <summary>GET /v3/snapshot?type=stocks&amp;limit=2, captured on a Business plan on 2026-12-17.</summary>
    public const string SnapshotsUniversalPageLive = """
        {
          "results": [
            {
              "market_status": "overnight_trading",
              "name": "Agilent Technologies Inc.",
              "ticker": "A",
              "type": "stocks",
              "session": {
                "change": 0.49,
                "change_percent": 0.267,
                "overnight_trading_change": 0.76,
                "overnight_trading_change_percent": 0.414,
                "close": 184.17,
                "high": 184.17,
                "low": 183.41,
                "open": 183.41,
                "volume": 250,
                "previous_close": 183.41,
                "price": 183.9,
                "last_updated": 1797495361076273031,
                "vwap": 183.43432,
                "decimal_volume": "250.0"
              },
              "last_quote": {
                "last_updated": 1797494697436992018,
                "timeframe": "DELAYED",
                "ask": 186.9,
                "ask_size": 100,
                "ask_exchange": 21,
                "bid": 183.41,
                "bid_size": 100,
                "bid_exchange": 11
              },
              "last_trade": {
                "last_updated": 1797493995037210914,
                "timeframe": "DELAYED",
                "id": "52983525032496",
                "price": 183.9,
                "size": 1,
                "exchange": 11,
                "conditions": [
                  12,
                  37
                ],
                "decimal_size": "1.0"
              },
              "last_minute": {
                "close": 184.17,
                "high": 184.17,
                "low": 184.17,
                "transactions": 1,
                "open": 184.17,
                "volume": 8,
                "vwap": 184.17,
                "last_updated": 1797495361075902365,
                "decimal_volume": "8.0"
              },
              "fmv": 184.17,
              "fmv_last_updated": 1797495331435412224
            },
            {
              "market_status": "overnight_trading",
              "name": "Alcoa Corporation",
              "ticker": "AA",
              "type": "stocks",
              "session": {
                "change": 0.62,
                "change_percent": 1.833,
                "overnight_trading_change": 0.635,
                "overnight_trading_change_percent": 1.877,
                "close": 34.465,
                "high": 34.61,
                "low": 34.15,
                "open": 34.15,
                "volume": 8437,
                "previous_close": 33.83,
                "price": 34.45,
                "last_updated": 1797493501430711581,
                "vwap": 34.33087,
                "decimal_volume": "8437.148210"
              },
              "last_quote": {
                "last_updated": 1797492601254395976,
                "timeframe": "DELAYED",
                "ask": 35.8,
                "ask_size": 100,
                "ask_exchange": 11,
                "bid": 34.45,
                "bid_size": 100,
                "bid_exchange": 12
              },
              "last_trade": {
                "last_updated": 1797492601261426706,
                "timeframe": "DELAYED",
                "id": "52983542071367",
                "price": 34.45,
                "size": 179,
                "exchange": 12,
                "conditions": [
                  14,
                  12,
                  41
                ],
                "decimal_size": "179.0"
              },
              "last_minute": {
                "close": 34.465,
                "high": 34.465,
                "low": 34.465,
                "transactions": 1,
                "open": 34.465,
                "volume": 179,
                "vwap": 34.465,
                "last_updated": 1797492661074570619,
                "decimal_volume": "179.0"
              },
              "fmv": 34.465,
              "fmv_last_updated": 1797492601572358656
            }
          ],
          "status": "OK",
          "request_id": "877769d92a48a361928a48c723706961",
          "next_url": "https://api.massive.com/v3/snapshot?cursor=bGltaXQ9MiZvcmRlcj1hc2Mmc29ydD10aWNrZXImdGlja2VyLmd0PUFBJnRpY2tlci5sdGU9JnR5cGU9c3RvY2tz"
        }
        """;

    /// <summary>The documented sample for GET /v1/indicators/ema/{stockTicker}, verbatim.</summary>
    public const string StocksEma = """
        {
          "next_url": "https://api.massive.com/v1/indicators/ema/AAPL?cursor=YWN0aXZlPXRydWUmZGF0ZT0yMDIxLTA0LTI1JmxpbWl0PTEmb3JkZXI9YXNjJnBhZ2VfbWFya2VyPUElN0M5YWRjMjY0ZTgyM2E1ZjBiOGUyNDc5YmZiOGE1YmYwNDVkYzU0YjgwMDcyMWE2YmI1ZjBjMjQwMjU4MjFmNGZiJnNvcnQ9dGlja2Vy",
          "request_id": "a47d1beb8c11b6ae897ab76cdbbf35a3",
          "results": {
            "underlying": {
              "url": "https://api.massive.com/v2/aggs/ticker/AAPL/range/1/day/2003-01-01/2022-07-25"
            },
            "values": [
              {
                "timestamp": 1517562000016,
                "value": 140.139
              }
            ]
          },
          "status": "OK"
        }
        """;

    /// <summary>The documented sample for GET /v1/indicators/rsi/{stockTicker}, verbatim.</summary>
    public const string StocksRsi = """
        {
          "next_url": "https://api.massive.com/v1/indicators/rsi/AAPL?cursor=YWN0aXZlPXRydWUmZGF0ZT0yMDIxLTA0LTI1JmxpbWl0PTEmb3JkZXI9YXNjJnBhZ2VfbWFya2VyPUElN0M5YWRjMjY0ZTgyM2E1ZjBiOGUyNDc5YmZiOGE1YmYwNDVkYzU0YjgwMDcyMWE2YmI1ZjBjMjQwMjU4MjFmNGZiJnNvcnQ9dGlja2Vy",
          "request_id": "a47d1beb8c11b6ae897ab76cdbbf35a3",
          "results": {
            "underlying": {
              "url": "https://api.massive.com/v2/aggs/ticker/AAPL/range/1/day/2003-01-01/2022-07-25"
            },
            "values": [
              {
                "timestamp": 1517562000016,
                "value": 82.19
              }
            ]
          },
          "status": "OK"
        }
        """;

    /// <summary>The documented sample for GET /v1/indicators/macd/{stockTicker}, verbatim.</summary>
    public const string StocksMacd = """
        {
          "next_url": "https://api.massive.com/v1/indicators/macd/AAPL?cursor=YWN0aXZlPXRydWUmZGF0ZT0yMDIxLTA0LTI1JmxpbWl0PTEmb3JkZXI9YXNjJnBhZ2VfbWFya2VyPUElN0M5YWRjMjY0ZTgyM2E1ZjBiOGUyNDc5YmZiOGE1YmYwNDVkYzU0YjgwMDcyMWE2YmI1ZjBjMjQwMjU4MjFmNGZiJnNvcnQ9dGlja2Vy",
          "request_id": "a47d1beb8c11b6ae897ab76cdbbf35a3",
          "results": {
            "underlying": {
              "url": "https://api.massive.com/v2/aggs/ticker/AAPL/range/1/day/2003-01-01/2022-07-25"
            },
            "values": [
              {
                "histogram": 38.3801666667,
                "signal": 106.9811666667,
                "timestamp": 1517562000016,
                "value": 145.3613333333
              },
              {
                "histogram": 41.098859136,
                "signal": 102.7386283473,
                "timestamp": 1517562001016,
                "value": 143.8374874833
              }
            ]
          },
          "status": "OK"
        }
        """;

    /// <summary>
    /// A hand-written final page in the MACD envelope's shape, with no <c>next_url</c>, so a
    /// traversal that starts from <see cref="StocksMacd"/> ends after two requests.
    /// </summary>
    public const string StocksMacdLastPage = """
        {
          "request_id": "0d5b6f1e9f3c4a7b8e2d1c0f9a8b7c6d",
          "results": {
            "underlying": {
              "url": "https://api.massive.com/v2/aggs/ticker/AAPL/range/1/day/2003-01-01/2022-07-24"
            },
            "values": [
              {
                "histogram": 40.1,
                "signal": 101.2,
                "timestamp": 1517562002016,
                "value": 141.3
              }
            ]
          },
          "status": "OK"
        }
        """;

    /// <summary>
    /// The documented sample for GET /v2/ticks/stocks/trades/{ticker}/{date}, verbatim. The
    /// schema marks <c>T</c>, <c>f</c>, <c>e</c>, and <c>r</c> required; the sample omits all
    /// four, which is why the map types them nullable (D-G5). The <c>map</c> member is a key
    /// legend the schema does not declare, and is ignored on the way in.
    /// </summary>
    public const string StocksHistoricTrades = """
        {
          "db_latency": 11,
          "map": {
            "I": {
              "name": "orig_id",
              "type": "string"
            },
            "c": {
              "name": "conditions",
              "type": "int"
            },
            "e": {
              "name": "correction",
              "type": "int"
            },
            "f": {
              "name": "trf_timestamp",
              "type": "int64"
            },
            "i": {
              "name": "id",
              "type": "string"
            },
            "p": {
              "name": "price",
              "type": "float64"
            },
            "q": {
              "name": "sequence_number",
              "type": "int64"
            },
            "r": {
              "name": "trf_id",
              "type": "int"
            },
            "s": {
              "name": "size",
              "type": "int"
            },
            "t": {
              "name": "sip_timestamp",
              "type": "int64"
            },
            "x": {
              "name": "exchange",
              "type": "int"
            },
            "y": {
              "name": "participant_timestamp",
              "type": "int64"
            },
            "z": {
              "name": "tape",
              "type": "int"
            }
          },
          "results": [
            {
              "c": [
                12,
                41
              ],
              "i": "1",
              "p": 171.55,
              "q": 1063,
              "s": 100,
              "t": 1517562000016036600,
              "x": 11,
              "y": 1517562000015577000,
              "z": 3
            },
            {
              "c": [
                12,
                41
              ],
              "i": "2",
              "p": 171.55,
              "q": 1064,
              "s": 100,
              "t": 1517562000016038100,
              "x": 11,
              "y": 1517562000015577600,
              "z": 3
            }
          ],
          "results_count": 2,
          "success": true,
          "ticker": "AAPL"
        }
        """;

    /// <summary>
    /// The documented sample for GET /v2/ticks/stocks/nbbo/{ticker}/{date}, verbatim. The schema
    /// marks <c>T</c>, <c>f</c>, and <c>i</c> required; the sample omits all three, which is why
    /// the map types them nullable (D-G5).
    /// </summary>
    public const string StocksHistoricQuotes = """
        {
          "db_latency": 43,
          "map": {
            "P": {
              "name": "ask_price",
              "type": "float64"
            },
            "S": {
              "name": "ask_size",
              "type": "int"
            },
            "X": {
              "name": "ask_exchange",
              "type": "int"
            },
            "c": {
              "name": "conditions",
              "type": "int"
            },
            "f": {
              "name": "trf_timestamp",
              "type": "int64"
            },
            "i": {
              "name": "indicators",
              "type": "int"
            },
            "p": {
              "name": "bid_price",
              "type": "float64"
            },
            "q": {
              "name": "sequence_number",
              "type": "int"
            },
            "s": {
              "name": "bid_size",
              "type": "int"
            },
            "t": {
              "name": "sip_timestamp",
              "type": "int64"
            },
            "x": {
              "name": "bid_exchange",
              "type": "int"
            },
            "y": {
              "name": "participant_timestamp",
              "type": "int64"
            },
            "z": {
              "name": "tape",
              "type": "int"
            }
          },
          "results": [
            {
              "P": 0,
              "S": 0,
              "X": 0,
              "c": [
                1
              ],
              "p": 102.7,
              "q": 2060,
              "s": 60,
              "t": 1517562000065700400,
              "x": 11,
              "y": 1517562000065321200,
              "z": 3
            },
            {
              "P": 0,
              "S": 0,
              "X": 0,
              "c": [
                1
              ],
              "p": 170,
              "q": 2061,
              "s": 2,
              "t": 1517562000065791500,
              "x": 11,
              "y": 1517562000065408300,
              "z": 3
            }
          ],
          "results_count": 2,
          "success": true,
          "ticker": "AAPL"
        }
        """;

    /// <summary>
    /// The documented sample for GET /stocks/v1/splits, with one departure from the published
    /// text: the sample shows <c>"request_id": 1</c>, a number, while the envelope schema declares
    /// a string and every other endpoint returns one. The fixture uses the string, as the
    /// dividends fixture does for the same defect.
    /// </summary>
    public const string StocksSplits = """
        {
          "request_id": "1",
          "results": [
            {
              "adjustment_type": "forward_split",
              "execution_date": "2005-02-28",
              "historical_adjustment_factor": 0.017857,
              "id": "E90a77bdf742661741ed7c8fc086415f0457c2816c45899d73aaa88bdc8ff6025",
              "split_from": 1,
              "split_to": 2,
              "ticker": "AAPL"
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>
    /// The documented sample for GET /stocks/v1/exchanges, with one departure from the published
    /// text: <c>"request_id": 1</c> becomes a string, for the reason given on
    /// <see cref="StocksSplits"/>. The <c>count</c> member is not in the schema and is ignored.
    /// </summary>
    public const string StocksExchanges = """
        {
          "count": 2,
          "request_id": "1",
          "results": [
            {
              "id": "10",
              "locale": "US",
              "mic": "XNYS",
              "name": "New York Stock Exchange",
              "operating_mic": "XNYS",
              "participant_id": "N",
              "type": "exchange",
              "url": "https://www.nyse.com"
            },
            {
              "id": "12",
              "locale": "US",
              "mic": "XNAS",
              "name": "Nasdaq",
              "operating_mic": "XNAS",
              "participant_id": "T",
              "type": "exchange",
              "url": "https://www.nasdaq.com"
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>
    /// A hand-written final page in the exchanges envelope's shape, with no <c>next_url</c>, so a
    /// traversal from a cursored copy of <see cref="StocksExchanges"/> ends after two requests.
    /// The published sample has no cursor of its own; the test adds one.
    /// </summary>
    public const string StocksExchangesLastPage = """
        {
          "count": 1,
          "request_id": "2",
          "results": [
            {
              "id": "15",
              "locale": "US",
              "mic": "IEXG",
              "name": "Investors Exchange",
              "operating_mic": "IEXG",
              "participant_id": "V",
              "type": "exchange",
              "url": "https://www.iextrading.com"
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>An envelope in the singular shape with its payload missing: a 200 the caller cannot use.</summary>
    public const string SingularWithoutResults = """
        {
          "status": "OK",
          "request_id": "r"
        }
        """;

    /// <summary>An error body in the shape Massive returns for an unauthorized request.</summary>
    public const string Unauthorized = """
        {
          "status": "ERROR",
          "request_id": "b1a2c3d4e5f60718293a4b5c6d7e8f90",
          "error": "Unknown API Key"
        }
        """;

    /// <summary>
    /// A hand-written page in the shape the description gives GET /stocks/dev/trades/{ticker}.
    /// The service answered a plain-text 404 for the route when this was written (D22), so
    /// there is no published sample and nothing to capture; the values mirror the v3 trades
    /// sample where the fields coincide. <c>size_fraction</c> is required and described only as
    /// the fractional size, with no unit, so its values here are placeholders that prove only
    /// that a 64-bit integer round-trips.
    /// </summary>
    public const string StocksDevTrades = """
        {
          "next_url": "https://api.massive.com/stocks/dev/trades/AAPL?cursor=YXA9MTA2NCZhcz0mbGltaXQ9Mg",
          "request_id": "3f1c9e2b7a5d4c6e8b0a1f2d3c4e5b6a",
          "results": [
            {
              "conditions": [12, 41],
              "exchange": 11,
              "id": "1",
              "participant_timestamp": 1517562000015577000,
              "price": 171.55,
              "sequence_number": 1063,
              "sip_timestamp": 1517562000016036600,
              "size": 100,
              "size_fraction": 0,
              "tape": 3,
              "ticker": "AAPL"
            },
            {
              "conditions": [12, 37],
              "correction": 0,
              "exchange": 4,
              "id": "2",
              "participant_timestamp": 1517562000015578000,
              "price": 171.56,
              "sequence_number": 1064,
              "sip_timestamp": 1517562000016038100,
              "size": 1,
              "size_fraction": 250000000,
              "tape": 3,
              "ticker": "AAPL",
              "trf_id": 202,
              "trf_timestamp": 1517562000015000000
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>The documented sample for GET /v3/reference/tickers. It carries a cursor of its own.</summary>
    public const string ReferenceTickers = """
        {
          "count": 1,
          "next_url": "https://api.massive.com/v3/reference/tickers?cursor=YWN0aXZlPXRydWUmZGF0ZT0yMDIxLTA0LTI1JmxpbWl0PTEmb3JkZXI9YXNjJnBhZ2VfbWFya2VyPUElN0M5YWRjMjY0ZTgyM2E1ZjBiOGUyNDc5YmZiOGE1YmYwNDVkYzU0YjgwMDcyMWE2YmI1ZjBjMjQwMjU4MjFmNGZiJnNvcnQ9dGlja2Vy",
          "request_id": "e70013d92930de90e089dc8fa098888e",
          "results": [
            {
              "active": true,
              "cik": "0001090872",
              "composite_figi": "BBG000BWQYZ5",
              "currency_name": "usd",
              "last_updated_utc": "2021-04-25T00:00:00Z",
              "locale": "us",
              "market": "stocks",
              "name": "Agilent Technologies Inc.",
              "primary_exchange": "XNYS",
              "share_class_figi": "BBG001SCTQY4",
              "ticker": "A",
              "type": "CS"
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>
    /// A hand-written final page in the tickers envelope's shape, with no <c>next_url</c>, so a
    /// traversal from <see cref="ReferenceTickers"/> ends after two requests.
    /// </summary>
    public const string ReferenceTickersLastPage = """
        {
          "count": 1,
          "request_id": "e70013d92930de90e089dc8fa098888f",
          "results": [
            {
              "active": true,
              "cik": "0000006201",
              "composite_figi": "BBG005P7Q881",
              "currency_name": "usd",
              "last_updated_utc": "2021-04-25T00:00:00Z",
              "locale": "us",
              "market": "stocks",
              "name": "American Airlines Group Inc.",
              "primary_exchange": "XNAS",
              "share_class_figi": "BBG005P7Q907",
              "ticker": "AAL",
              "type": "CS"
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>The documented sample for GET /v3/reference/tickers/{ticker}.</summary>
    public const string ReferenceTickerDetails = """
        {
          "request_id": "31d59dda-80e5-4721-8496-d0d32a654afe",
          "results": {
            "active": true,
            "address": {
              "address1": "One Apple Park Way",
              "city": "Cupertino",
              "postal_code": "95014",
              "state": "CA"
            },
            "branding": {
              "icon_url": "https://api.massive.com/v1/reference/company-branding/d3d3LmFwcGxlLmNvbQ/images/2022-01-10_icon.png",
              "logo_url": "https://api.massive.com/v1/reference/company-branding/d3d3LmFwcGxlLmNvbQ/images/2022-01-10_logo.svg"
            },
            "cik": "0000320193",
            "composite_figi": "BBG000B9XRY4",
            "currency_name": "usd",
            "description": "Apple designs a wide variety of consumer electronic devices, including smartphones (iPhone), tablets (iPad), PCs (Mac), smartwatches (Apple Watch), AirPods, and TV boxes (Apple TV), among others. The iPhone makes up the majority of Apple's total revenue. In addition, Apple offers its customers a variety of services such as Apple Music, iCloud, Apple Care, Apple TV+, Apple Arcade, Apple Card, and Apple Pay, among others. Apple's products run internally developed software and semiconductors, and the firm is well known for its integration of hardware, software and services. Apple's products are distributed online as well as through company-owned stores and third-party retailers. The company generates roughly 40% of its revenue from the Americas, with the remainder earned internationally.",
            "homepage_url": "https://www.apple.com",
            "list_date": "1980-12-12",
            "locale": "us",
            "market": "stocks",
            "market_cap": 2771126040150,
            "name": "Apple Inc.",
            "phone_number": "(408) 996-1010",
            "primary_exchange": "XNAS",
            "round_lot": 100,
            "share_class_figi": "BBG001S5N8V8",
            "share_class_shares_outstanding": 16406400000,
            "sic_code": "3571",
            "sic_description": "ELECTRONIC COMPUTERS",
            "ticker": "AAPL",
            "ticker_root": "AAPL",
            "total_employees": 154000,
            "type": "CS",
            "weighted_shares_outstanding": 16334371000
          },
          "status": "OK"
        }
        """;

    /// <summary>
    /// GET /v3/reference/tickers/types?asset_class=stocks&amp;locale=us, captured from the live
    /// service on 2026-09-03 because the description publishes only a CSV example for it
    /// (D-R12). Reviewed: it carries no account identifier and no URL embeds a key.
    /// </summary>
    public const string ReferenceTickerTypes = """
        {
          "count": 24,
          "request_id": "b226ee899a65f4be25300c7af02eed7d",
          "results": [
            { "asset_class": "stocks", "code": "CS", "description": "Common Stock", "locale": "us" },
            { "asset_class": "stocks", "code": "PFD", "description": "Preferred Stock", "locale": "us" },
            { "asset_class": "stocks", "code": "WARRANT", "description": "Warrant", "locale": "us" },
            { "asset_class": "stocks", "code": "RIGHT", "description": "Rights", "locale": "us" },
            { "asset_class": "stocks", "code": "BOND", "description": "Corporate Bond", "locale": "us" },
            { "asset_class": "stocks", "code": "ETF", "description": "Exchange Traded Fund", "locale": "us" },
            { "asset_class": "stocks", "code": "ETN", "description": "Exchange Traded Note", "locale": "us" },
            { "asset_class": "stocks", "code": "ETV", "description": "Exchange Traded Vehicle", "locale": "us" },
            { "asset_class": "stocks", "code": "SP", "description": "Structured Product", "locale": "us" },
            { "asset_class": "stocks", "code": "ADRC", "description": "American Depository Receipt Common", "locale": "us" },
            { "asset_class": "stocks", "code": "ADRP", "description": "American Depository Receipt Preferred", "locale": "us" },
            { "asset_class": "stocks", "code": "ADRW", "description": "American Depository Receipt Warrants", "locale": "us" },
            { "asset_class": "stocks", "code": "ADRR", "description": "American Depository Receipt Rights", "locale": "us" },
            { "asset_class": "stocks", "code": "FUND", "description": "Fund", "locale": "us" },
            { "asset_class": "stocks", "code": "BASKET", "description": "Basket", "locale": "us" },
            { "asset_class": "stocks", "code": "UNIT", "description": "Unit", "locale": "us" },
            { "asset_class": "stocks", "code": "LT", "description": "Liquidating Trust", "locale": "us" },
            { "asset_class": "stocks", "code": "OS", "description": "Ordinary Shares", "locale": "us" },
            { "asset_class": "stocks", "code": "GDR", "description": "Global Depository Receipts", "locale": "us" },
            { "asset_class": "stocks", "code": "OTHER", "description": "Other Security Type", "locale": "us" },
            { "asset_class": "stocks", "code": "NYRS", "description": "New York Registry Shares", "locale": "us" },
            { "asset_class": "stocks", "code": "AGEN", "description": "Agency Bond", "locale": "us" },
            { "asset_class": "stocks", "code": "EQLK", "description": "Equity Linked Bond", "locale": "us" },
            { "asset_class": "stocks", "code": "ETS", "description": "Single-security ETF", "locale": "us" }
          ],
          "status": "OK"
        }
        """;

    /// <summary>
    /// The documented sample for GET /vX/reference/tickers/{id}/events. Each event spells its
    /// discriminator <c>type</c>, where the schema declares a required <c>event_type</c>; the
    /// live wire agrees with the sample, so the map types that property nullable and the SDK
    /// reads it as absent (D-R10). The fixture is the sample verbatim.
    /// </summary>
    public const string ReferenceTickerEvents = """
        {
          "request_id": "31d59dda-80e5-4721-8496-d0d32a654afe",
          "results": {
            "events": [
              {
                "date": "2022-06-09",
                "ticker_change": {
                  "ticker": "META"
                },
                "type": "ticker_change"
              },
              {
                "date": "2012-05-18",
                "ticker_change": {
                  "ticker": "FB"
                },
                "type": "ticker_change"
              }
            ],
            "name": "Meta Platforms, Inc. Class A Common Stock"
          },
          "status": "OK"
        }
        """;

    /// <summary>
    /// Live capture from 2026-12-17 for GET /v1/related-companies/{ticker}. The service now sends
    /// <c>ticker</c> in place of the published sample's <c>stock_symbol</c> in the envelope.
    /// </summary>
    public const string ReferenceRelatedCompanies = """
        {
          "request_id": "fixture-capture",
          "results": [
            {
              "ticker": "MSFT"
            },
            {
              "ticker": "GOOGL"
            },
            {
              "ticker": "AMZN"
            },
            {
              "ticker": "GOOG"
            },
            {
              "ticker": "NVDA"
            },
            {
              "ticker": "TSLA"
            },
            {
              "ticker": "META"
            },
            {
              "ticker": "NFLX"
            },
            {
              "ticker": "BRK.B"
            },
            {
              "ticker": "DIS"
            }
          ],
          "status": "OK",
          "ticker": "AAPL"
        }
        """;

    /// <summary>
    /// The documented sample for GET /v1/marketstatus/now: the body is the payload, with no
    /// envelope (decision D17). The sample omits <c>indicesGroups</c>, which the live service
    /// sends; the model leaves it null here.
    /// </summary>
    public const string ReferenceMarketStatus = """
        {
          "afterHours": true,
          "currencies": {
            "crypto": "open",
            "fx": "open"
          },
          "earlyHours": false,
          "exchanges": {
            "nasdaq": "extended-hours",
            "nyse": "extended-hours",
            "otc": "closed"
          },
          "market": "extended-hours",
          "serverTime": "2020-11-10T17:37:37-05:00"
        }
        """;

    /// <summary>The documented sample for GET /v3/reference/conditions.</summary>
    public const string ReferenceConditions = """
        {
          "count": 1,
          "request_id": "31d59dda-80e5-4721-8496-d0d32a654afe",
          "results": [
            {
              "asset_class": "stocks",
              "data_types": [
                "trade"
              ],
              "id": 2,
              "name": "Average Price Trade",
              "sip_mapping": {
                "CTA": "B",
                "UTP": "W"
              },
              "type": "condition",
              "update_rules": {
                "consolidated": {
                  "updates_high_low": false,
                  "updates_open_close": false,
                  "updates_volume": true
                },
                "market_center": {
                  "updates_high_low": false,
                  "updates_open_close": false,
                  "updates_volume": true
                }
              }
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>
    /// GET /v3/reference/exchanges?asset_class=stocks&amp;locale=us, captured from the live
    /// service on 2026-09-03 because the description publishes only a CSV example for it
    /// (D-R12). Reviewed: it carries no account identifier and no URL embeds a key.
    /// </summary>
    public const string ReferenceExchanges = """
        {
          "count": 27,
          "request_id": "33edc6f450e0bb88f54bb3e1329f10e7",
          "results": [
            { "acronym": "AMEX", "asset_class": "stocks", "id": 1, "locale": "us", "mic": "XASE", "name": "NYSE American, LLC", "operating_mic": "XNYS", "participant_id": "A", "type": "exchange", "url": "https://www.nyse.com/markets/nyse-american" },
            { "asset_class": "stocks", "id": 2, "locale": "us", "mic": "XBOS", "name": "Nasdaq Texas, Inc.", "operating_mic": "XNAS", "participant_id": "B", "type": "exchange", "url": "https://www.nasdaq.com/solutions/nasdaq-bx-stock-market" },
            { "acronym": "NSX", "asset_class": "stocks", "id": 3, "locale": "us", "mic": "XCIS", "name": "NYSE National, Inc.", "operating_mic": "XNYS", "participant_id": "C", "type": "exchange", "url": "https://www.nyse.com/markets/nyse-national" },
            { "asset_class": "stocks", "id": 4, "locale": "us", "mic": "XADF", "name": "FINRA Alternative Display Facility", "operating_mic": "FINR", "participant_id": "D", "type": "TRF", "url": "https://www.finra.org" },
            { "asset_class": "stocks", "id": 5, "locale": "us", "name": "Unlisted Trading Privileges", "operating_mic": "XNAS", "participant_id": "E", "type": "SIP", "url": "https://www.utpplan.com" },
            { "asset_class": "stocks", "id": 6, "locale": "us", "mic": "XISE", "name": "International Securities Exchange, LLC - Stocks", "operating_mic": "XNAS", "participant_id": "I", "type": "TRF", "url": "https://nasdaq.com/solutions/nasdaq-ise" },
            { "asset_class": "stocks", "id": 7, "locale": "us", "mic": "EDGA", "name": "Cboe EDGA", "operating_mic": "XCBO", "participant_id": "J", "type": "exchange", "url": "https://www.cboe.com/us/equities" },
            { "asset_class": "stocks", "id": 8, "locale": "us", "mic": "EDGX", "name": "Cboe EDGX", "operating_mic": "XCBO", "participant_id": "K", "type": "exchange", "url": "https://www.cboe.com/us/equities" },
            { "asset_class": "stocks", "id": 9, "locale": "us", "mic": "XCHI", "name": "NYSE Texas, Inc.", "operating_mic": "XNYS", "participant_id": "M", "type": "exchange", "url": "https://www.nyse.com/markets/nyse-texas" },
            { "asset_class": "stocks", "id": 10, "locale": "us", "mic": "XNYS", "name": "New York Stock Exchange", "operating_mic": "XNYS", "participant_id": "N", "type": "exchange", "url": "https://www.nyse.com" },
            { "asset_class": "stocks", "id": 11, "locale": "us", "mic": "ARCX", "name": "NYSE Arca, Inc.", "operating_mic": "XNYS", "participant_id": "P", "type": "exchange", "url": "https://www.nyse.com/markets/nyse-arca" },
            { "asset_class": "stocks", "id": 12, "locale": "us", "mic": "XNAS", "name": "Nasdaq", "operating_mic": "XNAS", "participant_id": "T", "type": "exchange", "url": "https://www.nasdaq.com" },
            { "asset_class": "stocks", "id": 13, "locale": "us", "name": "Consolidated Tape Association", "operating_mic": "XNYS", "participant_id": "S", "type": "SIP", "url": "https://www.nyse.com/data/cta" },
            { "asset_class": "stocks", "id": 14, "locale": "us", "mic": "LTSE", "name": "Long-Term Stock Exchange", "operating_mic": "LTSE", "participant_id": "L", "type": "exchange", "url": "https://www.ltse.com" },
            { "asset_class": "stocks", "id": 15, "locale": "us", "mic": "IEXG", "name": "Investors Exchange", "operating_mic": "IEXG", "participant_id": "V", "type": "exchange", "url": "https://www.iextrading.com" },
            { "asset_class": "stocks", "id": 16, "locale": "us", "mic": "CBSX", "name": "Cboe Stock Exchange", "operating_mic": "XCBO", "participant_id": "W", "type": "TRF", "url": "https://www.cboe.com" },
            { "asset_class": "stocks", "id": 17, "locale": "us", "mic": "XPHL", "name": "Nasdaq Philadelphia Exchange LLC", "operating_mic": "XNAS", "participant_id": "X", "type": "exchange", "url": "https://www.nasdaq.com/solutions/nasdaq-phlx" },
            { "asset_class": "stocks", "id": 18, "locale": "us", "mic": "BATY", "name": "Cboe BYX", "operating_mic": "XCBO", "participant_id": "Y", "type": "exchange", "url": "https://www.cboe.com/us/equities" },
            { "asset_class": "stocks", "id": 19, "locale": "us", "mic": "BATS", "name": "Cboe BZX", "operating_mic": "XCBO", "participant_id": "Z", "type": "exchange", "url": "https://www.cboe.com/us/equities" },
            { "asset_class": "stocks", "id": 20, "locale": "us", "mic": "EPRL", "name": "MIAX Pearl", "operating_mic": "MIHI", "participant_id": "H", "type": "exchange", "url": "https://www.miaxoptions.com/alerts/pearl-equities" },
            { "asset_class": "stocks", "id": 21, "locale": "us", "mic": "MEMX", "name": "Members Exchange", "operating_mic": "MEMX", "participant_id": "U", "type": "exchange", "url": "https://www.memx.com" },
            { "acronym": "24X", "asset_class": "stocks", "id": 22, "locale": "us", "mic": "24EQ", "name": "24X National Exchange LLC", "operating_mic": "24EQ", "participant_id": "G", "type": "exchange", "url": "https://24exchange.com/" },
            { "acronym": "TXSE", "asset_class": "stocks", "id": 23, "locale": "us", "mic": "TXSE", "name": "Texas Stock Exchange LLC", "operating_mic": "TXSE", "participant_id": "F", "type": "exchange", "url": "https://txse.com/" },
            { "asset_class": "stocks", "id": 62, "locale": "us", "mic": "OOTC", "name": "OTC Equity Security", "operating_mic": "FINR", "type": "ORF", "url": "https://www.finra.org/filing-reporting/over-the-counter-reporting-facility-orf" },
            { "asset_class": "stocks", "id": 201, "locale": "us", "mic": "FINY", "name": "FINRA NYSE TRF", "operating_mic": "FINR", "type": "TRF", "url": "https://www.finra.org" },
            { "asset_class": "stocks", "id": 202, "locale": "us", "mic": "FINN", "name": "FINRA Nasdaq TRF Carteret", "operating_mic": "FINR", "type": "TRF", "url": "https://www.finra.org" },
            { "asset_class": "stocks", "id": 203, "locale": "us", "mic": "FINC", "name": "FINRA Nasdaq TRF Chicago", "operating_mic": "FINR", "type": "TRF", "url": "https://www.finra.org" }
          ],
          "status": "OK"
        }
        """;

    /// <summary>The documented sample for GET /v3/reference/dividends. It carries a cursor of its own.</summary>
    public const string ReferenceDividends = """
        {
          "next_url": "https://api.massive.com/v3/reference/dividends/AAPL?cursor=YWN0aXZlPXRydWUmZGF0ZT0yMDIxLTA0LTI1JmxpbWl0PTEmb3JkZXI9YXNjJnBhZ2VfbWFya2VyPUElN0M5YWRjMjY0ZTgyM2E1ZjBiOGUyNDc5YmZiOGE1YmYwNDVkYzU0YjgwMDcyMWE2YmI1ZjBjMjQwMjU4MjFmNGZiJnNvcnQ9dGlja2Vy",
          "request_id": "6a7e466379af0a71039d60cc78e72282",
          "results": [
            {
              "cash_amount": 0.22,
              "declaration_date": "2021-10-28",
              "dividend_type": "CD",
              "ex_dividend_date": "2021-11-05",
              "frequency": 4,
              "id": "E8e3c4f794613e9205e2f178a36c53fcc57cdabb55e1988c87b33f9e52e221444",
              "pay_date": "2021-11-11",
              "record_date": "2021-11-08",
              "ticker": "AAPL"
            },
            {
              "cash_amount": 0.22,
              "declaration_date": "2021-07-27",
              "dividend_type": "CD",
              "ex_dividend_date": "2021-08-06",
              "frequency": 4,
              "id": "E6436c5475706773f03490acf0b63fdb90b2c72bfeed329a6eb4afc080acd80ae",
              "pay_date": "2021-08-12",
              "record_date": "2021-08-09",
              "ticker": "AAPL"
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>The documented sample for GET /v3/reference/splits. It carries a cursor of its own.</summary>
    public const string ReferenceSplits = """
        {
          "next_url": "https://api.massive.com/v3/splits/AAPL?cursor=YWN0aXZlPXRydWUmZGF0ZT0yMDIxLTA0LTI1JmxpbWl0PTEmb3JkZXI9YXNjJnBhZ2VfbWFya2VyPUElN0M5YWRjMjY0ZTgyM2E1ZjBiOGUyNDc5YmZiOGE1YmYwNDVkYzU0YjgwMDcyMWE2YmI1ZjBjMjQwMjU4MjFmNGZiJnNvcnQ9dGlja2Vy",
          "request_id": "6a7e466379af0a71039d60cc78e72282",
          "results": [
            {
              "execution_date": "2020-08-31",
              "id": "E36416cce743c3964c5da63e1ef1626c0aece30fb47302eea5a49c0055c04e8d0",
              "split_from": 1,
              "split_to": 4,
              "ticker": "AAPL"
            },
            {
              "execution_date": "2005-02-28",
              "id": "E90a77bdf742661741ed7c8fc086415f0457c2816c45899d73aaa88bdc8ff6025",
              "split_from": 1,
              "split_to": 2,
              "ticker": "AAPL"
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>The documented sample for GET /v3/reference/options/contracts.</summary>
    public const string ReferenceOptionsContracts = """
        {
          "request_id": "603902c0-a5a5-406f-bd08-f030f92418fa",
          "results": [
            {
              "cfi": "OCASPS",
              "contract_type": "call",
              "exercise_style": "american",
              "expiration_date": "2021-11-19",
              "primary_exchange": "BATO",
              "shares_per_contract": 100,
              "strike_price": 85,
              "ticker": "O:AAPL211119C00085000",
              "underlying_ticker": "AAPL"
            },
            {
              "additional_underlyings": [
                {
                  "amount": 44,
                  "type": "equity",
                  "underlying": "VMW"
                },
                {
                  "amount": 6.53,
                  "type": "currency",
                  "underlying": "USD"
                }
              ],
              "cfi": "OCASPS",
              "contract_type": "call",
              "exercise_style": "american",
              "expiration_date": "2021-11-19",
              "primary_exchange": "BATO",
              "shares_per_contract": 100,
              "strike_price": 90,
              "ticker": "O:AAPL211119C00090000",
              "underlying_ticker": "AAPL"
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>The documented sample for GET /v3/reference/options/contracts/{options_ticker}.</summary>
    public const string ReferenceOptionsContract = """
        {
          "request_id": "603902c0-a5a5-406f-bd08-f030f92418fa",
          "results": {
            "additional_underlyings": [
              {
                "amount": 44,
                "type": "equity",
                "underlying": "VMW"
              },
              {
                "amount": 6.53,
                "type": "currency",
                "underlying": "USD"
              }
            ],
            "cfi": "OCASPS",
            "contract_type": "call",
            "exercise_style": "american",
            "expiration_date": "2021-11-19",
            "primary_exchange": "BATO",
            "shares_per_contract": 100,
            "strike_price": 85,
            "ticker": "O:AAPL211119C00085000",
            "underlying_ticker": "AAPL"
          },
          "status": "OK"
        }
        """;

    /// <summary>
    /// Live capture from 2026-12-17 for GET /vX/reference/ipos. It replaces the published sample
    /// because the service omits <c>issue_start_date</c> and <c>issue_end_date</c>. FJET was chosen
    /// because it supplies distinct <c>min_shares_offered</c> and <c>max_shares_offered</c> values.
    /// </summary>
    public const string ReferenceIpos = """
        {
          "request_id": "fixture-capture",
          "results": [
            {
              "announced_date": "2025-12-10",
              "currency_code": "USD",
              "final_issue_price": 3.59,
              "highest_offer_price": 3.59,
              "ipo_status": "history",
              "isin": "US85529M1045",
              "issuer_name": "Starfighters Space Inc",
              "last_updated": "2026-01-27",
              "listing_date": "2025-12-18",
              "lot_size": 100,
              "lowest_offer_price": 3.59,
              "max_shares_offered": 11142061,
              "min_shares_offered": 9063550,
              "primary_exchange": "XASE",
              "security_description": "Ordinary Shares",
              "security_type": "CS",
              "ticker": "FJET",
              "total_offer_size": 3.999999899e+07,
              "us_code": "85529M104"
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>
    /// The documented sample for GET /v1/reference/ipos, with three departures from the
    /// published text: the schema types <c>announced_date</c>, <c>last_updated</c>, and
    /// <c>listing_date</c> as 64-bit integers, while the sample shows the same calendar dates as
    /// the <c>vX</c> sample. The model follows the schema, so the fixture carries each date as
    /// the Unix nanosecond count of its midnight UTC, the unit the operation's own
    /// <c>listing_date</c> filter documents (D-R10). The route answered a plain-text 404 on
    /// 2026-09-03, so the wire cannot settle this; the live pin flips when it can.
    /// </summary>
    public const string ReferenceIposV1 = """
        {
          "request_id": "6a7e466379af0a71039d60cc78e72282",
          "results": [
            {
              "announced_date": 1717200000000000000,
              "currency_code": "USD",
              "final_issue_price": 17,
              "highest_offer_price": 17,
              "ipo_status": "history",
              "isin": "US75383L1026",
              "issuer_name": "Rapport Therapeutics Inc.",
              "last_updated": 1719446400000000000,
              "listing_date": 1717718400000000000,
              "lot_size": 100,
              "lowest_offer_price": 17,
              "max_shares_offered": 8000000,
              "min_shares_offered": 1000000,
              "primary_exchange": "XNAS",
              "security_description": "Ordinary Shares",
              "security_type": "CS",
              "shares_outstanding": 35376457,
              "ticker": "RAPP",
              "total_offer_size": 136000000,
              "us_code": "75383L102"
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>
    /// Live capture from 2026-12-17 for GET /stocks/v1/short-interest. It replaces the published
    /// sample because the service no longer sends <c>count</c>.
    /// </summary>
    public const string ReferenceShortInterest = """
        {
          "request_id": "fixture-capture",
          "results": [
            {
              "avg_daily_volume": 2340158,
              "days_to_cover": 1.67,
              "settlement_date": "2025-03-14",
              "short_interest": 3906231,
              "ticker": "A"
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>
    /// Live capture from 2026-12-17 for GET /stocks/v1/short-volume. It replaces the published
    /// sample because the service no longer sends <c>count</c>.
    /// </summary>
    public const string ReferenceShortVolume = """
        {
          "request_id": "fixture-capture",
          "results": [
            {
              "adf_short_volume": 0,
              "adf_short_volume_exempt": 0,
              "date": "2025-03-25",
              "exempt_volume": 1.000000,
              "nasdaq_carteret_short_volume": 179943,
              "nasdaq_carteret_short_volume_exempt": 1,
              "nasdaq_chicago_short_volume": 1,
              "nasdaq_chicago_short_volume_exempt": 0,
              "non_exempt_volume": 181218.000000,
              "nyse_short_volume": 1275,
              "nyse_short_volume_exempt": 0,
              "short_volume": 181219.000000,
              "short_volume_ratio": 31.57,
              "ticker": "A",
              "total_volume": 574084.000000
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>
    /// The documented sample for GET /stocks/vX/float, with one departure from the published
    /// text: <c>"request_id": 1</c> becomes a string, for the reason given on
    /// <see cref="StocksDividends"/>.
    /// </summary>
    public const string ReferenceFloat = """
        {
          "request_id": "1",
          "results": [
            {
              "effective_date": "2025-11-01",
              "free_float": 15000000000,
              "free_float_percent": 98.5,
              "ticker": "AAPL"
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>
    /// GET /v1/reference/sec/filings?type=10-K&amp;limit=2&amp;sort=filing_date&amp;order=desc,
    /// captured from the live service on 2026-09-03 because the description publishes no example
    /// for it (D-R12). Reviewed: it carries no account identifier and no URL embeds a key. The
    /// wire carries fields the description does not declare (<c>main_file_url</c>,
    /// <c>xbrl_instance_url</c>, and a <c>tickers</c> array on the company), which the models
    /// ignore, and its dates are the compact digits D-R9 binds as strings.
    /// </summary>
    public const string ReferenceSecFilings = """
        {
          "count": 2,
          "next_url": "https://api.massive.com/v1/reference/sec/filings?cursor=YXA9MjAyNjA5MDImYXM9MDAwMTAxMDQ3MC0yNi0wMDAwMTAmbGltaXQ9MiZvcmRlcj1kZXNjJnNvcnQ9ZmlsaW5nX2RhdGUmdHlwZT0xMC1L",
          "request_id": "18a640368b180ab2bc59c32d803c411c",
          "results": [
            {
              "acceptance_datetime": "20260902103943",
              "accession_number": "0001683168-26-006873",
              "entities": [
                {
                  "company_data": {
                    "cik": "0002087656",
                    "name": "MYX Inc.",
                    "sic": "7374"
                  },
                  "relation": "filer"
                }
              ],
              "files_count": 65,
              "filing_date": "20260902",
              "id": "0001683168-26-006873",
              "main_file_url": "https://api.massive.com/v1/reference/sec/filings/0001683168-26-006873/files/myx_i10k-053126.htm",
              "period_of_report_date": "20260531",
              "source_url": "https://www.sec.gov/Archives/edgar/data/2087656/000168316826006873/0001683168-26-006873.txt",
              "type": "10-K",
              "xbrl_instance_url": "https://api.massive.com/v1/reference/sec/filings/0001683168-26-006873/files/myx_i10k-053126_htm.xml"
            },
            {
              "acceptance_datetime": "20260902151927",
              "accession_number": "0001010470-26-000010",
              "entities": [
                {
                  "company_data": {
                    "cik": "0001010470",
                    "name": "PROVIDENT FINANCIAL HOLDINGS INC",
                    "sic": "6035",
                    "ticker": "PROV",
                    "tickers": [
                      "PROV"
                    ]
                  },
                  "relation": "filer"
                }
              ],
              "files_count": 142,
              "filing_date": "20260902",
              "id": "0001010470-26-000010",
              "main_file_url": "https://api.massive.com/v1/reference/sec/filings/0001010470-26-000010/files/prov-20260630x10k.htm",
              "period_of_report_date": "20260630",
              "source_url": "https://www.sec.gov/Archives/edgar/data/1010470/000101047026000010/0001010470-26-000010.txt",
              "type": "10-K",
              "xbrl_instance_url": "https://api.massive.com/v1/reference/sec/filings/0001010470-26-000010/files/prov-20260630x10k_htm.xml"
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>
    /// The page after <see cref="ReferenceSecFilings"/>, captured on 2026-09-03 by following its
    /// cursor and trimmed to its first filing with the cursor removed, so a traversal that starts
    /// on the first page ends here. Reviewed as the first page was.
    /// </summary>
    public const string ReferenceSecFilingsLastPage = """
        {
          "count": 1,
          "request_id": "0801eb323ee313fc400388d884bc1020",
          "results": [
            {
              "acceptance_datetime": "20260902163656",
              "accession_number": "0000858877-26-000132",
              "entities": [
                {
                  "company_data": {
                    "cik": "0000858877",
                    "name": "CISCO SYSTEMS, INC.",
                    "sic": "3576",
                    "ticker": "CSCO",
                    "tickers": [
                      "CSCO"
                    ]
                  },
                  "relation": "filer"
                }
              ],
              "files_count": 155,
              "filing_date": "20260902",
              "id": "0000858877-26-000132",
              "main_file_url": "https://api.massive.com/v1/reference/sec/filings/0000858877-26-000132/files/csco-20260725.htm",
              "period_of_report_date": "20260725",
              "source_url": "https://www.sec.gov/Archives/edgar/data/858877/000085887726000132/0000858877-26-000132.txt",
              "type": "10-K",
              "xbrl_instance_url": "https://api.massive.com/v1/reference/sec/filings/0000858877-26-000132/files/csco-20260725_htm.xml"
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>
    /// GET /v1/reference/sec/filings/0001683168-26-006873, captured from the live service on
    /// 2026-09-03 because the description publishes no example for it (D-R12). Reviewed: it
    /// carries no account identifier and no URL embeds a key. The payload is the first filing of
    /// <see cref="ReferenceSecFilings"/> as one object under <c>results</c>.
    /// </summary>
    public const string ReferenceSecFiling = """
        {
          "count": 1,
          "request_id": "d47da93daf98dacd49b64aa826f9fd40",
          "results": {
            "acceptance_datetime": "20260902103943",
            "accession_number": "0001683168-26-006873",
            "entities": [
              {
                "company_data": {
                  "cik": "0002087656",
                  "name": "MYX Inc.",
                  "sic": "7374"
                },
                "relation": "filer"
              }
            ],
            "files_count": 65,
            "filing_date": "20260902",
            "id": "0001683168-26-006873",
            "main_file_url": "https://api.massive.com/v1/reference/sec/filings/0001683168-26-006873/files/myx_i10k-053126.htm",
            "period_of_report_date": "20260531",
            "source_url": "https://www.sec.gov/Archives/edgar/data/2087656/000168316826006873/0001683168-26-006873.txt",
            "type": "10-K",
            "xbrl_instance_url": "https://api.massive.com/v1/reference/sec/filings/0001683168-26-006873/files/myx_i10k-053126_htm.xml"
          },
          "status": "OK"
        }
        """;

    /// <summary>
    /// GET /v1/reference/sec/filings/0001683168-26-006873/files?limit=2&amp;sort=sequence&amp;order=asc,
    /// captured from the live service on 2026-09-03 because the description publishes no example
    /// for it (D-R12). Reviewed: it carries no account identifier and no URL embeds a key. The
    /// wire carries a <c>filing_id</c> the description does not declare, which the model ignores.
    /// </summary>
    public const string ReferenceSecFilingFiles = """
        {
          "count": 2,
          "next_url": "https://api.massive.com/v1/reference/sec/filings/0001683168-26-006873/files?cursor=YXA9MiZhcz1teXhfZXgyMzAxLmh0bSZsaW1pdD0yJm9yZGVyPWFzYyZzb3J0PXNlcXVlbmNl",
          "request_id": "62c18c45afd33e7312ed59d6aa1d417b",
          "results": [
            {
              "description": "FORM 10-K FOR MAY 2026",
              "filename": "myx_i10k-053126.htm",
              "filing_id": "0001683168-26-006873",
              "id": "myx_i10k-053126.htm",
              "sequence": 1,
              "size_bytes": 377038,
              "source_url": "https://www.sec.gov/Archives/edgar/data/2087656/000168316826006873/myx_i10k-053126.htm",
              "type": "10-K"
            },
            {
              "description": "CONSENT OF INDEPENDENT REGISTERED PUBLIC ACCOUNTING FIRM",
              "filename": "myx_ex2301.htm",
              "filing_id": "0001683168-26-006873",
              "id": "myx_ex2301.htm",
              "sequence": 2,
              "size_bytes": 4408,
              "source_url": "https://www.sec.gov/Archives/edgar/data/2087656/000168316826006873/myx_ex2301.htm",
              "type": "EX-32.1"
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>
    /// Live capture from 2026-12-17 for GET /stocks/filings/10-K/vX/sections. It replaces the
    /// published sample because the service no longer sends <c>count</c>. Both revisions use
    /// this fixture to exercise the shared model (D26).
    /// </summary>
    public const string ReferenceTenKSections = """
        {
          "next_url": "https://api.massive.com/?cursor=fixture-capture",
          "request_id": "fixture-capture",
          "results": [
            {
              "cik": "0000320193",
              "filing_date": "2023-11-03",
              "filing_url": "https://www.sec.gov/Archives/edgar/data/320193/0000320193-23-000106.txt",
              "period_end": "2023-09-30",
              "section": "business",
              "text": "Item 1.    Business\nCompany Background\nThe Company designs, manufactures and markets smartphones, personal computers, tablets, wearables and accessories, and sells a variety of related services. The Company\u0027s fiscal year is the 52- or 53-week period that ends on the last Saturday of September.\nProducts\niPhone\niPhone\u00AE is the Company\u0027s line of smartphones based on its iOS operating system. The iPhone line includes iPhone 15 Pro, iPhone 15, iPhone 14, iPhone 13 and iPhone SE\u00AE.\nMac\nMac\u00AE is the Company\u0027s line of personal computers based on its macOS\u00AE operating system. The Mac line includes laptops MacBook Air\u00AE and MacBook Pro\u00AE, as well as desktops iMac\u00AE, Mac mini\u00AE, Mac Studio\u00AE and Mac Pro\u00AE.\niPad\niPad\u00AE is the Company\u0027s line of multipurpose tablets based on its iPadOS\u00AE operating system. The iPad line includes iPad Pro\u00AE, iPad Air\u00AE, iPad and iPad mini\u00AE.\nWearables, Home and Accessories\nWearables includes smartwatches and wireless headphones. The Company\u0027s line of smartwatches, based on its watchOS\u00AE operating system, includes Apple Watch Ultra\u2122 2, Apple Watch\u00AE Series 9 and Apple Watch SE\u00AE. The Company\u0027s line of wireless headphones includes AirPods\u00AE, AirPods Pro\u00AE, AirPods Max\u2122 and Beats\u00AE products.\nHome includes Apple TV\u00AE, the Company\u0027s media streaming and gaming device based on its tvOS\u00AE operating system, and HomePod\u00AE and HomePod mini\u00AE, high-fidelity wireless smart speakers.\nAccessories includes Apple-branded and third-party accessories.\nApple Inc. | 2023 Form 10-K | 1\nServices\nAdvertising\nThe Company\u0027s advertising services include third-party licensing arrangements and the Company\u0027s own advertising platforms.\nAppleCare\nThe Company offers a portfolio of fee-based service and support products under the AppleCare\u00AE brand. The offerings provide priority access to Apple technical support, access to the global Apple authorized service network for repair and replacement services, and in many cases additional coverage for instances of accidental damage or theft and loss, depending on the country and type of product.\nCloud Services\nThe Company\u0027s cloud services store and keep customers\u0027 content up-to-date and available across multiple Apple devices and Windows personal computers.\nDigital Content\nThe Company operates various platforms, including the App Store\u00AE, that allow customers to discover and download applications and digital content, such as books, music, video, games and podcasts.\nThe Company also offers digital content through subscription-based services, including Apple Arcade\u00AE, a game subscription service; Apple Fitness\u002BSM, a personalized fitness service; Apple Music\u00AE, which offers users a curated listening experience with on-demand radio stations; Apple News\u002B\u00AE, a subscription news and magazine service; and Apple TV\u002B\u00AE, which offers exclusive original content and live sports.\nPayment Services\nThe Company offers payment services, including Apple Card\u00AE, a co-branded credit card, and Apple Pay\u00AE, a cashless payment service.\nSegments\nThe Company manages its business primarily on a geographic basis. The Company\u0027s reportable segments consist of the Americas, Europe, Greater China, Japan and Rest of Asia Pacific. Americas includes both North and South America. Europe includes European countries, as well as India, the Middle East and Africa. Greater China includes China mainland, Hong Kong and Taiwan. Rest of Asia Pacific includes Australia and those Asian countries not included in the Company\u0027s other reportable segments. Although the reportable segments provide similar hardware and software products and similar services, each one is managed separately to better align with the location of the Company\u0027s customers and distribution partners and the unique market dynamics of each geographic region.\nMarkets and Distribution\nThe Company\u0027s customers are primarily in the consumer, small and mid-sized business, education, enterprise and government markets. The Company sells its products and resells third-party products in most of its major markets directly to customers through its retail and online stores and its direct sales force. The Company also employs a variety of indirect distribution channels, such as third-party cellular network carriers, wholesalers, retailers and resellers. During 2023, the Company\u0027s net sales through its direct and indirect distribution channels accounted for 37% and 63%, respectively, of total net sales.\nCompetition\nThe markets for the Company\u0027s products and services are highly competitive, and are characterized by aggressive price competition and resulting downward pressure on gross margins, frequent introduction of new products and services, short product life cycles, evolving industry standards, continual improvement in product price and performance characteristics, rapid adoption of technological advancements by competitors, and price sensitivity on the part of consumers and businesses. Many of the Company\u0027s competitors seek to compete primarily through aggressive pricing and very low cost structures, and by imitating the Company\u0027s products and infringing on its intellectual property.\nApple Inc. | 2023 Form 10-K | 2\nThe Company\u0027s ability to compete successfully depends heavily on ensuring the continuing and timely introduction of innovative new products, services and technologies to the marketplace. The Company designs and develops nearly the entire solution for its products, including the hardware, operating system, numerous software applications and related services. Principal competitive factors important to the Company include price, product and service features (including security features), relative price and performance, product and service quality and reliability, design innovation, a strong third-party software and accessories ecosystem, marketing and distribution capability, service and support, and corporate reputation.\nThe Company is focused on expanding its market opportunities related to smartphones, personal computers, tablets, wearables and accessories, and services. The Company faces substantial competition in these markets from companies that have significant technical, marketing, distribution and other resources, as well as established hardware, software, and service offerings with large customer bases. In addition, some of the Company\u0027s competitors have broader product lines, lower-priced products and a larger installed base of active devices. Competition has been particularly intense as competitors have aggressively cut prices and lowered product margins. Certain competitors have the resources, experience or cost structures to provide products at little or no profit or even at a loss. The Company\u0027s services compete with business models that provide content to users for free and use illegitimate means to obtain third-party digital content and applications. The Company faces significant competition as competitors imitate the Company\u0027s product features and applications within their products, or collaborate to offer integrated solutions that are more competitive than those they currently offer.\nSupply of Components\nAlthough most components essential to the Company\u0027s business are generally available from multiple sources, certain components are currently obtained from single or limited sources. The Company also competes for various components with other participants in the markets for smartphones, personal computers, tablets, wearables and accessories. Therefore, many components used by the Company, including those that are available from multiple sources, are at times subject to industry-wide shortage and significant commodity pricing fluctuations.\nThe Company uses some custom components that are not commonly used by its competitors, and new products introduced by the Company often utilize custom components available from only one source. When a component or product uses new technologies, initial capacity constraints may exist until the suppliers\u0027 yields have matured or their manufacturing capacities have increased. The continued availability of these components at acceptable prices, or at all, may be affected if suppliers decide to concentrate on the production of common components instead of components customized to meet the Company\u0027s requirements.\nThe Company has entered into agreements for the supply of many components; however, there can be no guarantee that the Company will be able to extend or renew these agreements on similar terms, or at all.\nResearch and Development\nBecause the industries in which the Company competes are characterized by rapid technological advances, the Company\u0027s ability to compete successfully depends heavily upon its ability to ensure a continual and timely flow of competitive products, services and technologies to the marketplace. The Company continues to develop new technologies to enhance existing products and services, and to expand the range of its offerings through research and development (\u0022R\u0026D\u0022), licensing of intellectual property and acquisition of third-party businesses and technology.\nIntellectual Property\nThe Company currently holds a broad collection of intellectual property rights relating to certain aspects of its hardware devices, accessories, software and services. This includes patents, designs, copyrights, trademarks and other forms of intellectual property rights in the U.S. and various foreign countries. Although the Company believes the ownership of such intellectual property rights is an important factor in differentiating its business and that its success does depend in part on such ownership, the Company relies primarily on the innovative skills, technical competence and marketing abilities of its personnel.\nThe Company regularly files patent, design, copyright and trademark applications to protect innovations arising from its research, development, design and marketing, and is currently pursuing thousands of applications around the world. Over time, the Company has accumulated a large portfolio of issued and registered intellectual property rights around the world. No single intellectual property right is solely responsible for protecting the Company\u0027s products and services. The Company believes the duration of its intellectual property rights is adequate relative to the expected lives of its products and services.\nIn addition to Company-owned intellectual property, many of the Company\u0027s products and services are designed to include intellectual property owned by third parties. It may be necessary in the future to seek or renew licenses relating to various aspects of the Company\u0027s products, processes and services. While the Company has generally been able to obtain such licenses on commercially reasonable terms in the past, there is no guarantee that such licenses could be obtained in the future on reasonable terms or at all.\nApple Inc. | 2023 Form 10-K | 3\nBusiness Seasonality and Product Introductions\nThe Company has historically experienced higher net sales in its first quarter compared to other quarters in its fiscal year due in part to seasonal holiday demand. Additionally, new product and service introductions can significantly impact net sales, cost of sales and operating expenses. The timing of product introductions can also impact the Company\u0027s net sales to its indirect distribution channels as these channels are filled with new inventory following a product launch, and channel inventory of an older product often declines as the launch of a newer product approaches. Net sales can also be affected when consumers and distributors anticipate a product introduction.\nHuman Capital\nThe Company believes it has a talented, motivated and dedicated team, and works to create an inclusive, safe and supportive environment for all of its team members. As of September 30, 2023, the Company had approximately 161,000 full-time equivalent employees.\nWorkplace Practices and Policies\nThe Company is an equal opportunity employer committed to inclusion and diversity and to providing a workplace free of harassment or discrimination.\nCompensation and Benefits\nThe Company believes that compensation should be competitive and equitable, and should enable employees to share in the Company\u0027s success. The Company recognizes its people are most likely to thrive when they have the resources to meet their needs and the time and support to succeed in their professional and personal lives. In support of this, the Company offers a wide variety of benefits for employees around the world and invests in tools and resources that are designed to support employees\u0027 individual growth and development.\nInclusion and Diversity\nThe Company is committed to its vision to build and sustain a more inclusive workforce that is representative of the communities it serves. The Company continues to work to increase diverse representation at every level, foster an inclusive culture, and support equitable pay and access to opportunity for all employees.\nEngagement\nThe Company believes that open and honest communication among team members, managers and leaders helps create an open, collaborative work environment where everyone can contribute, grow and succeed. Team members are encouraged to come to their managers with questions, feedback or concerns, and the Company conducts surveys that gauge employee sentiment in areas like career development, manager performance and inclusivity.\nHealth and Safety\nThe Company is committed to protecting its team members everywhere it operates. The Company identifies potential workplace risks in order to develop measures to mitigate possible hazards. The Company supports employees with general safety, security and crisis management training, and by putting specific programs in place for those working in potentially high-hazard environments. Additionally, the Company works to protect the safety and security of its team members, visitors and customers through its global security team.\nAvailable Information\nThe Company\u0027s Annual Reports on Form 10-K, Quarterly Reports on Form 10-Q, Current Reports on Form 8-K, and amendments to reports filed pursuant to Sections 13(a) and 15(d) of the Securities Exchange Act of 1934, as amended (the \u0022Exchange Act\u0022), are filed with the U.S. Securities and Exchange Commission (the \u0022SEC\u0022). Such reports and other information filed by the Company with the SEC are available free of charge at investor.apple.com/investor-relations/sec-filings/default.aspx when such reports are available on the SEC\u0027s website. The Company periodically provides certain information for investors on its corporate website, www.apple.com, and its investor relations website, investor.apple.com. This includes press releases and other information about financial performance, information on environmental, social and governance matters, and details related to the Company\u0027s annual meeting of shareholders. The information contained on the websites referenced in this Form 10-K is not incorporated by reference into this filing. Further, the Company\u0027s references to website URLs are intended to be inactive textual references only.\nApple Inc. | 2023 Form 10-K | 4",
              "ticker": "AAPL"
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>
    /// Live capture from 2026-12-17 for GET /stocks/filings/8-K/vX/disclosures. It replaces the
    /// published sample because the service no longer sends <c>count</c>.
    /// </summary>
    public const string ReferenceEightKDisclosures = """
        {
          "next_url": "https://api.massive.com/?cursor=fixture-capture",
          "request_id": "fixture-capture",
          "results": [
            {
              "accession_number": "0001140361-26-042798",
              "cik": "0000320193",
              "filing_date": "2026-11-09",
              "filing_url": "https://www.sec.gov/Archives/edgar/data/320193/0001140361-26-042798.txt",
              "primary_category": "capital_and_financing",
              "secondary_category": "debt_activity",
              "supporting_text": "On November 9, 2026, Apple Inc. (\u0022Apple\u0022) consummated the issuance and sale of $500,000,000 aggregate principal amount of its Floating Rate Notes due 2028, $750,000,000 aggregate principal amount of its Floating Rate Notes due 2029, $1,000,000,000 aggregate principal amount of its 4.650% Notes due 2028, $1,000,000,000 aggregate principal amount of its 4.750% Notes due 2029, $1,000,000,000 aggregate principal amount of its 4.900% Notes due 2031, $1,250,000,000 aggregate principal amount of its 5.100% Notes due 2033 and $2,000,000,000 aggregate principal amount of its 5.350% Notes due 2036.",
              "tertiary_category": "debt_issuance",
              "tickers": [
                "AAPL"
              ]
            },
            {
              "accession_number": "0001140361-26-042798",
              "cik": "0000320193",
              "filing_date": "2026-11-09",
              "filing_url": "https://www.sec.gov/Archives/edgar/data/320193/0001140361-26-042798.txt",
              "primary_category": "capital_and_financing",
              "secondary_category": "equity_activity",
              "supporting_text": "The issuance was consummated \u0022pursuant to an underwriting agreement (the \\\u0022Underwriting Agreement\\\u0022) dated November 5, 2026 among Apple and Goldman Sachs \u0026 Co. LLC, BofA Securities, Inc., Deutsche Bank Securities Inc. and J.P. Morgan Securities LLC, as representatives of the several underwriters named therein.\u0022",
              "tertiary_category": "underwriting_agreement",
              "tickers": [
                "AAPL"
              ]
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>
    /// Live capture from 2026-12-17 for GET /stocks/filings/8-K/vX/text. It replaces the published
    /// sample because the service no longer sends <c>count</c>.
    /// </summary>
    public const string ReferenceEightKText = """
        {
          "next_url": "https://api.massive.com/?cursor=fixture-capture",
          "request_id": "fixture-capture",
          "results": [
            {
              "accession_number": "0001140361-26-042798",
              "cik": "0000320193",
              "filing_date": "2026-11-09",
              "filing_url": "https://www.sec.gov/Archives/edgar/data/320193/0001140361-26-042798.txt",
              "form_type": "8-K",
              "items_text": "Item 8.01\nOther Events.\nOn November 9, 2026, Apple Inc. (\u0022Apple\u0022) consummated the issuance and sale of $500,000,000 aggregate principal amount of its Floating Rate Notes due 2028 (the \u00222028 Floating Rate Notes\u0022), $750,000,000 aggregate principal amount of its Floating Rate Notes due 2029 (the \u00222029 Floating Rate Notes\u0022), $1,000,000,000 aggregate principal amount of its 4.650% Notes due 2028 (the \u00222028 Fixed Rate Notes\u0022), $1,000,000,000 aggregate principal amount of its 4.750% Notes due 2029 (the \u00222029 Fixed Rate Notes\u0022), $1,000,000,000 aggregate principal amount of its 4.900% Notes due 2031 (the \u00222031 Fixed Rate Notes\u0022), $1,250,000,000 aggregate principal amount of its 5.100% Notes due 2033 (the \u00222033 Fixed Rate Notes\u0022) and $2,000,000,000 aggregate principal amount of its 5.350% Notes due 2036 (the \u00222036 Fixed Rate Notes\u0022 and, together with the 2028 Floating Rate Notes, the 2029 Floating Rate Notes, the 2028 Fixed Rate Notes, the 2029 Fixed Rate Notes, the 2031 Fixed Rate Notes and the 2033 Fixed Rate Notes, the \u0022Notes\u0022), pursuant to an underwriting agreement (the \u0022Underwriting Agreement\u0022) dated November 5, 2026 among Apple and Goldman Sachs \u0026 Co. LLC, BofA Securities, Inc., Deutsche Bank Securities Inc. and J.P. Morgan Securities LLC, as representatives of the several underwriters named therein.\nThe Notes are being issued pursuant to an indenture, dated as of November 1, 2024 (the \u0022Indenture\u0022), between Apple and The Bank of New York Mellon Trust Company, N.A., as trustee, together with the officer\u0027s certificate, dated November 9, 2026 (the \u0022Officer\u0027s Certificate\u0022), issued pursuant to the Indenture establishing the terms of each series of Notes.\nThe Notes are being issued pursuant to Apple\u0027s Registration Statement on Form S-3 filed with the Securities and Exchange Commission and dated November 1, 2024 (Reg. No. 333-282937) (the \u0022Registration Statement\u0022).\nInterest on the 2028 Floating Rate Notes and the 2029 Floating Rate Notes will be paid quarterly in arrears on February 9, May 9, August 9 and November 9 of each year, beginning on February 9, 2027. Interest on the 2028 Fixed Rate Notes, the 2029 Fixed Rate Notes, the 2031 Fixed Rate Notes, the 2033 Fixed Rate Notes, and the 2036 Fixed Rate Notes will be paid semi-annually in arrears on May 9 and November 9 of each year, beginning on May 9, 2027.\nThe 2028 Floating Rate Notes will mature on November 9, 2028. The 2029 Floating Rate Notes will mature on November 9, 2029. The 2028 Fixed Rate Notes will mature on November 9, 2028. The 2029 Fixed Rate Notes will mature on November 9, 2029. The 2031 Fixed Rate Notes will mature on November 9, 2031. The 2033 Fixed Rate Notes will mature on November 9, 2033. The 2036 Fixed Rate Notes will mature on November 9, 2036.\nThe Notes will be Apple\u0027s senior unsecured obligations and will rank equally with Apple\u0027s other unsecured and unsubordinated debt from time to time outstanding.\nThe foregoing description of the Notes and related agreements is qualified in its entirety by the terms of the Underwriting Agreement, the Indenture and the Officer\u0027s Certificate (including the forms of the Notes). Apple is furnishing the Underwriting Agreement and the Officer\u0027s Certificate (including the forms of the Notes) attached hereto as Exhibits 1.1 and 4.1 through 4.8, respectively, and they are incorporated herein by reference. The Indenture is filed as Exhibit 4.1 to the Registration Statement. An opinion regarding the legality of the Notes is filed as Exhibit 5.1, and is incorporated by reference into the Registration Statement; and a consent relating to the incorporation of such opinion is incorporated by reference into the Registration Statement and is filed as Exhibit 23.1 by reference to its inclusion within Exhibit 5.1.\nItem 9.01\nFinancial Statements and Exhibits.\n(d)Exhibits.\n| Exhibit               Number | Exhibit Description |\n| 1.1 | Underwriting Agreement, dated November 5, 2026, among Apple Inc. and Goldman Sachs \u0026 Co. LLC, BofA Securities, Inc., Deutsche Bank Securities Inc. and J.P. Morgan Securities LLC, as representatives of the several underwriters named therein |\n| 4.1 | Officer\u0027s Certificate of Apple Inc., dated November 9, 2026 |\n| 4.2 | Form of Global Note representing the 2028 Floating Rate Notes (included in Exhibit 4.1) |\n| 4.3 | Form of Global Note representing the 2029 Floating Rate Notes (included in Exhibit 4.1) |\n| 4.4 | Form of Global Note representing the 2028 Fixed Rate Notes (included in Exhibit 4.1) |\n| 4.5 | Form of Global Note representing the 2029 Fixed Rate Notes (included in Exhibit 4.1) |\n| 4.6 | Form of Global Note representing the 2031 Fixed Rate Notes (included in Exhibit 4.1) |\n| 4.7 | Form of Global Note representing the 2033 Fixed Rate Notes (included in Exhibit 4.1) |\n| 4.8 | Form of Global Note representing the 2036 Fixed Rate Notes (included in Exhibit 4.1) |\n| 5.1 | Opinion of Latham \u0026 Watkins LLP |\n| 23.1 | Consent of Latham \u0026 Watkins LLP (included in the opinion filed as Exhibit 5.1) |\n| 104 | Inline XBRL for the cover page of this Current Report on Form 8-K |",
              "ticker": "AAPL"
            },
            {
              "accession_number": "0000320193-26-000024",
              "cik": "0000320193",
              "filing_date": "2026-11-02",
              "filing_url": "https://www.sec.gov/Archives/edgar/data/320193/0000320193-26-000024.txt",
              "form_type": "8-K",
              "items_text": "Item 2.02    Results of Operations and Financial Condition.\nOn November 2, 2026, Apple Inc. (\u0022Apple\u0022) issued a press release regarding Apple\u0027s financial results for its fourth fiscal quarter ended September 26, 2026. A copy of Apple\u0027s press release is attached hereto as Exhibit 99.1.\nThe information contained in this Current Report shall not be deemed \u0022filed\u0022 for purposes of Section 18 of the Securities Exchange Act of 1934, as amended (the \u0022Exchange Act\u0022), or incorporated by reference in any filing under the Securities Act of 1933, as amended, or the Exchange Act, except as shall be expressly set forth by specific reference in such a filing.\nItem 9.01    Financial Statements and Exhibits.\n(d)Exhibits.\n| Exhibit Number | Exhibit Description |\n| 99.1 | Press release issued by Apple Inc. on November 2, 2026. |\n| 104 | Inline XBRL for the cover page of this Current Report on Form 8-K. |",
              "ticker": "AAPL"
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>
    /// The documented sample for GET /stocks/filings/vX/13-F. It carries a cursor of its own,
    /// the institutional filer's <c>filer_name</c>, and a null <c>put_call</c>.
    /// </summary>
    public const string ReferenceThirteenFHoldings = """
        {
          "next_url": "https://api.massive.com/stocks/filings/vX/13-F?cursor=eyJsaW1pd...",
          "request_id": "a3f8b2c1d4e5f6g7",
          "results": [
            {
              "accession_number": "0000950123-24-011775",
              "cusip": "023135106",
              "file_number": "028-04545",
              "filer_cik": "0001067983",
              "filer_name": "Berkshire Hathaway Inc",
              "filing_date": "2024-11-14",
              "filing_url": "https://www.sec.gov/Archives/edgar/data/1067983/0000950123-24-011775.txt",
              "film_number": "241461756",
              "form_type": "13F-HR",
              "investment_discretion": "DFND",
              "issuer_name": "AMAZON COM INC",
              "market_value": 1439212920,
              "other_managers": [
                "Buffett Warren E"
              ],
              "period": "2024-09-30",
              "put_call": null,
              "shares_or_principal_amount": 7724000,
              "shares_or_principal_type": "SH",
              "title_of_class": "COM",
              "voting_authority_none": 0,
              "voting_authority_shared": 0,
              "voting_authority_sole": 7724000
            },
            {
              "accession_number": "0000950123-24-011775",
              "cusip": "025816109",
              "file_number": "028-04545",
              "filer_cik": "0001067983",
              "filer_name": "Berkshire Hathaway Inc",
              "filing_date": "2024-11-14",
              "filing_url": "https://www.sec.gov/Archives/edgar/data/1067983/0000950123-24-011775.txt",
              "film_number": "241461756",
              "form_type": "13F-HR",
              "investment_discretion": "DFND",
              "issuer_name": "AMERICAN EXPRESS CO",
              "market_value": 311864270,
              "other_managers": [
                "Buffett Warren E"
              ],
              "period": "2024-09-30",
              "put_call": null,
              "shares_or_principal_amount": 1149942,
              "shares_or_principal_type": "SH",
              "title_of_class": "COM",
              "voting_authority_none": 0,
              "voting_authority_shared": 0,
              "voting_authority_sole": 1149942
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>
    /// Live capture from 2026-12-17 for GET /stocks/filings/vX/form-3. It replaces the published
    /// sample because the service omits <c>count</c>, <c>aff_10b5_one</c>, and
    /// <c>not_subject_to_section_16</c>. The Evaxion A/S records populate optional filing and
    /// ownership fields, with two footnotes on one row and both present and absent <c>shares_owned</c>.
    /// </summary>
    public const string ReferenceForm3Filings = """
        {
          "next_url": "https://api.massive.com/?cursor=fixture-capture",
          "request_id": "fixture-capture",
          "results": [
            {
              "accession_number": "0001104659-26-036225",
              "date_of_original_submission": "2026-03-18",
              "direct_or_indirect": "I",
              "exercise_date": "2018-01-01",
              "exercise_price": 0.1,
              "filing_date": "2026-03-27",
              "filing_url": "https://www.sec.gov/Archives/edgar/data/1828253/0001104659-26-036225.txt",
              "footnotes": [
                {
                  "description": "Vesting is 1/12 per month over 12 months from the initial exercise date indicated.",
                  "id": "F4"
                },
                {
                  "description": "Mr. Prego\u0027s father is a control person of this entity.",
                  "id": "F1"
                }
              ],
              "form_type": "3/A",
              "is_director": true,
              "is_officer": false,
              "is_other": false,
              "is_ten_percent_owner": false,
              "issuer_cik": "0001828253",
              "issuer_name": "Evaxion A/S",
              "nature_of_ownership": "Prego Fidaco Investment",
              "owner_cik": "0002124444",
              "owner_name": "Prego Roberto",
              "period_of_report": "2026-03-18",
              "remarks": "Exhibit List - Exhibit 24.1 Power of Attorney. This Form 3/A amends the Form 3 filed on March 18, 2026, which reported Mr. Prego\u0027s initial holdings using the Issuer\u0027s CIK number as an interim measure, pending receipt of Mr. Prego\u0027s new filer CIK codes. This Form 3/A has been filed using Mr. Prego\u0027s CIK codes and reflects him as the Reporting Owner, with no alteration to his beneficial ownership.",
              "security_title": "Warrants",
              "security_type": "derivative",
              "tickers": [
                "EVAX"
              ],
              "underlying_security_shares": 4356.0,
              "underlying_security_title": "Ordinary Shares"
            },
            {
              "accession_number": "0001104659-26-036226",
              "date_of_original_submission": "2026-03-18",
              "direct_or_indirect": "D",
              "exercise_date": "2025-01-31",
              "exercise_price": 0.059,
              "filing_date": "2026-03-27",
              "filing_url": "https://www.sec.gov/Archives/edgar/data/1828253/0001104659-26-036226.txt",
              "footnotes": [
                {
                  "description": "Warrants pursuant to public offering that closed 1/31/2025.",
                  "id": "F1"
                }
              ],
              "form_type": "3/A",
              "is_director": false,
              "is_officer": true,
              "is_other": false,
              "is_ten_percent_owner": false,
              "issuer_cik": "0001828253",
              "issuer_name": "Evaxion A/S",
              "officer_title": "Chief Financial Officer",
              "owner_cik": "0002124802",
              "owner_name": "Schmidt Thomas Frederik",
              "period_of_report": "2026-03-18",
              "remarks": "Exhibit List - Exhibit 24.1 Power of Attorney. This Form 3/A amends the Form 3 filed on March 18, 2026, which reported Mr. Schmidt\u0027s initial holdings using the Issuer\u0027s CIK number as an interim measure, pending receipt of Mr. Mr. Schmidt\u0027s new filer CIK codes. This Form 3/A has been filed using Mr. Schmidt\u0027s CIK codes and reflects him as the Reporting Owner, with no alteration to his beneficial ownership.",
              "security_title": "Warrants",
              "security_type": "derivative",
              "tickers": [
                "EVAX"
              ],
              "underlying_security_shares": 322850.0,
              "underlying_security_title": "Ordinary Shares"
            },
            {
              "accession_number": "0001104659-26-036228",
              "date_of_original_submission": "2026-03-18",
              "direct_or_indirect": "D",
              "exercise_date": "2024-01-01",
              "exercise_price": 0.4,
              "filing_date": "2026-03-27",
              "filing_url": "https://www.sec.gov/Archives/edgar/data/1828253/0001104659-26-036228.txt",
              "footnotes": [
                {
                  "description": "Vesting is 1/36 per month over 36 months from the initial exercise date indicated.",
                  "id": "F2"
                }
              ],
              "form_type": "3/A",
              "is_director": false,
              "is_officer": true,
              "is_other": false,
              "is_ten_percent_owner": false,
              "issuer_cik": "0001828253",
              "issuer_name": "Evaxion A/S",
              "officer_title": "Chief Scientific Officer",
              "owner_cik": "0002124546",
              "owner_name": "Rono Birgitte",
              "period_of_report": "2026-03-18",
              "remarks": "Exhibit List - Exhibit 24.1 Power of Attorney. This Form 3/A amends the Form 3 filed on March 18, 2026, which reported Ms. Rono\u0027s initial holdings using the Issuer\u0027s CIK number as an interim measure, pending receipt of Ms. Rono\u0027s new filer CIK codes. This Form 3/A has been filed using Ms. Rono\u0027s CIK codes and reflects her as the Reporting Owner, with no alteration to her beneficial ownership.",
              "security_title": "Warrants",
              "security_type": "derivative",
              "tickers": [
                "EVAX"
              ],
              "underlying_security_shares": 50000.0,
              "underlying_security_title": "Ordinary Shares"
            },
            {
              "accession_number": "0001104659-26-036228",
              "date_of_original_submission": "2026-03-18",
              "direct_or_indirect": "D",
              "exercise_date": "2018-01-01",
              "exercise_price": 0.1,
              "filing_date": "2026-03-27",
              "filing_url": "https://www.sec.gov/Archives/edgar/data/1828253/0001104659-26-036228.txt",
              "footnotes": [
                {
                  "description": "Vesting is 1/36 per month over 36 months from the initial exercise date indicated.",
                  "id": "F2"
                }
              ],
              "form_type": "3/A",
              "is_director": false,
              "is_officer": true,
              "is_other": false,
              "is_ten_percent_owner": false,
              "issuer_cik": "0001828253",
              "issuer_name": "Evaxion A/S",
              "officer_title": "Chief Scientific Officer",
              "owner_cik": "0002124546",
              "owner_name": "Rono Birgitte",
              "period_of_report": "2026-03-18",
              "remarks": "Exhibit List - Exhibit 24.1 Power of Attorney. This Form 3/A amends the Form 3 filed on March 18, 2026, which reported Ms. Rono\u0027s initial holdings using the Issuer\u0027s CIK number as an interim measure, pending receipt of Ms. Rono\u0027s new filer CIK codes. This Form 3/A has been filed using Ms. Rono\u0027s CIK codes and reflects her as the Reporting Owner, with no alteration to her beneficial ownership.",
              "security_title": "Warrants",
              "security_type": "derivative",
              "tickers": [
                "EVAX"
              ],
              "underlying_security_shares": 7092.0,
              "underlying_security_title": "Ordinary Shares"
            },
            {
              "accession_number": "0001104659-26-036228",
              "date_of_original_submission": "2026-03-18",
              "direct_or_indirect": "D",
              "exercise_date": "2023-01-01",
              "exercise_price": 0.75,
              "filing_date": "2026-03-27",
              "filing_url": "https://www.sec.gov/Archives/edgar/data/1828253/0001104659-26-036228.txt",
              "footnotes": [
                {
                  "description": "Vesting is 1/36 per month over 36 months from the initial exercise date indicated.",
                  "id": "F2"
                }
              ],
              "form_type": "3/A",
              "is_director": false,
              "is_officer": true,
              "is_other": false,
              "is_ten_percent_owner": false,
              "issuer_cik": "0001828253",
              "issuer_name": "Evaxion A/S",
              "officer_title": "Chief Scientific Officer",
              "owner_cik": "0002124546",
              "owner_name": "Rono Birgitte",
              "period_of_report": "2026-03-18",
              "remarks": "Exhibit List - Exhibit 24.1 Power of Attorney. This Form 3/A amends the Form 3 filed on March 18, 2026, which reported Ms. Rono\u0027s initial holdings using the Issuer\u0027s CIK number as an interim measure, pending receipt of Ms. Rono\u0027s new filer CIK codes. This Form 3/A has been filed using Ms. Rono\u0027s CIK codes and reflects her as the Reporting Owner, with no alteration to her beneficial ownership.",
              "security_title": "Warrants",
              "security_type": "derivative",
              "tickers": [
                "EVAX"
              ],
              "underlying_security_shares": 12500.0,
              "underlying_security_title": "Ordinary Shares"
            },
            {
              "accession_number": "0001104659-26-036225",
              "date_of_original_submission": "2026-03-18",
              "direct_or_indirect": "D",
              "filing_date": "2026-03-27",
              "filing_url": "https://www.sec.gov/Archives/edgar/data/1828253/0001104659-26-036225.txt",
              "form_type": "3/A",
              "is_director": true,
              "is_officer": false,
              "is_other": false,
              "is_ten_percent_owner": false,
              "issuer_cik": "0001828253",
              "issuer_name": "Evaxion A/S",
              "owner_cik": "0002124444",
              "owner_name": "Prego Roberto",
              "period_of_report": "2026-03-18",
              "remarks": "Exhibit List - Exhibit 24.1 Power of Attorney. This Form 3/A amends the Form 3 filed on March 18, 2026, which reported Mr. Prego\u0027s initial holdings using the Issuer\u0027s CIK number as an interim measure, pending receipt of Mr. Prego\u0027s new filer CIK codes. This Form 3/A has been filed using Mr. Prego\u0027s CIK codes and reflects him as the Reporting Owner, with no alteration to his beneficial ownership.",
              "security_title": "Ordinary Shares",
              "security_type": "non_derivative",
              "shares_owned": 494410.0,
              "tickers": [
                "EVAX"
              ]
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>The documented sample for GET /stocks/filings/vX/form-4. It carries a cursor of its own.</summary>
    public const string ReferenceForm4Filings = """
        {
          "next_url": "https://api.massive.com/stocks/filings/vX/form-4?cursor=eyJsaW1pd...",
          "request_id": "047c7035a86042b1925118e5f68d81b0",
          "results": [
            {
              "accession_number": "0002123147-26-000002",
              "aff_10b5_one": false,
              "date_of_original_submission": null,
              "deemed_execution_date": "2026-03-27",
              "direct_or_indirect": "D",
              "equity_swap_involved": false,
              "exercise_date": "2026-03-27",
              "exercise_price": 88.167,
              "expiration_date": "2026-03-27",
              "filing_date": "2026-03-30",
              "filing_url": "https://www.sec.gov/Archives/edgar/data/1469395/0002123147-26-000002.txt",
              "footnotes": [
                {
                  "description": "These shares were acquired at a price of 4955 argentine pesos per share. For reporting purposes, the exercise price has been converted to US dollars based on the exchange rate reported by Banco de la Nacion Argentina for the date of the acquisition, which was 1405 argentine pesos per US dollar. Then multiplied by 25, the Par value or rate of common shares to one ADR.",
                  "id": "F1"
                }
              ],
              "form_type": "4",
              "is_director": false,
              "is_officer": true,
              "is_other": false,
              "is_ten_percent_owner": false,
              "issuer_cik": "0001469395",
              "issuer_name": "Pampa Energy Inc.",
              "not_subject_to_section_16": false,
              "officer_title": "Chief Financial Officer",
              "owner_cik": "0002123147",
              "owner_name": "Zuberbuhler Adolfo Fernando",
              "period_of_report": "2026-03-27",
              "record_type": "transaction",
              "security_title": "Common Stock, $25 Par Value",
              "security_type": "derivative",
              "shares_owned_following_transaction": 2759,
              "tickers": [
                "PAM"
              ],
              "transaction_acquired_disposed": "A",
              "transaction_code": "A",
              "transaction_date": "2026-03-27",
              "transaction_price_per_share": 88.167,
              "transaction_shares": 12923,
              "transaction_timeliness": "O",
              "transaction_value": 1139382.141,
              "underlying_security_shares": 12923,
              "underlying_security_title": "PAMP"
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>The documented sample for GET /stocks/filings/vX/index. It carries a cursor of its own.</summary>
    public const string ReferenceFilingIndex = """
        {
          "next_url": "https://api.massive.com/stocks/filings/vX/index?cursor=eyJsaW1pd...",
          "request_id": "1daccfd9794e482e96d104dee6ed432b",
          "results": [
            {
              "accession_number": "0000320193-25-000079",
              "cik": "0000320193",
              "filing_date": "2025-10-31",
              "filing_url": "https://www.sec.gov/Archives/edgar/data/320193/0000320193-25-000079.txt",
              "form_type": "10-K",
              "issuer_name": "Apple Inc.",
              "ticker": "AAPL"
            },
            {
              "accession_number": "0000950170-25-010491",
              "cik": "0000789019",
              "filing_date": "2025-01-29",
              "filing_url": "https://www.sec.gov/Archives/edgar/data/789019/0000950170-25-010491.txt",
              "form_type": "10-Q",
              "issuer_name": "MICROSOFT CORP",
              "ticker": "MSFT"
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>The documented sample for GET /stocks/filings/vX/risk-factors. It carries no cursor.</summary>
    public const string ReferenceRiskFactors = """
        {
          "request_id": "c7856101f86c20d855b0ea1c5a6d6efa",
          "results": [
            {
              "cik": "0001005101",
              "filing_date": "2025-09-19",
              "primary_category": "financial_and_market",
              "secondary_category": "credit_and_liquidity",
              "supporting_text": "In addition to the net proceeds we received from our recent equity and debt financings, we may need to raise additional equity or debt financing to continue the development and marketing of our Fintech app, to fund ongoing operations, invest in acquisitions, and for working capital purposes. Our inability to raise such additional financing may limit our ability to continue the development of our Fintech app.",
              "tertiary_category": "access_to_capital_and_financing",
              "ticker": "MGLD"
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>The documented sample for GET /stocks/taxonomies/vX/disclosures. It carries no cursor.</summary>
    public const string ReferenceDisclosureTaxonomy = """
        {
          "request_id": "a1b2c3d4e5f6a7b8c9d0e1f2",
          "results": [
            {
              "description": "New CEO appointment with background, employment terms, and compensation.",
              "primary_category": "leadership_and_governance",
              "secondary_category": "executive_leadership",
              "taxonomy": "1.0",
              "tertiary_category": "ceo_appointment"
            },
            {
              "description": "Quarterly financial results including revenue, net income, EPS, and key operating metrics with management commentary.",
              "primary_category": "financial_results",
              "secondary_category": "earnings_and_performance",
              "taxonomy": "1.0",
              "tertiary_category": "quarterly_earnings"
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>
    /// The documented sample for GET /stocks/taxonomies/vX/risk-factors, with one departure from
    /// the published text: <c>"taxonomy": "1.0"</c> becomes the number <c>1.0</c>. The schema
    /// declares a required number, and the live wire sent one on 2026-09-03; the example's string
    /// would fail on the type the schema and the wire agree on (D-R12).
    /// </summary>
    public const string ReferenceRiskFactorTaxonomy = """
        {
          "request_id": "daac836f71724420b66011d55d88b30b",
          "results": [
            {
              "description": "Risk from inadequate performance management systems, unclear accountability structures, or ineffective measurement and incentive systems that could affect employee performance, goal achievement, and organizational effectiveness.",
              "primary_category": "Governance & Stakeholder",
              "secondary_category": "Organizational & Management",
              "taxonomy": 1.0,
              "tertiary_category": "Performance management and accountability"
            },
            {
              "description": "Risk from requirements to monitor, document, and report on compliance with privacy and data protection regulations including risks from compliance program effectiveness, record-keeping requirements, and breach notification obligations.",
              "primary_category": "Regulatory & Compliance",
              "secondary_category": "Data & Privacy",
              "taxonomy": 1.0,
              "tertiary_category": "Compliance monitoring and reporting"
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>
    /// The documented sample for GET /stocks/financials/v1/balance-sheets. It reports 30 of the 38
    /// declared line items, so the eight it omits are what proves absent is not zero.
    /// </summary>
    public const string ReferenceBalanceSheets = """
        {
          "request_id": "d9f86384d43845a4a3d7b79098fb08dd",
          "results": [
            {
              "accounts_payable": 50374000000,
              "accrued_and_other_current_liabilities": 62499000000,
              "accumulated_other_comprehensive_income": -6369000000,
              "cash_and_equivalents": 36269000000,
              "cik": "0000320193",
              "common_stock": 89806000000,
              "debt_current": 19268000000,
              "deferred_revenue_current": 8979000000,
              "filing_date": "2025-08-01",
              "fiscal_quarter": 3,
              "fiscal_year": 2025,
              "inventories": 5925000000,
              "long_term_debt_and_capital_lease_obligations": 82430000000,
              "other_assets": 160496000000,
              "other_current_assets": 14359000000,
              "other_equity": 0,
              "other_noncurrent_liabilities": 42115000000,
              "period_end": "2025-06-28",
              "property_plant_equipment_net": 48508000000,
              "receivables": 46835000000,
              "retained_earnings_deficit": -17607000000,
              "tickers": [
                "AAPL"
              ],
              "timeframe": "quarterly",
              "total_assets": 331495000000,
              "total_current_assets": 103388000000,
              "total_current_liabilities": 141120000000,
              "total_equity": 65830000000,
              "total_equity_attributable_to_parent": 65830000000,
              "total_liabilities": 265665000000,
              "total_liabilities_and_equity": 331495000000
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>The documented sample for GET /stocks/financials/v1/cash-flow-statements.</summary>
    public const string ReferenceCashFlowStatements = """
        {
          "request_id": "d6d389ca03a0450d93c4ecb13ff26dae",
          "results": [
            {
              "cash_from_operating_activities_continuing_operations": 27867000000,
              "change_in_cash_and_equivalents": 8107000000,
              "change_in_other_operating_assets_and_liabilities_net": -2034000000,
              "cik": "0000320193",
              "depreciation_depletion_and_amortization": 2830000000,
              "dividends": -3945000000,
              "filing_date": "2025-08-01",
              "fiscal_quarter": 3,
              "fiscal_year": 2025,
              "long_term_debt_issuances_repayments": -1192000000,
              "net_cash_from_financing_activities": -24833000000,
              "net_cash_from_financing_activities_continuing_operations": -24833000000,
              "net_cash_from_investing_activities": 5073000000,
              "net_cash_from_investing_activities_continuing_operations": 5073000000,
              "net_cash_from_operating_activities": 27867000000,
              "net_income": 23434000000,
              "other_financing_activities": -23599000000,
              "other_investing_activities": 8535000000,
              "other_operating_activities": 3637000000,
              "period_end": "2025-06-28",
              "purchase_of_property_plant_and_equipment": -3462000000,
              "short_term_debt_issuances_repayments": 3903000000,
              "tickers": [
                "AAPL"
              ],
              "timeframe": "quarterly"
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>The documented sample for GET /stocks/financials/v1/income-statements.</summary>
    public const string ReferenceIncomeStatements = """
        {
          "request_id": "5b3cc7c674b34fdd89034b74500bfab5",
          "results": [
            {
              "basic_earnings_per_share": 1.57,
              "basic_shares_outstanding": 14902886000,
              "cik": "0000320193",
              "consolidated_net_income_loss": 23434000000,
              "cost_of_revenue": 50318000000,
              "diluted_earnings_per_share": 1.57,
              "diluted_shares_outstanding": 14948179000,
              "ebitda": 31032000000,
              "filing_date": "2025-08-01",
              "fiscal_quarter": 3,
              "fiscal_year": 2025,
              "gross_profit": 43718000000,
              "income_before_income_taxes": 28031000000,
              "income_taxes": 4597000000,
              "net_income_loss_attributable_common_shareholders": 23434000000,
              "operating_income": 28202000000,
              "other_income_expense": -171000000,
              "other_operating_expenses": 0,
              "period_end": "2025-06-28",
              "research_development": 8866000000,
              "revenue": 94036000000,
              "selling_general_administrative": 6650000000,
              "tickers": [
                "AAPL"
              ],
              "timeframe": "quarterly",
              "total_operating_expenses": 15516000000,
              "total_other_income_expense": -171000000
            }
          ],
          "status": "OK"
        }
        """;

    /// <summary>The documented sample for GET /stocks/financials/v1/ratios.</summary>
    public const string ReferenceRatios = """
        {
          "count": 1,
          "request_id": "8f5374516fec4a819070e53609f47fab",
          "results": [
            {
              "average_volume": 47500000,
              "cash": 0.19,
              "cik": "320193",
              "current": 0.68,
              "date": "2024-09-19",
              "debt_to_equity": 1.52,
              "dividend_yield": 0.0044,
              "earnings_per_share": 6.57,
              "enterprise_value": 3555509835190,
              "ev_to_ebitda": 26.98,
              "ev_to_sales": 9.22,
              "free_cash_flow": 104339000000,
              "market_cap": 3479770835190,
              "price": 228.87,
              "price_to_book": 52.16,
              "price_to_cash_flow": 30.78,
              "price_to_earnings": 34.84,
              "price_to_free_cash_flow": 33.35,
              "price_to_sales": 9.02,
              "quick": 0.63,
              "return_on_assets": 0.3075,
              "return_on_equity": 1.5284,
              "ticker": "AAPL"
            }
          ],
          "status": "OK"
        }
        """;
}
