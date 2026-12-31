using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Connections;
using Notrelix.Application.Features.WorkManagement.Public.IssueMirror;

namespace Notrelix.Application.Features.Integrations.Repositories.Commands.StartRepositoryImport;

public record StartRepositoryImportCommand(Guid WorkspaceId, Guid RepositoryId)
    : ICommand<Result<RepositoryLinkDto>>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageIntegrations;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId);
}

/// <summary>UC-WM-B32: asks the worker to import the issues of a repository that syncs with a board.</summary>
public sealed class StartRepositoryImportCommandHandler(
    IIntegrationDbContext context,
    IWorkIssueMirror mirror,
    ICurrentRequestContext requestContext,
    IDateTimeProvider clock,
    IAuditService audit) : IRequestHandler<StartRepositoryImportCommand, Result<RepositoryLinkDto>>
{
    public async Task<Result<RepositoryLinkDto>> Handle(StartRepositoryImportCommand request, CancellationToken cancellationToken)
    {
        var actorId = requestContext.UserId;
        var link = await context.RepositoryLinks.FirstOrDefaultAsync(
            l => l.Id == request.RepositoryId && l.WorkspaceId == request.WorkspaceId && l.DeletedAt == null, cancellationToken);
        if (link is null) return Fail("integrations.repository.not-found", "That repository is not linked.");
        if (link.BoardId is not { } boardId)
            return Fail("integrations.repository.no-board", "Choose the board that syncs this repository first.");
        var connection = await context.IntegrationConnections.AsNoTracking().FirstOrDefaultAsync(c =>
            c.Id == link.ConnectionId && c.WorkspaceId == request.WorkspaceId && c.DeletedAt == null, cancellationToken);
        if (connection?.Status is not (IntegrationConnectionStatus.Active or IntegrationConnectionStatus.Error))
            return Fail("integrations.repository.connection-not-usable", "The GitHub connection is not active.");
        // The issues are read with the connector's token and created with their rights.
        if (connection.CreatedBy != actorId)
            return Fail("integrations.repository.not-connector", "Only the person who connected GitHub can import its issues.");
        var actor = new MirrorActor(requestContext.RequireAccountId(), request.WorkspaceId, actorId);
        if (!await mirror.MayCreateAsync(actor, boardId, cancellationToken))
            return Fail("integrations.repository.board-forbidden", "You cannot add items to that board.");

        link.StartImport(actorId, clock.UtcNow);
        await IntegrationConnectionAudit.RecordAsync(
            audit, request.WorkspaceId, actorId, connection, "IntegrationIssueImportStarted", cancellationToken,
            new { repository = link.Repository, boardId });
        return Result<RepositoryLinkDto>.Success(RepositoryLinkMapper.ToDto(link, true));
    }

    private static Result<RepositoryLinkDto> Fail(string code, string message)
        => Result<RepositoryLinkDto>.Failure(new ApplicationError(code, message, ApplicationErrorType.BusinessRule));
}
