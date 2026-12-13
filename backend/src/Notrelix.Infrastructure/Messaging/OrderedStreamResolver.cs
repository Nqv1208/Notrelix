using System.Collections.Concurrent;
using System.Reflection;

namespace Notrelix.Infrastructure.Messaging;

/// <summary>Reads the ordered stream of an integration event from its <see cref="OrderedStreamAttribute"/>.</summary>
public static class OrderedStreamResolver
{
    public const string StreamKeyHeader = "Notrelix-Stream-Key";
    public const string StreamVersionHeader = "Notrelix-Stream-Version";

    private static readonly ConcurrentDictionary<Type, (string AggregateType, PropertyInfo Id)?> Cache = new();

    /// <summary>False when the event is not on an ordered stream or lacks the account and workspace scope the sequence is bound to.</summary>
    public static bool TryResolve(IIntegrationEvent integrationEvent, out string aggregateType, out Guid aggregateId)
    {
        aggregateType = string.Empty;
        aggregateId = Guid.Empty;
        if (integrationEvent.AccountId is null || integrationEvent.WorkspaceId is null)
            return false;

        var declared = Cache.GetOrAdd(integrationEvent.GetType(), type =>
        {
            var attribute = type.GetCustomAttribute<OrderedStreamAttribute>(inherit: false);
            if (attribute is null)
                return null;
            var property = type.GetProperty(attribute.AggregateIdProperty, typeof(Guid))
                ?? throw new InvalidOperationException(
                    $"{type.Name} declares an ordered stream on '{attribute.AggregateIdProperty}', which is not a Guid property.");
            return (attribute.AggregateType, property);
        });
        if (declared is null)
            return false;

        aggregateType = declared.Value.AggregateType;
        aggregateId = (Guid)declared.Value.Id.GetValue(integrationEvent)!;
        return aggregateId != Guid.Empty;
    }

    public static string StreamKey(string aggregateType, Guid aggregateId) => $"{aggregateType}:{aggregateId:N}";
}
