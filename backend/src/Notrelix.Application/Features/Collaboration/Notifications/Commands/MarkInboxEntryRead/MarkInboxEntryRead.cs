using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Collaboration.Public.Notifications;
using Notrelix.Application.Features.Workspaces.Public.Lifecycle;
using Notrelix.Application.Features.Collaboration.Notifications.Realtime;

namespace Notrelix.Application.Features.Collaboration.Notifications.Commands.MarkInboxEntryRead;

/// <summary>
/// The caller marks one of their own notifications read. The subject is always the principal: a notification
/// that is not theirs, or already read, changes nothing and answers success, so the call is safe to repeat.
/// Any member of the Workspace may do it (<c>ViewWorkspace</c>).
/// </summary>
public record MarkInboxEntryReadCommand(Guid WorkspaceId, Guid NotificationId)
    : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission, IPersonalWorkspaceRequest
{
    PermissionAction IRequirePermission.Action => PermissionAction.ViewWorkspace;
    ResourceRef IRequirePermission.Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
}

public class MarkInboxEntryReadCommandHandler(
    INotificationInbox inbox,
    ICurrentRequestContext requestContext,
    IDateTimeProvider clock,
    IIntegrationEventCollector events) : IRequestHandler<MarkInboxEntryReadCommand, Result>
{
    public async Task<Result> Handle(MarkInboxEntryReadCommand request, CancellationToken cancellationToken)
    {
        var changed = await inbox.MarkReadAsync(
            request.WorkspaceId, requestContext.UserId, request.NotificationId, clock.UtcNow, cancellationToken);
        if (changed) InboxRealtime.Announce(events, requestContext.RequireAccountId(), request.WorkspaceId, requestContext.UserId, clock.UtcNow);
        return Result.Success();
    }
}

public class MarkInboxEntryReadCommandValidator : AbstractValidator<MarkInboxEntryReadCommand>
{
    public MarkInboxEntryReadCommandValidator()
    {
        RuleFor(x => x.WorkspaceId).NotEmpty();
        RuleFor(x => x.NotificationId).NotEmpty();
    }
}
