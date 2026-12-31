using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Connections;
using Notrelix.Application.Features.Integrations.Public.Secrets;

namespace Notrelix.Application.Features.Integrations.Repositories.Commands.UnlinkRepository;

public record UnlinkRepositoryCommand(Guid WorkspaceId, Guid RepositoryId)
    : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageIntegrations;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId);
}

public sealed class UnlinkRepositoryCommandHandler(
    IIntegrationDbContext context,
    IIntegrationSecretStore secretStore,
    IGitHubClient github,
    ICurrentRequestContext requestContext,
    IDateTimeProvider clock,
    IAuditService audit) : IRequestHandler<UnlinkRepositoryCommand, Result>
{
    public async Task<Result> Handle(UnlinkRepositoryCommand request, CancellationToken cancellationToken)
    {
        var link = await context.RepositoryLinks.FirstOrDefaultAsync(l =>
            l.Id == request.RepositoryId && l.WorkspaceId == request.WorkspaceId && l.DeletedAt == null, cancellationToken)
            ?? throw new NotFoundException("Repository link not found.");
        var connection = await context.IntegrationConnections.AsNoTracking().FirstOrDefaultAsync(
            c => c.Id == link.ConnectionId && c.WorkspaceId == request.WorkspaceId, cancellationToken);
        link.Unlink(requestContext.UserId, clock.UtcNow);
        if (connection is null) return Result.Success();

        if (await IntegrationAccessTokens.ReadAsync(context, secretStore, connection, cancellationToken) is { } token)
            await github.DeleteHookAsync(token, link.Repository, link.ProviderHookId, cancellationToken);
        await IntegrationConnectionAudit.RecordAsync(
            audit, request.WorkspaceId, requestContext.UserId, connection, "IntegrationRepositoryUnlinked", cancellationToken,
            new { repository = link.Repository });
        return Result.Success();
    }
}
