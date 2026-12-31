using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Infrastructure.Data.Rls;
using Notrelix.Infrastructure.Integrations.Connections;

namespace Notrelix.Infrastructure.Integrations.GitHub;

internal sealed class RepositoryWebhookBinding(RlsSessionContext rls, ICurrentTenantContext tenant, IIntegrationDbContext context)
    : IRepositoryWebhookBinding
{
    public async Task<RepositoryWebhookTarget?> EnterAsync(string webhookPath, CancellationToken cancellationToken)
    {
        if (!rls.IsSessionContextEnabled)
        {
            var link = await context.RepositoryLinks.IgnoreQueryFilters().AsNoTracking()
                .FirstOrDefaultAsync(l => l.WebhookPath == webhookPath && l.DeletedAt == null, cancellationToken);
            if (link is null) return null;
            tenant.SetWorkspace(link.AccountId, link.WorkspaceId, null);
            return new RepositoryWebhookTarget(link.AccountId, link.WorkspaceId, link.Id, link.ConnectionId);
        }

        if (await rls.EnterRepositoryWebhookScopeAsync(webhookPath, cancellationToken) is not { } bound) return null;
        tenant.SetWorkspace(bound.AccountId, bound.WorkspaceId, null);
        return new RepositoryWebhookTarget(bound.AccountId, bound.WorkspaceId, bound.RepositoryId, bound.ConnectionId);
    }
}

/// <summary>HKDF over the GitHub client secret with the path as salt: rotating that secret means relinking repositories.</summary>
internal sealed class RepositoryWebhookSecrets(IntegrationProviderSettings settings) : IRepositoryWebhookSecrets
{
    public string SecretFor(string webhookPath)
    {
        var key = settings.For(IntegrationProvider.Github) is { IsConfigured: true } options
            ? options.ClientSecret!
            : throw new InvalidOperationException("The GitHub provider is not configured.");
        return Convert.ToHexStringLower(HKDF.DeriveKey(
            HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(key), 32,
            salt: Encoding.UTF8.GetBytes(webhookPath), info: "notrelix.github.webhook.v1"u8.ToArray()));
    }
}
