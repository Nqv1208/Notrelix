namespace Notrelix.Application.Common.Events;

/// <summary>
/// Puts an integration event on the ordered stream of its aggregate: the outbox gives it the next contiguous version of that
/// stream in the producing transaction, and a consumer that declares ordered delivery receives the stream in version order.
/// The stream is the aggregate id (<c>{AggregateType}:{id:N}</c>), so every event type of the aggregate that carries this
/// attribute shares one sequence; an ordered consumer must handle all of them or it sees gaps that are not real.
/// The event must carry account and workspace scope; without them it is published unordered.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class OrderedStreamAttribute : Attribute
{
    public OrderedStreamAttribute(string aggregateType, string aggregateIdProperty)
    {
        AggregateType = aggregateType;
        AggregateIdProperty = aggregateIdProperty;
    }

    public string AggregateType { get; }

    /// <summary>Name of the <see cref="Guid"/> property of the event that holds the aggregate id.</summary>
    public string AggregateIdProperty { get; }
}
