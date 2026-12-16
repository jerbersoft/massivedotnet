using System.Text.Json;
using System.Text.Json.Serialization;
using MassiveDotNet.WebSocket.Events;

namespace MassiveDotNet.WebSocket.Internal;

/// <summary>Reads a <see cref="StockFairMarketValue"/> straight off the reader's tokens.</summary>
/// <remarks>
/// Hand-written because there is no OpenAPI description for the streaming wire (D36).
/// Uses the shared <see cref="StreamEventWalk"/> to read fields and skip unknown properties.
/// </remarks>
internal sealed class StockFairMarketValueConverter(TickerPool tickers)
    : JsonConverter<StockFairMarketValue>
{
    private const string Model = nameof(StockFairMarketValue);

    public override StockFairMarketValue Read(
        ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        StreamEventWalk walk = new(ref reader, Model);

        string? ticker = null;
        double? value = null;
        long timestamp = 0;

        while (walk.NextProperty(ref reader))
        {
            if (reader.ValueTextEquals("sym"u8)) { ticker = walk.Ticker(ref reader, tickers, "sym"); }
            else if (reader.ValueTextEquals("fmv"u8))
            {
                double price = walk.Double(ref reader, "fmv");

                if (!double.IsFinite(price))
                {
                    throw new JsonException($"{Model} carried a non-finite 'fmv'.");
                }

                value = price;
            }
            else if (reader.ValueTextEquals("t"u8)) { timestamp = walk.Int64(ref reader, "t"); }
        }

        return new StockFairMarketValue
        {
            Ticker = ticker ?? throw new JsonException($"{Model} carried no 'sym'."),
            Value = value ?? throw new JsonException($"{Model} carried no 'fmv'."),
            TimestampNanoseconds = timestamp,
        };
    }

    public override void Write(
        Utf8JsonWriter writer, StockFairMarketValue value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteString("ev", "FMV");
        writer.WriteString("sym", value.Ticker);
        writer.WriteNumber("fmv", value.Value);
        writer.WriteNumber("t", value.TimestampNanoseconds);
        writer.WriteEndObject();
    }
}
