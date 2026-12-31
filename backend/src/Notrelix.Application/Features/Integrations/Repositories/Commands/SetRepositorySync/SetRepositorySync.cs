using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Connections;
using Notrelix.Application.Features.WorkManagement.Public.IssueMirror;

namespace Notrelix.Application.Features.Integrations.Repositories.Commands.SetRepositorySync;

public record SetRepositorySyncCommand(Guid WorkspaceId, Guid RepositoryId, Guid? BoardId)
    : ICommand<Result<RepositoryLinkDto>>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageIntegrations;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId);
}

public sealed class SetRepositorySyncCommandHandler(
    IIntegrationDbContext context,
    IWorkIssueMirror mirror,
    ICurrentRequestContext requestContext,
    IDateTimeProvider clock,
    IAuditService audit) : IRequestHandler<SetRepositorySyncCommand, Result<RepositoryLinkDto>>
{
    public async Task<Result<RepositoryLinkDto>> Handle(SetRepositorySyncCommand request, CancellationToken cancellationToken)
    {
        var actorId = requestContext.UserId;
        var link = await context.RepositoryLinks.FirstOrDefaultAsync(
            l => l.Id == request.RepositoryId && l.WorkspaceId == request.WorkspaceId && l.DeletedAt == null, cancellationToken);
        if (link is null) return Fail("integrations.repository.not-found", "That repository is not linked.");
        var connection = await context.IntegrationConnections.AsNoTracking().FirstOrDefaultAsync(c =>
            c.Id == link.ConnectionId && c.WorkspaceId == request.WorkspaceId && c.DeletedAt == null, cancellationToken);
        var live = connection?.Status is IntegrationConnectionStatus.Active or IntegrationConnectionStatus.Error;

        // Sync writes to GitHub with the connector's token and to the board with their rights, so only they turn it on.
        // Anyone who manages integrations may turn it off.
        if (request.BoardId is { } boardId)
        {
            if (!live) return Fail("integrations.repository.connection-not-usable", "The GitHub connection is not active.");
            if (connection!.CreatedBy != actorId)
                return Fail("integrations.repository.not-connector", "Only the person who connected GitHub can sync its issues.");
            var actor = new MirrorActor(requestContext.RequireAccountId(), request.WorkspaceId, actorId);
            if (!await mirror.MayCreateAsync(actor, boardId, cancellationToken))
                return Fail("integrations.repository.board-forbidden", "You cannot add items to that board.");
        }

        link.SyncWith(request.BoardId, actorId, clock.UtcNow);
        if (connection is not null)
        {
            await IntegrationConnectionAudit.RecordAsync(
                audit, request.WorkspaceId, actorId, connection,
                request.BoardId is null ? "IntegrationIssueSyncOff" : "IntegrationIssueSyncOn", cancellationToken,
                new { repository = link.Repository, boardId = request.BoardId });
        }

        return Result<RepositoryLinkDto>.Success(RepositoryLinkMapper.ToDto(link, live));
    }

    private static Result<RepositoryLinkDto> Fail(string code, string message)
        => Result<RepositoryLinkDto>.Failure(new ApplicationError(code, message, ApplicationErrorType.BusinessRule));
}
