namespace Notrelix.Infrastructure.Messaging;

/// <summary>
/// PF-08 explicit ordering declaration for a production message consumer.
///
/// Every <c>MassTransit.IConsumer&lt;T&gt;</c> in this assembly MUST carry this
/// attribute or <see cref="OrderedDeliveryAttribute"/> (enforced by an Architecture test), so a new
/// consumer cannot skip the ordering decision. This one states that no business or mechanism invariant of the
/// consumer depends on the delivery order of its messages, and why.
///
/// It is NOT a transport setting. A consumer whose outcome does depend on the order of one stream's events declares
/// <see cref="OrderedDeliveryAttribute"/> instead (never both); <see cref="OrderedDeliveryConsumeFilter{T}"/> then applies
/// that stream in version order. The older <c>Platform.ConsumerHost</c>, <c>OrderingEnforcer</c> and <c>PoisonDetector</c>
/// are not in the production graph.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public sealed class OrderingNotApplicableAttribute : Attribute
{
    public OrderingNotApplicableAttribute(string reason)
    {
        Reason = reason;
    }

    /// <summary>One-line justification of why delivery order cannot change the outcome.</summary>
    public string Reason { get; }
}

/// <summary>Shared justifications for consumers that share the same basis.</summary>
internal static class OrderingReasons
{
    public const string LogOnly =
        "Log-only consumer: it logs the fact only and has no state effect, so delivery order cannot change any outcome; re-declare when a real effect is added.";
}
