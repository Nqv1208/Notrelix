using Notrelix.Application.Common.Data.Rls;
using Notrelix.Application.Features.Accounts.Abstractions;

namespace Notrelix.Application.Features.Accounts.Scim.Services;

/// <summary>
/// Opens the directory a bearer token names and makes its Account the scope of the rest of the request. The database
/// derives the Account from the token digest; a token no live directory has opens nothing.
/// </summary>
public sealed class ScimScope(
    IScimStore store, ICurrentTenantContext tenant, IExecutionContextAccessor execution, IRlsSessionContext rls,
    IAccountDbContext context)
{
    public async Task<ScimPrincipal?> OpenAsync(string? token, CancellationToken ct)
    {
        if (token is null || token.Length > ScimTokens.MaxLength || !token.StartsWith(ScimTokens.Prefix, StringComparison.Ordinal))
            return null;
        var principal = await store.EnterAsync(ScimTokens.Hash(token), ct);
        if (principal is null) return null;

        tenant.SetAccount(principal.AccountId, null);
        // Events raised by this request (the realtime cut-off) carry the Account.
        execution.SetAccount(principal.AccountId);
        return principal;
    }

    /// <summary>Stores the link rows now: the database functions that follow read them.</summary>
    public Task StoreNowAsync(CancellationToken ct) => context.SaveChangesAsync(ct);

    /// <summary>Whether the host sets database session context (not on in-memory hosts).</summary>
    public bool IsDatabaseScoped => rls.IsSessionContextEnabled;
}
