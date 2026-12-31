using System.Net.Http.Headers;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Infrastructure.Data.Rls;
using Notrelix.Infrastructure.Integrations.Connections;

namespace Notrelix.Infrastructure.Integrations.GitHub;

internal sealed class RepositoryWebhookBinding(RlsSessionContext rls, ICurrentTenantContext tenant)
    : IRepositoryWebhookBinding
{
    public async Task<RepositoryWebhookTarget?> EnterAsync(string webhookPath, CancellationToken cancellationToken)
    {
        // The database function derives the tenant from the path, with row-level security on or off.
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
