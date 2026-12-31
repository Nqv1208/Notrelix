using Notrelix.Application.Features.Accounts.Abstractions.Records;
using Notrelix.Domain.Accounts.Accounts;
using Notrelix.Domain.Accounts.Audit;
using Notrelix.Domain.Accounts.Domains;
using Notrelix.Domain.Accounts.IdentityProviders;
using Notrelix.Domain.Accounts.Invitations;
using Notrelix.Domain.Accounts.Members;
using Notrelix.Domain.Accounts.Regions;
using Notrelix.Domain.Accounts.Scim;
using Notrelix.Domain.Accounts.WorkspaceRoutes;

namespace Notrelix.Application.Features.Accounts.Abstractions;

public interface IAccountDbContext
{
    DbSet<Account> Accounts { get; }
    DbSet<AccountMember> AccountMembers { get; }
    DbSet<AccountInvitation> AccountInvitations { get; }
    DbSet<AccountDomain> AccountDomains { get; }
    DbSet<AccountAdminChange> AccountAdminChanges { get; }
    DbSet<AccountSettingRecord> AccountSettingsEntities { get; }
    DbSet<AccountRegion> AccountRegions { get; }
    DbSet<AccountIdentityProvider> AccountIdentityProviders { get; }
    DbSet<ScimDirectory> ScimDirectories { get; }
    DbSet<ScimSyncRun> ScimSyncRuns { get; }
    DbSet<ScimUser> ScimUsers { get; }
    DbSet<WorkspaceRoute> WorkspaceRoutes { get; }

    /// <summary>Writes what the request has changed so far, for the one place that must answer a unique violation itself.</summary>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
