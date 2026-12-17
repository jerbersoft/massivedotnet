using System.Text.Json.Serialization;
using NodaTime;

namespace MassiveDotNet.Rest.Models;

/// <summary>Hand-written members of <see cref="UniversalSnapshotMinute"/>, alongside the generated wire properties.</summary>
public readonly partial record struct UniversalSnapshotMinute
{
    /// <summary>
    /// The moment the minute aggregate was last updated, converted from <see cref="UpdatedNanoseconds"/>,
    /// or <see langword="null"/> when the service sent none.
    /// </summary>
    [JsonIgnore]
    public Instant? Updated => UpdatedNanoseconds is { } nanoseconds ? Epoch.FromNanoseconds(nanoseconds) : null;
}
