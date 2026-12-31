using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Connections;
using Notrelix.Application.Features.Integrations.Public.Secrets;

namespace Notrelix.Application.Features.Integrations.Repositories;

/// <summary><paramref name="Listening"/> is false when the connection behind the link can no longer run; its events are not offered.</summary>
public sealed record RepositoryLinkDto(
    Guid Id, Guid ConnectionId, string Repository, bool Listening, IReadOnlyList<string> Events, DateTimeOffset CreatedAt);

public record ListRepositoryLinksQuery(Guid WorkspaceId)
    : IQuery<Result<IReadOnlyList<RepositoryLinkDto>>>, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageIntegrations;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId);
}

public record LinkRepositoryCommand(Guid WorkspaceId, Guid ConnectionId, string Repository, string WebhookBaseUrl)
    : ICommand<Result<RepositoryLinkDto>>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageIntegrations;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId);
}

public record UnlinkRepositoryCommand(Guid WorkspaceId, Guid RepositoryId)
    : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageIntegrations;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId);
}

public sealed partial class RepositoryLinkHandlers(
    IIntegrationDbContext context,
    IIntegrationSecretStore secretStore,
    IGitHubClient github,
    IRepositoryWebhookSecrets webhookSecrets,
    ICurrentRequestContext requestContext,
    IDateTimeProvider clock,
    IAuditService audit)
    : IRequestHandler<ListRepositoryLinksQuery, Result<IReadOnlyList<RepositoryLinkDto>>>,
      IRequestHandler<LinkRepositoryCommand, Result<RepositoryLinkDto>>,
      IRequestHandler<UnlinkRepositoryCommand, Result>
{
    private const int MaxLinks = 50;

    [GeneratedRegex(@"^[A-Za-z0-9](?:[A-Za-z0-9-]{0,38})/(?!\.{1,2}$)[A-Za-z0-9_.-]{1,100}$")]
    private static partial Regex RepositoryName();

    public async Task<Result<IReadOnlyList<RepositoryLinkDto>>> Handle(
        ListRepositoryLinksQuery request, CancellationToken cancellationToken)
    {
        var links = await context.RepositoryLinks.AsNoTracking()
            .Where(l => l.WorkspaceId == request.WorkspaceId && l.DeletedAt == null)
            .OrderBy(l => l.Repository).Take(MaxLinks).ToListAsync(cancellationToken);
        var live = await context.IntegrationConnections.AsNoTracking()
            .Where(c => c.WorkspaceId == request.WorkspaceId && c.DeletedAt == null
                && (c.Status == IntegrationConnectionStatus.Active || c.Status == IntegrationConnectionStatus.Error))
            .Select(c => c.Id).ToListAsync(cancellationToken);
        return Result<IReadOnlyList<RepositoryLinkDto>>.Success(links.Select(l => ToDto(l, live.Contains(l.ConnectionId))).ToList());
    }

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

        var count = await context.RepositoryLinks.CountAsync(
            l => l.WorkspaceId == request.WorkspaceId && l.DeletedAt == null, cancellationToken);
        if (count >= MaxLinks) return Fail("integrations.repository.limit", "This workspace has linked the most repositories it can.");
        if (await context.RepositoryLinks.AnyAsync(
                l => l.WorkspaceId == request.WorkspaceId && l.Repository == name && l.DeletedAt == null, cancellationToken))
            return Fail("integrations.repository.already-linked", "That repository is already linked.");

        var path = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        var hook = await github.CreateHookAsync(
            token!, name, $"{request.WebhookBaseUrl.TrimEnd('/')}/api/v1/integrations/github/webhooks/{path}",
            webhookSecrets.SecretFor(path), cancellationToken);
        if (hook is null)
            return Fail("integrations.repository.hook-refused", "GitHub did not accept the webhook. You need admin rights on the repository.");

        var link = RepositoryLink.Create(
            requestContext.RequireAccountId(), request.WorkspaceId, connection.Id, name, path, hook.Value, actorId, clock.UtcNow);
        context.RepositoryLinks.Add(link);
        await IntegrationConnectionAudit.RecordAsync(
            audit, request.WorkspaceId, actorId, connection, "IntegrationRepositoryLinked", cancellationToken,
            new { repository = name });
        return Result<RepositoryLinkDto>.Success(ToDto(link, true));
    }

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

    private static RepositoryLinkDto ToDto(RepositoryLink link, bool listening) => new(
        link.Id, link.ConnectionId, link.Repository, listening,
        listening ? Notrelix.Domain.Automation.RulesEngine.ProviderEventTrigger.Events : [], link.CreatedAt);

    private static Result<RepositoryLinkDto> Fail(string code, string message)
        => Result<RepositoryLinkDto>.Failure(new ApplicationError(code, message, ApplicationErrorType.BusinessRule));
}
