using Notrelix.Domain.Accounts.Members;
using Notrelix.Application.Common.Requests;
using Notrelix.Domain.Accounts.Accounts;
using Notrelix.Domain.Documents.Pages;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.WorkManagement.Boards;
using Notrelix.Domain.Workspaces.Invitations;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Domain.Workspaces.Workspaces;
using Notrelix.Infrastructure.Data.Authz;
using Notrelix.Infrastructure.Security.Tokens;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>One tenant of the application-role suites: a user who owns an account, a workspace, a board and a page.</summary>
internal sealed record AppRoleTenant(
    User User,
    Guid AccountId,
    Guid WorkspaceId,
    Guid BoardId,
    string InvitationToken,
    string InvitationEmail,
    string InvitationTokenHash,
    int InvitationHashVersion,
    Guid PageId = default);

/// <summary>Seeds tenants as the owner so suites can assert what the application role does and does not see.</summary>
internal static class AppRoleTenants
{
    public static async Task<AppRoleTenant> SeedAsync(
        AppRoleTestContainer fixture, string email, string name, string passwordHash)
    {
        var now = DateTimeOffset.UtcNow;
        var user = User.Create(email, name, passwordHash, now, hasPasswordCredential: true);
        user.ConfirmEmail(user.Id, now);
        var account = Account.Create(
            $"{name} Co", $"{name.ToLowerInvariant()}-{Guid.NewGuid():N}"[..20], AccountType.Team, user.Id, now);
        var workspace = Workspace.Create(account.Id, user.Id, $"{name} WS", $"ws-{Guid.NewGuid():N}"[..16], now);
        var board = Board.Create(account.Id, workspace.Id, user.Id, $"{name} Roadmap", null, now);
        var page = Page.Create(account.Id, workspace.Id, $"{name} Notes", user.Id, now);
        var issued = new OneTimeTokenService().Generate(TokenPurpose.WorkspaceInvitation);

        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        await using var ctx = fixture.CreateOwnerContext(tenant);
        ctx.Users.Add(user);
        ctx.Accounts.Add(account);
        ctx.Workspaces.Add(workspace);
        ctx.Boards.Add(board);
        ctx.Pages.Add(page);
        ctx.WorkspaceMembers.Add(WorkspaceMember.Create(account.Id, workspace.Id, user.Id, WorkspaceRole.Owner, user.Id, now));
        ctx.AccessGrants.Add(new AccessGrant(
            accountId: account.Id, workspaceId: workspace.Id, userId: user.Id, sourceContext: "Workspace",
            membershipStatus: "Active", roleCodes: ["Owner"], permissionCodes: [], isAccountAdmin: false,
            isWorkspaceAdmin: true, grantedAt: now));
        var inviteeEmail = $"invitee-{Guid.NewGuid():N}@example.com";
        ctx.WorkspaceInvitations.Add(WorkspaceInvitation.Create(
            account.Id, workspace.Id, inviteeEmail, WorkspaceRole.Member,
            InvitationTokenHash.Create(issued.TokenHash), issued.HashVersion, user.Id, now.AddMinutes(-5)));
        await ctx.SaveChangesAsync();

        return new AppRoleTenant(user, account.Id, workspace.Id, board.Id, issued.RawToken, inviteeEmail, issued.TokenHash, issued.HashVersion, page.Id);
    }
}

/// <summary>Adds further people to a seeded tenant, as the owner.</summary>
internal static class AppRoleMembers
{
    /// <summary>
    /// Adds a user with a workspace membership in <paramref name="role"/> and <paramref name="status"/>
    /// (written directly as the owner so every membership state can be exercised), plus a display name and
    /// an avatar address that the profile resolver may return.
    /// </summary>
    public static async Task<User> AddAsync(
        AppRoleTestContainer fixture, AppRoleTenant tenant, string name, WorkspaceRole role,
        WorkspaceMemberStatus status, string passwordHash)
    {
        var now = DateTimeOffset.UtcNow;
        var user = User.Create($"{name.ToLowerInvariant()}-{Guid.NewGuid():N}@example.com", name, passwordHash, now, hasPasswordCredential: true);
        user.ConfirmEmail(user.Id, now);

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = fixture.CreateOwnerContext(system);
        ctx.Users.Add(user);
        ctx.WorkspaceMembers.Add(WorkspaceMember.Create(tenant.AccountId, tenant.WorkspaceId, user.Id, role, tenant.User.Id, now));
        ctx.AccessGrants.Add(new AccessGrant(
            accountId: tenant.AccountId, workspaceId: tenant.WorkspaceId, userId: user.Id, sourceContext: "Workspace",
            membershipStatus: status.ToString(), roleCodes: [role.ToString()], permissionCodes: [], isAccountAdmin: false,
            isWorkspaceAdmin: false, grantedAt: now));
        await ctx.SaveChangesAsync();

        await using var connection = new Npgsql.NpgsqlConnection(fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var update = new Npgsql.NpgsqlCommand(
            "UPDATE workspace.workspace_members SET status = @s WHERE workspace_id = @w AND user_id = @u; " +
            "UPDATE identity.users SET avatar = @a WHERE id = @u", connection);
        update.Parameters.AddWithValue("s", status.ToString());
        update.Parameters.AddWithValue("w", tenant.WorkspaceId);
        update.Parameters.AddWithValue("u", user.Id);
        update.Parameters.AddWithValue("a", $"/api/v1/users/{user.Id:D}/avatar?v=1");
        await update.ExecuteNonQueryAsync();
        return user;
    }
}

internal static class AppRoleUsers
{
    /// <summary>The tenant's person as the account Owner too, as registration leaves it: billing is held by the account Owner.</summary>
    public static async Task AddAccountOwnerAsync(AppRoleTestContainer fixture, AppRoleTenant tenant)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = fixture.CreateOwnerContext(system);
        ctx.AccountMembers.Add(AccountMember.Create(tenant.AccountId, tenant.User.Id, AccountRole.Owner, tenant.User.Id, DateTimeOffset.UtcNow));
        await ctx.SaveChangesAsync();
    }

    /// <summary>A confirmed user with no membership anywhere, seeded as the owner.</summary>
    public static async Task<User> AddAsync(AppRoleTestContainer fixture, string email, string name, string passwordHash, bool confirmEmail = true)
    {
        var now = DateTimeOffset.UtcNow;
        var user = User.Create(email, name, passwordHash, now, hasPasswordCredential: true);
        if (confirmEmail) user.ConfirmEmail(user.Id, now);
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = fixture.CreateOwnerContext(system);
        ctx.Users.Add(user);
        await ctx.SaveChangesAsync();
        return user;
    }
}
