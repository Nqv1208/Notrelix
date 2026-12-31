namespace Notrelix.Application.Features.Integrations.Abstractions;

/// <summary>What Notrelix asks GitHub. Every call goes to the configured API host; no caller supplies a URL.</summary>
public interface IGitHubClient
{
    /// <summary>The repository as GitHub spells it, or null when the token cannot write to it.</summary>
    Task<string?> FindWritableRepositoryAsync(string token, string repository, CancellationToken cancellationToken);

    /// <summary>Registers the issue and comment webhook; returns its id, or null when GitHub refused.</summary>
    Task<long?> CreateHookAsync(string token, string repository, string url, string secret, CancellationToken cancellationToken);

    /// <summary>Best effort: a hook that stays delivers to a path nothing answers for.</summary>
    Task DeleteHookAsync(string token, string repository, long hookId, CancellationToken cancellationToken);
}

/// <summary>The signing secret of a repository webhook, derived from its path so nothing is stored.</summary>
public interface IRepositoryWebhookSecrets
{
    /// <summary>Null when this deployment has no GitHub app configured.</summary>
    string? SecretFor(string webhookPath);
}

/// <summary>The bounded scope of a verified repository delivery, derived by the database from the webhook path.</summary>
public interface IRepositoryWebhookBinding
{
    /// <summary>Binds the request transaction to the link's tenant; null when no live link has the path.</summary>
    Task<RepositoryWebhookTarget?> EnterAsync(string webhookPath, CancellationToken cancellationToken);
}

public sealed record RepositoryWebhookTarget(Guid AccountId, Guid WorkspaceId, Guid RepositoryId, Guid ConnectionId);
