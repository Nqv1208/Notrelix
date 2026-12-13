namespace Notrelix.Infrastructure.Messaging.Options;

/// <summary>Bounds of ordered consumer delivery. Bound from <see cref="SectionName"/>.</summary>
public sealed class OrderedDeliveryOptions
{
    public const string SectionName = "Messaging:OrderedDelivery";

    /// <summary>
    /// How long an early event may wait for its predecessor. After that the parked event is dead-lettered with reason
    /// <c>GapTimeout</c> and the stream's cursor stays where it is, so a late predecessor is still applied in order.
    /// </summary>
    public int GapTimeoutSeconds { get; init; } = 300;

    /// <summary>
    /// How many events one consumer may park per stream. The event beyond the cap is dead-lettered at once with reason
    /// <c>ParkedCapExceeded</c>, so a stream that is far ahead of its cursor cannot grow the store without bound.
    /// </summary>
    public int MaxParkedPerStream { get; init; } = 64;

    /// <summary>Time between sweeps for expired parked events.</summary>
    public int SweepIntervalSeconds { get; init; } = 30;
}
