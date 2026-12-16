using NodaTime;

namespace MassiveDotNet.WebSocket.Events;

/// <summary>One streamed stock fair market value update for the <c>FMV</c> topic.</summary>
/// <remarks>
/// Available only on Business plans, served on <see cref="MassiveFeeds.Business"/>.
/// <para>
/// The timestamp is in Unix nanoseconds. This unit was observed on the live wire on 2026-11-19
/// and again on 2026-12-16, when a frame captured from <c>wss://business.massive.com/stocks</c>
/// carried <c>1797459481572318743</c>. The published sample carries thirteen digits.
/// A live test pins the unit by checking the event's UTC year.
/// </para>
/// </remarks>
public readonly record struct StockFairMarketValue
{
    /// <summary>The ticker symbol, interned across events.</summary>
    public required string Ticker { get; init; }

    /// <summary>The fair market value of the stock.</summary>
    public double Value { get; init; }

    /// <summary>The raw event timestamp, in Unix nanoseconds.</summary>
    public long TimestampNanoseconds { get; init; }

    /// <summary>When the fair market value update was published.</summary>
    public Instant Timestamp => Epoch.FromNanoseconds(TimestampNanoseconds);
}
