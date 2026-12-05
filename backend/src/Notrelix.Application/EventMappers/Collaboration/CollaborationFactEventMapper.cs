using Notrelix.Application.Events.Collaboration;
using Notrelix.Domain.Collaboration.Attachments.Events;
using Notrelix.Domain.Collaboration.Reactions.Events;

namespace Notrelix.Application.EventMappers.Collaboration;

/// <summary>
/// UC-COL-D10: the comment, reaction and attachment facts other contexts (Automation, Integrations, Analytics)
/// consume, each a versioned Workspace-scoped event through the outbox. Created and mentioned comments keep
/// their own mapper (<see cref="CommentEventMapper"/>). A comment event raised before it carried its target
/// maps to nothing rather than to an event without a target.
/// </summary>
public sealed class CollaborationFactEventMapper : IIntegrationEventMapper
{
    public IReadOnlyList<IntegrationEventMapping> Map(IDomainEvent domainEvent)
    {
        IntegrationEvent? mapped = domainEvent switch
        {
            CommentUpdatedDomainEvent e0 => Map(e0),
            CommentResolvedDomainEvent e1 => Map(e1),
            CommentReopenedDomainEvent e2 => Map(e2),
            CommentDeletedDomainEvent e3 => Map(e3),
            ReactionCreatedDomainEvent e4 => Map(e4),
            ReactionRemovedDomainEvent e5 => Map(e5),
            AttachmentCreatedDomainEvent e6 => Map(e6),
            _ => null,
        };
        return mapped is null ? [] : [new IntegrationEventMapping(mapped)];
    }

    private static CommentUpdatedIntegrationEvent? Map(CommentUpdatedDomainEvent domainEvent)
    {
        if (domainEvent.Target is null) return null;
        return new CommentUpdatedIntegrationEvent(
            EventId: Guid.CreateVersion7(),
            AccountId: domainEvent.AccountId,
            WorkspaceId: domainEvent.WorkspaceId,
            CommentId: domainEvent.CommentId,
            TargetType: domainEvent.Target!.Kind.Value,
            TargetId: domainEvent.Target!.ResourceId,
            CorrelationId: domainEvent.EventId,
            ActorUserId: domainEvent.UpdatedBy,
            CausationId: null,
            OccurredAt: domainEvent.OccurredAt);
    }

    private static CommentResolvedIntegrationEvent? Map(CommentResolvedDomainEvent domainEvent)
    {
        if (domainEvent.Target is null) return null;
        return new CommentResolvedIntegrationEvent(
            EventId: Guid.CreateVersion7(),
            AccountId: domainEvent.AccountId,
            WorkspaceId: domainEvent.WorkspaceId,
            CommentId: domainEvent.CommentId,
            TargetType: domainEvent.Target!.Kind.Value,
            TargetId: domainEvent.Target!.ResourceId,
            CorrelationId: domainEvent.EventId,
            ActorUserId: domainEvent.ResolvedBy,
            CausationId: null,
            OccurredAt: domainEvent.OccurredAt);
    }

    private static CommentReopenedIntegrationEvent? Map(CommentReopenedDomainEvent domainEvent)
    {
        if (domainEvent.Target is null) return null;
        return new CommentReopenedIntegrationEvent(
            EventId: Guid.CreateVersion7(),
            AccountId: domainEvent.AccountId,
            WorkspaceId: domainEvent.WorkspaceId,
            CommentId: domainEvent.CommentId,
            TargetType: domainEvent.Target!.Kind.Value,
            TargetId: domainEvent.Target!.ResourceId,
            CorrelationId: domainEvent.EventId,
            ActorUserId: domainEvent.ReopenedBy,
            CausationId: null,
            OccurredAt: domainEvent.OccurredAt);
    }

    private static CommentDeletedIntegrationEvent? Map(CommentDeletedDomainEvent domainEvent)
    {
        if (domainEvent.Target is null) return null;
        return new CommentDeletedIntegrationEvent(
            EventId: Guid.CreateVersion7(),
            AccountId: domainEvent.AccountId,
            WorkspaceId: domainEvent.WorkspaceId,
            CommentId: domainEvent.CommentId,
            TargetType: domainEvent.Target!.Kind.Value,
            TargetId: domainEvent.Target!.ResourceId,
            CorrelationId: domainEvent.EventId,
            ActorUserId: domainEvent.DeletedBy,
            CausationId: null,
            OccurredAt: domainEvent.OccurredAt);
    }

    private static ReactionAddedIntegrationEvent? Map(ReactionCreatedDomainEvent domainEvent)
    {
        return new ReactionAddedIntegrationEvent(
            EventId: Guid.CreateVersion7(),
            AccountId: domainEvent.AccountId,
            WorkspaceId: domainEvent.WorkspaceId,
            ReactionId: domainEvent.ReactionId,
            TargetType: domainEvent.Target.Kind.Value,
            TargetId: domainEvent.Target.ResourceId,
            Emoji: domainEvent.Emoji.Code,
            CorrelationId: domainEvent.EventId,
            ActorUserId: domainEvent.UserId,
            CausationId: null,
            OccurredAt: domainEvent.OccurredAt);
    }

    private static ReactionRemovedIntegrationEvent? Map(ReactionRemovedDomainEvent domainEvent)
    {
        return new ReactionRemovedIntegrationEvent(
            EventId: Guid.CreateVersion7(),
            AccountId: domainEvent.AccountId,
            WorkspaceId: domainEvent.WorkspaceId,
            ReactionId: domainEvent.ReactionId,
            TargetType: domainEvent.Target.Kind.Value,
            TargetId: domainEvent.Target.ResourceId,
            Emoji: domainEvent.Emoji.Code,
            CorrelationId: domainEvent.EventId,
            ActorUserId: domainEvent.UserId,
            CausationId: null,
            OccurredAt: domainEvent.OccurredAt);
    }

    private static AttachmentAddedIntegrationEvent? Map(AttachmentCreatedDomainEvent domainEvent)
    {
        return new AttachmentAddedIntegrationEvent(
            EventId: Guid.CreateVersion7(),
            AccountId: domainEvent.AccountId,
            WorkspaceId: domainEvent.WorkspaceId,
            AttachmentId: domainEvent.AttachmentId,
            TargetType: domainEvent.Target.Kind.Value,
            TargetId: domainEvent.Target.ResourceId,
            CorrelationId: domainEvent.EventId,
            ActorUserId: domainEvent.CreatedBy,
            CausationId: null,
            OccurredAt: domainEvent.OccurredAt);
    }
}
