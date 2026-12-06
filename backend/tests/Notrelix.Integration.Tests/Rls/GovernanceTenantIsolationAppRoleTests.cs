using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Notrelix.Domain.Governance.AccessChanges;
using Notrelix.Domain.Governance.Permissions;
using Notrelix.Domain.Governance.ShareLinks;
using Notrelix.Domain.SharedKernel;
using Notrelix.Infrastructure.Data.Rls;
using Notrelix.Infrastructure.Services;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// Governance data under the application role (row-level security applies): the resource locator answers a
/// resource of another workspace exactly like an id that does not exist, and the share link, resource permission and
/// access change tables hold nothing of another workspace for a caller who holds no grant on it, to read or to write.
/// A positive control per kind proves the caller's own rows are found, so a negative is not an empty database.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class GovernanceTenantIsolationAppRoleTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private readonly Dictionary<(string Tenant, string Kind), Guid> _ids = new();

    public GovernanceTenantIsolationAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "a-gov-iso@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "b-gov-iso@example.com", "Bbb", "hash");
        foreach (var (name, tenant) in new[] { ("a", _a), ("b", _b) })
        {
            var now = DateTimeOffset.UtcNow;
            var link = ShareLink.Create(
                tenant.AccountId, tenant.WorkspaceId, ResourceKind.Create("work-management.board"), tenant.BoardId,
                ShareLinkTokenHash.Create(Guid.NewGuid().ToString("N")), ShareLinkAccessMode.WorkspaceOnly, tenant.User.Id, now);
            var grant = ResourcePermission.Grant(
                tenant.AccountId, tenant.WorkspaceId, ResourceKind.Create("documents.page"), tenant.PageId,
                PermissionSubjectType.User, tenant.User.Id, PermissionLevel.Viewer, tenant.User.Id, now);
            var change = ResourceAccessChange.Record(
                tenant.AccountId, tenant.WorkspaceId, ResourceKind.Create("work-management.board"), tenant.BoardId,
                ResourceAccessChangeKind.Added, tenant.User.Id, "User", tenant.User.Id, null, "viewer", now);

            var system = new FakeCurrentTenantContext();
            system.SetSystem();
            await using var owner = _fixture.CreateOwnerContext(system);
            owner.ShareLinks.Add(link);
            owner.ResourcePermissions.Add(grant);
            owner.ResourceAccessChanges.Add(change);
            await owner.SaveChangesAsync();
            _ids[(name, "work-management.board")] = tenant.BoardId;
            _ids[(name, "documents.page")] = tenant.PageId;
            _ids[(name, "governance.share-link")] = link.Id;
            _ids[(name, "governance.resource-permission")] = grant.Id;
        }
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<ResourceLocation?> LocateAsync(AppRoleTenant caller, string kind, Guid id)
    {
        await using var db = _fixture.CreateAppContext(new FakeCurrentTenantContext());
        var rls = new RlsSessionContext(db, Options.Create(new RlsOptions { SetSessionContext = true }), new FakeCurrentTenantContext());
        var locator = new ResourceLocator(db, db, db, db, db, db, rls);
        return await locator.LocateAsync(ResourceRef.Create(ResourceKind.Create(kind), id), caller.User.Id, default);
    }

    [Theory]
    [InlineData("work-management.board")]
    [InlineData("documents.page")]
    [InlineData("governance.share-link")]
    [InlineData("governance.resource-permission")]
    public async Task Locator_FindsTheCallersOwnResource_AndAnswersAnotherWorkspacesLikeAnUnknownId(string kind)
    {
        var own = await LocateAsync(_a, kind, _ids[("a", kind)]);
        own.Should().NotBeNull("a person holding a grant on the workspace finds its own " + kind);
        own!.WorkspaceId.Should().Be(_a.WorkspaceId);
        own.AccountId.Should().Be(_a.AccountId);

        var foreign = await LocateAsync(_b, kind, _ids[("a", kind)]);
        var unknown = await LocateAsync(_b, kind, Guid.NewGuid());
        foreign.Should().BeNull("a " + kind + " of another workspace is not found");
        foreign.Should().Be(unknown, "no existence leak: a hidden id and an unknown id answer the same");
    }

    [Fact]
    public async Task Locator_AnswersNull_ForAKindItDoesNotKnow()
    {
        (await LocateAsync(_a, "governance.audit-log", Guid.NewGuid())).Should().BeNull("an unknown kind fails closed");
    }

    private async Task<T> InUserScopeAsync<T>(AppRoleTenant who, Func<Notrelix.Infrastructure.Data.ApplicationDbContext, Task<T>> body)
    {
        await using var db = _fixture.CreateAppContext(new FakeCurrentTenantContext());
        var rls = new RlsSessionContext(db, Options.Create(new RlsOptions { SetSessionContext = true }), new FakeCurrentTenantContext());
        await using var tx = await db.Database.BeginTransactionAsync();
        await rls.ApplyUserScopeAsync(who.User.Id, default);
        return await body(db);
    }

    [Fact]
    public async Task ShareLinks_PermissionsAndAccessChanges_OfAnotherWorkspace_AreInvisible_ToACallerWithoutAGrant()
    {
        var (ownLinks, foreignLinks, ownGrants, foreignGrants, ownChanges, foreignChanges) = await InUserScopeAsync(_b, async db =>
        (
            await db.ShareLinks.IgnoreQueryFilters().CountAsync(l => l.WorkspaceId == _b.WorkspaceId),
            await db.ShareLinks.IgnoreQueryFilters().CountAsync(l => l.WorkspaceId == _a.WorkspaceId),
            await db.ResourcePermissions.IgnoreQueryFilters().CountAsync(p => p.WorkspaceId == _b.WorkspaceId),
            await db.ResourcePermissions.IgnoreQueryFilters().CountAsync(p => p.WorkspaceId == _a.WorkspaceId),
            await db.ResourceAccessChanges.IgnoreQueryFilters().CountAsync(c => c.WorkspaceId == _b.WorkspaceId),
            await db.ResourceAccessChanges.IgnoreQueryFilters().CountAsync(c => c.WorkspaceId == _a.WorkspaceId)
        ));

        (ownLinks, ownGrants, ownChanges).Should().Be((1, 1, 1), "B sees B's own rows");
        (foreignLinks, foreignGrants, foreignChanges).Should().Be((0, 0, 0), "B sees nothing of A's");
    }

    [Fact]
    public async Task ACallerWithoutAGrant_CannotPlantAShareLink_IntoAnotherWorkspace()
    {
        await using var db = _fixture.CreateAppContext(new FakeCurrentTenantContext());
        var rls = new RlsSessionContext(db, Options.Create(new RlsOptions { SetSessionContext = true }), new FakeCurrentTenantContext());
        await using var tx = await db.Database.BeginTransactionAsync();
        await rls.ApplyUserScopeAsync(_b.User.Id, default);
        db.ShareLinks.Add(ShareLink.Create(
            _a.AccountId, _a.WorkspaceId, ResourceKind.Create("work-management.board"), _a.BoardId,
            ShareLinkTokenHash.Create(Guid.NewGuid().ToString("N")), ShareLinkAccessMode.WorkspaceOnly, _b.User.Id, DateTimeOffset.UtcNow));

        var act = () => db.SaveChangesAsync();
        var failure = await act.Should().ThrowAsync<DbUpdateException>();
        failure.Which.InnerException.Should().BeOfType<PostgresException>()
            .Which.SqlState.Should().Be("42501", "row-level security rejects the write into A's workspace");
    }
}
