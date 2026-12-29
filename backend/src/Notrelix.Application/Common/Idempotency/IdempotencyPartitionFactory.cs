using Notrelix.Application.Common.Requests.Scoping;

namespace Notrelix.Application.Common.Idempotency;

/// <summary>
/// Builds canonical tenant-qualified partition strings for idempotency scope.
/// Canonical values:
///   system
///   account:{accountId:N}
///   account:{accountId:N}:workspace:{workspaceId:N}
///   account:{accountId:N}:user:{userId:N}
///   user:{userId:N}                          (a global request: the person acts before any Account is chosen)
/// </summary>
public sealed class IdempotencyPartitionFactory
{
    private readonly ICurrentTenantContext _tenantContext;

    public IdempotencyPartitionFactory(ICurrentTenantContext tenantContext)
    {
        _tenantContext = tenantContext;
    }

    public string BuildPartition(IIdempotentRequest request)
    {
        if (request is IWorkspaceRequest workspaceRequest)
        {
            var accountId = _tenantContext.AccountId
                ?? throw new SecurityMisconfigurationException(
                    "AccountId is required for workspace-scoped idempotency partition.");

            var workspaceId = workspaceRequest.WorkspaceId;

            if (_tenantContext.WorkspaceId is not null && _tenantContext.WorkspaceId != workspaceId)
            {
                throw new SecurityMisconfigurationException(
                    $"WorkspaceId mismatch: request declares '{workspaceId}' but resolved tenant context has '{_tenantContext.WorkspaceId}'.");
            }

            return $"account:{accountId:N}:workspace:{workspaceId:N}";
        }

        if (request is IAccountRequest)
        {
            var accountId = _tenantContext.AccountId
                ?? throw new SecurityMisconfigurationException(
                    "AccountId is required for account-scoped idempotency partition.");

            return $"account:{accountId:N}";
        }

        // A global request names no Account (creating the person's next Account, accepting an invitation): the key
        // belongs to the signed-in person alone, so two people never share a key and a retry finds its first answer.
        if (request is IGlobalRequest)
        {
            return _tenantContext.UserId is { } globalUserId
                ? $"user:{globalUserId:N}"
                : throw new SecurityMisconfigurationException(
                    "UserId is required for global idempotency partition.");
        }

        if (_tenantContext.IsSystemContext)
        {
            return "system";
        }

        if (_tenantContext.UserId is not null && _tenantContext.AccountId is not null)
        {
            return $"account:{_tenantContext.AccountId:N}:user:{_tenantContext.UserId:N}";
        }

        throw new SecurityMisconfigurationException(
            $"Cannot determine idempotency partition for request '{request.GetType().Name}'. " +
            "Request must implement IWorkspaceRequest, IAccountRequest, run in system context, " +
            "or have resolved AccountId+UserId.");
    }
}
