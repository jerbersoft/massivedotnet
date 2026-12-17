using System.Text.Json.Serialization;
using NodaTime;

namespace MassiveDotNet.Rest.Models;

/// <summary>Hand-written members of <see cref="UnderlyingAsset"/>, alongside the generated wire properties.</summary>
public readonly partial record struct UnderlyingAsset
{
    /// <summary>
    /// The moment the underlying asset's data was last updated, converted from <see cref="UpdatedNanoseconds"/>,
    /// or <see langword="null"/> when the service sent none.
    /// </summary>
    [JsonIgnore]
    public Instant? Updated => UpdatedNanoseconds is { } nanoseconds ? Epoch.FromNanoseconds(nanoseconds) : null;
}
