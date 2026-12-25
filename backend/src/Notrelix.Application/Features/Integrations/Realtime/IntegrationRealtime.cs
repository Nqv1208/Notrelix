using System.Text.Json;
using Notrelix.Application.Common.Realtime.Gateway;
using Notrelix.Application.Events.Integrations;

namespace Notrelix.Application.Features.Integrations.Realtime;

/// <summary>
/// "The integrations of this workspace changed" as a realtime frame (UC-INT-K04). Only an Owner or Admin may read
/// integrations, so the frame goes to the per-user stream of each of them and never to the Workspace stream, which every
/// member and guest receives. It has no payload: the page reads again over REST, where the permission is checked again.
/// </summary>
public static class IntegrationRealtime
{
    public const string ChangedEvent = "integration.changed";
    public const string PayloadContract = "integration.changed.v1";

    private static readonly JsonElement EmptyPayload = JsonSerializer.SerializeToElement(new { });

    public static RealtimeResourceChangedV1 Frame(IntegrationConnectionChangedV1 fact, Guid workspaceId, Guid administratorId)
    {
        var scope = new RealtimeScope(RealtimeScopeKind.User, administratorId);
        return new RealtimeResourceChangedV1(
            Guid.CreateVersion7(),
            fact.AccountId,
            workspaceId,
            null,
            fact.CorrelationId,
            fact.EventId,
            fact.OccurredAt,
            scope.Topic.Namespace,
            scope.Topic.ResourceKind,
            administratorId,
            scope.StreamKey,
            RealtimeStreamClock.Next(fact.OccurredAt),
            ChangedEvent,
            PayloadContract,
            EmptyPayload);
    }
}
