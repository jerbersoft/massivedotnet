using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using MassiveDotNet.Http;
using MassiveDotNet.Rest.Models;
using MassiveDotNet.Serialization;
using NodaTime;
using Xunit;

namespace MassiveDotNet.Rest.Tests;

public sealed class ClassModelDoubleJsonTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly LocalDate TradingDate = new(2023, 1, 9);
    private static readonly JsonSerializerOptions BuiltInDoubleOptions = new()
    {
        Converters = { new LocalDateJsonConverter() },
    };

    // The context is internal. Enumerating its generated metadata properties keeps the guard
    // independent of the current list of models and also covers classes nested in an envelope.
    private static JsonSerializerContext RestContext =>
        (JsonSerializerContext)typeof(MassiveRestClient).Assembly
            .GetType("MassiveDotNet.Rest.Serialization.MassiveRestJsonContext", throwOnError: true)!
            .GetProperty("Default")!.GetValue(null)!;

    [Theory]
    [InlineData("close", "1e309")]
    [InlineData("close", "-1e309")]
    [InlineData("preMarket", "1e309")]
    [InlineData("preMarket", "-1e309")]
    public async Task RejectsOverflowInClassPrices(string property, string token)
    {
        string body = OpenCloseBody($"\"{property}\":{token}");
        JsonException error = await RejectsAsync(() => ReadDailyOpenCloseAsync(body));

        Assert.Contains($"({token}) does not fit a double.", error.Message, StringComparison.Ordinal);
        Assert.Equal($"$.{property}", error.Path);
    }

    [Theory]
    [InlineData("1e-400", "1e-400", 0d, 0d)]
    [InlineData("325.12", "null", 325.12d, null)]
    public async Task ReadsFiniteAndNullableClassPrices(string close, string preMarket, double expectedClose, double? expectedPreMarket)
    {
        DailyOpenClose daily = await ReadDailyOpenCloseAsync(OpenCloseBody($"\"close\":{close},\"preMarket\":{preMarket}"));

        Assert.Equal(expectedClose, daily.Close);
        Assert.Equal(expectedPreMarket, daily.PreMarket);
    }

    [Theory]
    [InlineData("1e309", null)]
    [InlineData("-1e309", null)]
    [InlineData("1e-400", 0d)]
    [InlineData("325.12", 325.12d)]
    public async Task ClassAndStructPricesHaveTheSameContract(string token, double? expected)
    {
        string classBody = OpenCloseBody($"\"close\":{token}");
        string structBody = $$"""{"status":"OK","results":[{"c":{{token}}}]}""";

        if (expected is null)
        {
            await RejectsAsync(() => ReadAggregateAsync(structBody));
            await RejectsAsync(() => ReadDailyOpenCloseAsync(classBody));
            return;
        }

        Assert.Equal(expected.Value, (await ReadAggregateAsync(structBody)).Close);
        Assert.Equal(expected.Value, (await ReadDailyOpenCloseAsync(classBody)).Close);
    }

    [Theory]
    [InlineData("close")]
    [InlineData("preMarket")]
    public async Task RejectsAQuotedNumberInAClassPriceWithoutEchoingIt(string property)
    {
        string body = OpenCloseBody($"\"{property}\":\"325.12\"");
        JsonException error = await RejectsAsync(() => ReadDailyOpenCloseAsync(body));

        Assert.Equal($"$.{property}", error.Path);
        Assert.DoesNotContain("325.12", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryClassDoublePropertyUsesTheFiniteConverter()
    {
        JsonSerializerContext context = RestContext;
        var properties = (from metadata in context.GetType().GetProperties()
                          where typeof(JsonTypeInfo).IsAssignableFrom(metadata.PropertyType)
                          let model = (JsonTypeInfo)metadata.GetValue(context)!
                          where model.Type.IsClass && model.Kind == JsonTypeInfoKind.Object
                          from property in model.Properties
                          where property.Get is not null || property.Set is not null
                          where property.PropertyType == typeof(double) || property.PropertyType == typeof(double?)
                          select (model, property)).ToArray();

        Assert.Contains(properties, entry => entry.property.PropertyType == typeof(double));
        Assert.Contains(properties, entry => entry.property.PropertyType == typeof(double?));
        Assert.IsType<FiniteDoubleJsonConverter>(context.GetTypeInfo(typeof(double))!.Converter);
        Assert.DoesNotContain(context.Options.Converters, converter => converter.CanConvert(typeof(double?)));

        foreach ((JsonTypeInfo model, JsonPropertyInfo property) in properties)
        {
            Assert.Null(property.CustomConverter);

            // STJ exposes the nullable wrapper as a converter but keeps its inner converter
            // private. Read through each model's metadata to check which converter is reached.
            string json = $$"""{{{JsonSerializer.Serialize(property.Name)}}:1e309}""";
            Exception? error = Record.Exception(() => JsonSerializer.Deserialize(json, model));

            Assert.True(error is JsonException &&
                error.Message.Contains("(1e309) does not fit a double.", StringComparison.Ordinal),
                $"{model.Type.Name}.{property.Name} did not report numeric overflow: {error?.Message}");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WritesClassPricesByteForByteLikeTheBuiltInConverter(bool useEdgeValues)
    {
        DailyOpenClose model = await ReadDailyOpenCloseAsync(Fixtures.StocksOpenClose);

        if (useEdgeValues)
        {
            model = model with
            {
                Open = double.MaxValue,
                High = double.Epsilon,
                Close = -0.0,
                PreMarket = -1e100,
                AfterHours = null,
            };
        }

        JsonTypeInfo metadata = RestContext.GetTypeInfo(typeof(DailyOpenClose))!;
        Assert.Equal(JsonSerializer.SerializeToUtf8Bytes(model, BuiltInDoubleOptions),
            JsonSerializer.SerializeToUtf8Bytes(model, metadata));
    }

    private static string OpenCloseBody(string prices) =>
        $$"""{"symbol":"AAPL","status":"OK","from":"2023-01-09",{{prices}}}""";

    private static Task<DailyOpenClose> ReadDailyOpenCloseAsync(string body) =>
        ReadAsync(body, client => client.Stocks.GetDailyOpenCloseAsync("AAPL", TradingDate, cancellationToken: Ct));

    private static async Task<Agg> ReadAggregateAsync(string body)
    {
        MassivePage<Agg> page = await ReadAsync(body, client => client.Stocks.ListAggregatesAsync(
            "AAPL", 1, AggregateTimespan.Day, TradingDate, TradingDate, cancellationToken: Ct));

        return Assert.Single(page.Results);
    }

    private static async Task<T> ReadAsync<T>(string body, Func<MassiveRestClient, Task<T>> send)
    {
        using HttpClient httpClient = new(new StubHandler(body)) { BaseAddress = MassiveEndpoints.Production };
        using MassiveHttpTransport transport = new(httpClient);
        using MassiveRestClient client = new(transport);

        return await send(client);
    }

    private static async Task<JsonException> RejectsAsync(Func<Task> read)
    {
        MassiveApiException thrown = await Assert.ThrowsAsync<MassiveApiException>(read);
        return Assert.IsAssignableFrom<JsonException>(thrown.InnerException);
    }
}
