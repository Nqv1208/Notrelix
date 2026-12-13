using System.Security.Cryptography;
using System.Text;
using Notrelix.Application.Events.Integrations;

namespace Notrelix.Application.Features.Integrations.Calendar.Processing;

/// <summary>
/// Builds the product-neutral fact for a calendar change (UC-INT-H03). The event id is derived from the integration, the provider
/// event and what changed, so the same change reaches the outbox under the same identity and is published once.
/// </summary>
internal static class CalendarFacts
{
    public const string ChangedKind = "changed";
    public const string DeletedKind = "deleted";

    public static CalendarEventChangedV1 Changed(
        CalendarIntegration integration, string externalEventId, ResourceRef target, string? title, DateTime? dueDate,
        CalendarSyncFingerprint fingerprint, DateTimeOffset at, Guid correlationId)
        => new(
            Derive(integration.Id, externalEventId, ChangedKind + ":" + fingerprint.Value),
            integration.Id, externalEventId, target.Kind.Value, target.ResourceId, ChangedKind, title, dueDate,
            integration.AccountId, integration.WorkspaceId, at, correlationId, ActorUserId: integration.CreatedBy);

    public static CalendarEventChangedV1 Deleted(
        CalendarIntegration integration, string externalEventId, ResourceRef target, DateTimeOffset at, Guid correlationId)
        => new(
            Derive(integration.Id, externalEventId, DeletedKind),
            integration.Id, externalEventId, target.Kind.Value, target.ResourceId, DeletedKind, null, null,
            integration.AccountId, integration.WorkspaceId, at, correlationId, ActorUserId: integration.CreatedBy);

    private static Guid Derive(Guid integrationId, string externalEventId, string what)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"calendar-fact:{integrationId:N}:{externalEventId}:{what}"));
        return new Guid(bytes.AsSpan(0, 16));
    }
}
