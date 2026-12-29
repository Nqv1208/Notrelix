namespace Notrelix.Infrastructure.Messaging;

/// <summary>
/// PF-08 ordering declaration for a consumer whose outcome depends on the order of the events of one stream (the opposite of
/// <see cref="OrderingNotApplicableAttribute"/>; a consumer carries exactly one of the two). The consumer's registry entry must
/// set <c>OrderingRequired</c>, and its events must carry <c>OrderedStreamAttribute</c>.
/// </summary>
/// <remarks>
/// <see cref="OrderedDeliveryConsumeFilter{T}"/> then applies the events of a stream strictly in version order: a duplicate is
/// dropped, an event that arrives before its predecessor is parked and sent back to this endpoint when the gap closes, and a
/// gap that stays open past the gap timeout dead-letters the parked events with a reason.
/// </remarks>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public sealed class OrderedDeliveryAttribute : Attribute
{
    public OrderedDeliveryAttribute(string reason)
    {
        Reason = reason;
    }

    /// <summary>One-line statement of which outcome depends on the order.</summary>
    public string Reason { get; }
}
