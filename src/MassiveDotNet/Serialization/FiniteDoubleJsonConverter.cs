using System.Text.Json;
using System.Text.Json.Serialization;

namespace MassiveDotNet.Serialization;

/// <summary>
/// Reads a finite JSON number as a <see cref="double"/> and writes it in the standard JSON number format.
/// </summary>
/// <remarks>
/// The generated REST serialization context registers this converter for <see cref="double"/>
/// values and uses System.Text.Json's nullable wrapper for <c>double?</c> values. Reads share the
/// rule used by the struct model and streaming converters. A non-number token, a parse failure,
/// or overflow raises a <see cref="JsonException"/>. Underflow to zero is accepted. The converter
/// identifies its read method in errors, and System.Text.Json supplies the JSON path when available.
/// </remarks>
public sealed class FiniteDoubleJsonConverter : JsonConverter<double>
{
    /// <inheritdoc />
    public override double Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        JsonValueReader.ReadDouble(ref reader, nameof(FiniteDoubleJsonConverter), nameof(Read));

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, double value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteNumberValue(value);
    }
}
