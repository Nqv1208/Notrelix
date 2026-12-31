using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Connections;
using Notrelix.Application.Features.Integrations.Public.Secrets;

namespace Notrelix.Application.Features.Integrations.Repositories.Commands.LinkRepository;

public record LinkRepositoryCommand(Guid WorkspaceId, Guid ConnectionId, string Repository, string WebhookBaseUrl)
    : ICommand<Result<RepositoryLinkDto>>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageIntegrations;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId);
}

public sealed partial class LinkRepositoryCommandHandler(
    IIntegrationDbContext context,
    IIntegrationSecretStore secretStore,
    IGitHubClient github,
    IRepositoryWebhookSecrets webhookSecrets,
    ICurrentRequestContext requestContext,
    IDateTimeProvider clock,
    IAuditService audit) : IRequestHandler<LinkRepositoryCommand, Result<RepositoryLinkDto>>
{
    private const int MaxLinks = 50;

    [GeneratedRegex(@"^[A-Za-z0-9](?:[A-Za-z0-9-]{0,38})/(?!\.{1,2}$)[A-Za-z0-9_.-]{1,100}$")]
    private static partial Regex RepositoryName();

    public async Task<Result<RepositoryLinkDto>> Handle(LinkRepositoryCommand request, CancellationToken cancellationToken)
    {
        var actorId = requestContext.UserId;
        if (!RepositoryName().IsMatch(request.Repository ?? string.Empty))
            return Fail("integrations.repository.invalid-name", "Write the repository as owner/name.");

        var connection = await context.IntegrationConnections.AsNoTracking().FirstOrDefaultAsync(c =>
            c.Id == request.ConnectionId && c.WorkspaceId == request.WorkspaceId && c.DeletedAt == null
            && c.Provider == IntegrationProvider.Github && c.Status == IntegrationConnectionStatus.Active, cancellationToken);
        if (connection is null)
            return Fail("integrations.repository.connection-not-usable", "The GitHub connection is not active.");
        // The repositories are the connector's own: nobody else reaches them through that token.
        if (connection.CreatedBy != actorId)
            return Fail("integrations.repository.not-connector", "Only the person who connected GitHub can link its repositories.");

        var token = await IntegrationAccessTokens.ReadAsync(context, secretStore, connection, cancellationToken);
        var name = token is null ? null : await github.FindWritableRepositoryAsync(token, request.Repository!, cancellationToken);
        if (name is null)
            return Fail("integrations.repository.not-writable", "GitHub does not let this account write to that repository.");

        var existing = await context.RepositoryLinks.FirstOrDefaultAsync(
            l => l.WorkspaceId == request.WorkspaceId && l.Repository == name && l.DeletedAt == null, cancellationToken);
        // A disconnected GitHub account never comes back as the same connection, so its links are free to be taken over.
        if (existing is not null && await context.IntegrationConnections.AnyAsync(
                c => c.Id == existing.ConnectionId && c.WorkspaceId == request.WorkspaceId && c.DeletedAt == null
                    && c.Status != IntegrationConnectionStatus.Revoked, cancellationToken))
            return Fail("integrations.repository.already-linked", "That repository is already linked.");
        if (existing is null && await context.RepositoryLinks.CountAsync(
                l => l.WorkspaceId == request.WorkspaceId && l.DeletedAt == null, cancellationToken) >= MaxLinks)
            return Fail("integrations.repository.limit", "This workspace has linked the most repositories it can.");

        var path = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        var hook = await github.CreateHookAsync(
            token!, name, $"{request.WebhookBaseUrl.TrimEnd('/')}/api/v1/integrations/github/webhooks/{path}",
            webhookSecrets.SecretFor(path)!, cancellationToken);
        if (hook is null)
            return Fail("integrations.repository.hook-refused", "GitHub did not accept the webhook. You need admin rights on the repository.");

        var link = existing;
        if (link is null)
        {
            link = RepositoryLink.Create(
                requestContext.RequireAccountId(), request.WorkspaceId, connection.Id, name, path, hook.Value, actorId, clock.UtcNow);
            context.RepositoryLinks.Add(link);
        }
        else
        {
            link.MoveTo(connection.Id, path, hook.Value, actorId, clock.UtcNow);
        }

        await IntegrationConnectionAudit.RecordAsync(
            audit, request.WorkspaceId, actorId, connection, "IntegrationRepositoryLinked", cancellationToken,
            new { repository = name });
        return Result<RepositoryLinkDto>.Success(RepositoryLinkMapper.ToDto(link, true));
    }

    private static Result<RepositoryLinkDto> Fail(string code, string message)
        => Result<RepositoryLinkDto>.Failure(new ApplicationError(code, message, ApplicationErrorType.BusinessRule));
}
