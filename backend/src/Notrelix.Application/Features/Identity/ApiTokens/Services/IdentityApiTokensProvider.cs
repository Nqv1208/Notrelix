using Notrelix.Application.Common.Auditing;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Identity.Abstractions;
using Notrelix.Application.Features.Identity.Public.ApiTokens;
using Notrelix.Domain.Common.Auditing;
using Notrelix.Domain.Identity.Tokens;

namespace Notrelix.Application.Features.Identity.ApiTokens.Services;

/// <summary>
/// Producer-owned implementation of <see cref="IIdentityApiTokens"/>. It runs inside the caller's request
/// transaction (the pipeline owns the commit).
/// </summary>
public sealed class IdentityApiTokensProvider : IIdentityApiTokens
{
    private readonly IIdentityDbContext _context;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly IAuditService _audit;

    public IdentityApiTokensProvider(IIdentityDbContext context, IDateTimeProvider dateTimeProvider, IAuditService audit)
    {
        _context = context;
        _dateTimeProvider = dateTimeProvider;
        _audit = audit;
    }

    public async Task<int> RevokeForMemberAsync(
        Guid userId,
        Guid workspaceId,
        Guid revokedBy,
        MemberAccessEnd reason,
        CancellationToken cancellationToken)
    {
        var revokedReason = reason switch
        {
            MemberAccessEnd.Removed => ApiTokenRevokedReason.MemberRemoved,
            MemberAccessEnd.Suspended => ApiTokenRevokedReason.MemberSuspended,
            MemberAccessEnd.Left => ApiTokenRevokedReason.MemberLeft,
            _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, null)
        };

        var tokens = await _context.ApiTokens
            .Where(t => t.WorkspaceId == workspaceId && t.UserId == userId && t.Status == ApiTokenStatus.Active)
            .ToListAsync(cancellationToken);

        var now = _dateTimeProvider.UtcNow;
        foreach (var token in tokens)
        {
            token.Revoke(revokedBy, now, revokedReason);
            // One row per token that ends: the cascade is a revocation like any other, in the same unit of work.
            await _audit.RecordAsync(
                workspaceId,
                revokedBy,
                "RevokeApiToken",
                ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), workspaceId, workspaceId),
                AuditMetadata.Create(),
                AuditSeverity.Info,
                cancellationToken: cancellationToken,
                change: new AuditChange(
                    "User",
                    userId,
                    new { tokenId = token.Id, status = ApiTokenStatus.Active.ToString() },
                    new { tokenId = token.Id, status = ApiTokenStatus.Revoked.ToString(), reason = revokedReason.ToString() }));
        }

        return tokens.Count;
    }
}
