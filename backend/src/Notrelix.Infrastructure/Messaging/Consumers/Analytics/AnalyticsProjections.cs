using System.Reflection;

namespace Notrelix.Infrastructure.Messaging.Consumers.Analytics;

/// <param name="Consumer">The receive endpoint, which is also the consumer name in <c>messaging.processed_events</c>.</param>
public sealed record AnalyticsProjectionFact(string MessageName, int Version, string Consumer);

/// <summary>
/// The Analytics projections and the facts each is fed by, read from the consumer types so the list cannot differ from
/// what is delivered. An architecture test fails when an Analytics consumer belongs to no projection.
/// </summary>
public sealed record AnalyticsProjection(string Name, IReadOnlyList<Type> Consumers)
{
    public static readonly AnalyticsProjection Placements = new("work-item-placements",
    [
        typeof(BoardItemCreatedPlacementConsumer),
        typeof(BoardItemMovedPlacementConsumer),
        typeof(BoardItemMovedToBoardPlacementConsumer),
        typeof(BoardItemArchivedPlacementConsumer),
        typeof(BoardItemUnarchivedPlacementConsumer),
        typeof(BoardItemDeletedPlacementConsumer),
        typeof(BoardItemRestoredPlacementConsumer),
    ]);

    public static readonly AnalyticsProjection DailyUsage = new("daily-usage",
    [
        typeof(BoardCreatedUsageConsumer),
        typeof(BoardItemCreatedUsageConsumer),
        typeof(PageCreatedUsageConsumer),
        typeof(CommentCreatedUsageConsumer),
        typeof(WorkspaceMemberAddedUsageConsumer),
        typeof(AttachmentAddedUsageConsumer),
    ]);

    public static readonly IReadOnlyList<AnalyticsProjection> All = [Placements, DailyUsage];

    public IReadOnlyList<AnalyticsProjectionFact> Facts { get; } = Consumers.Select(FactOf).ToList();

    private static AnalyticsProjectionFact FactOf(Type consumer)
    {
        var message = consumer.GetInterfaces()
            .Single(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IConsumer<>))
            .GetGenericArguments()[0];
        var name = message.GetCustomAttribute<EventNameAttribute>()
            ?? throw new InvalidOperationException($"{message.Name} has no event name.");
        return new AnalyticsProjectionFact(name.Name, name.Version, EndpointOf(consumer));
    }

    /// <summary>The endpoint MassTransit creates for a consumer that has no definition of its own (see MessagingRegistration).</summary>
    private static string EndpointOf(Type consumer) =>
        (string)typeof(IEndpointNameFormatter).GetMethod(nameof(IEndpointNameFormatter.Consumer))!
            .MakeGenericMethod(consumer)
            .Invoke(new KebabCaseEndpointNameFormatter("notrelix", false), null)!;
}
