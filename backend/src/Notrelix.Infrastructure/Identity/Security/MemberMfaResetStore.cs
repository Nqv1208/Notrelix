using Notrelix.Application.Features.Identity.Users.Services;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.Identity.Security;

/// <summary>Calls the owner-defined function of 060_member_mfa_reset.sql, which holds the whole rule.</summary>
internal sealed class MemberMfaResetStore(ApplicationDbContext context, IClientMetadata client) : IMemberMfaResetStore
{
    public Task<bool> ResetAsync(Guid workspaceId, Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        context.Database
            .SqlQuery<bool>($"SELECT ops.reset_member_mfa({workspaceId}, {userId}, {now.ToUniversalTime()}, {client.IpAddress}::text, {client.UserAgent}::text) AS \"Value\"")
            .SingleAsync(cancellationToken);
}
