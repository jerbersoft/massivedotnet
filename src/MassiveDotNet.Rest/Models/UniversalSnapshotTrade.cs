using System.Text.Json.Serialization;
using NodaTime;

namespace MassiveDotNet.Rest.Models;

/// <summary>Hand-written members of <see cref="UniversalSnapshotTrade"/>, alongside the generated wire properties.</summary>
public readonly partial record struct UniversalSnapshotTrade
{
    /// <summary>
    /// The moment the trade was last updated, converted from <see cref="UpdatedNanoseconds"/>,
    /// or <see langword="null"/> when the service sent none.
    /// </summary>
    [JsonIgnore]
    public Instant? Updated => UpdatedNanoseconds is { } nanoseconds ? Epoch.FromNanoseconds(nanoseconds) : null;

    /// <summary>
    /// The moment the exchange generated the trade, converted from <see cref="ParticipantTimestampNanoseconds"/>,
    /// or <see langword="null"/> when the service sent none.
    /// </summary>
    [JsonIgnore]
    public Instant? ParticipantTimestamp =>
        ParticipantTimestampNanoseconds is { } nanoseconds ? Epoch.FromNanoseconds(nanoseconds) : null;

    /// <summary>
    /// The moment the SIP received the trade, converted from <see cref="SipTimestampNanoseconds"/>,
    /// or <see langword="null"/> when the service sent none.
    /// </summary>
    [JsonIgnore]
    public Instant? SipTimestamp =>
        SipTimestampNanoseconds is { } nanoseconds ? Epoch.FromNanoseconds(nanoseconds) : null;
}
