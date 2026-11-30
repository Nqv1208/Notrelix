using Notrelix.Domain.Collaboration.Comments;
using Notrelix.Domain.Collaboration.Watchers;
using Notrelix.Domain.SharedKernel;
using Notrelix.Infrastructure.CrossContext.Collaboration.Purge;
using JsonValue = Notrelix.Domain.SharedKernel.JsonValue;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Notrelix.Domain.Documents.Pages;
using Notrelix.Domain.Documents.Versions;
using Notrelix.Domain.Workspaces.Workspaces;
using Notrelix.Infrastructure.BackgroundJobs;
using Notrelix.Infrastructure.Data.Rls;
using Notrelix.Infrastructure.Identity.Services;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Documents;

/// <summary>
/// UC-DCT-A17 on PostgreSQL as the worker login with the RLS policy applied (owner decision 3: trash 30 days, then
/// purge): a subtree trashed 31 days ago goes leaves first with its versions and one audit fact per page; a page
/// trashed yesterday, a page deleted 31 days ago and an active page are judged on their own times; the purged
/// pages' comments and followers go with them (L25).
/// </summary>
[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class DeletedPagePurgeIntegrationTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);
    private readonly PostgresTestContainer _db;

    public DeletedPagePurgeIntegrationTests(PostgresTestContainer db) => _db = db;

    public async Task InitializeAsync() => await new DatabaseReset(_db.OwnerConnectionString).ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private static ICurrentTenantContext SystemTenant()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        return tenant;
    }

    [Fact]
    public async Task ATrashedSubtreePastTheWindow_GoesLeavesFirst_AndEverythingElseStays()
    {
        var accountId = Guid.NewGuid();
        var author = Guid.NewGuid();
        var workspace = Workspace.Create(accountId, author, "Purge WS", $"purge-{Guid.NewGuid():N}", Now.AddDays(-60));
        var old = Now.AddDays(-31);

        var parent = Page.Create(accountId, workspace.Id, "Old handbook", author, Now.AddDays(-60));
        var child = Page.Create(accountId, workspace.Id, "Old chapter", author, Now.AddDays(-60));
        var recent = Page.Create(accountId, workspace.Id, "Trashed yesterday", author, Now.AddDays(-60));
        var deleted = Page.Create(accountId, workspace.Id, "Deleted long ago", author, Now.AddDays(-60));
        var active = Page.Create(accountId, workspace.Id, "Still here", author, Now.AddDays(-60));
        await using (var seed = _db.CreateOwnerContext(SystemTenant()))
        {
            seed.Workspaces.Add(workspace);
            seed.Pages.AddRange(parent, child, recent, deleted, active);
            await seed.SaveChangesAsync();
            child.Move(parent.Id, author, Now.AddDays(-59), _ => null);
            await seed.SaveChangesAsync();
            seed.DocumentVersions.Add(DocumentVersion.Create(accountId, workspace.Id, child.Id, 1,
                DocumentSnapshot.Create(JsonValue.Create("{\"title\":\"Old chapter\",\"blocks\":[]}")), author, Now.AddDays(-40)));
            seed.DocumentVersions.Add(DocumentVersion.Create(accountId, workspace.Id, active.Id, 1,
                DocumentSnapshot.Create(JsonValue.Create("{\"title\":\"Still here\",\"blocks\":[]}")), author, Now.AddDays(-40)));
            parent.Archive(author, old);
            child.Archive(author, old);
            recent.Archive(author, Now.AddDays(-1));
            deleted.Archive(author, Now.AddDays(-32));
            deleted.Delete(author, old);
            foreach (var page in new[] { parent, active })
            {
                var target = ResourceRef.Create(ResourceKind.Create("documents.page"), page.Id, workspace.Id);
                seed.Comments.Add(Comment.Create(accountId, workspace.Id, target, "On " + page.Title, author, Now.AddDays(-40)));
                seed.ResourceWatchers.Add(ResourceWatcher.Create(accountId, workspace.Id, target, author, author, Now.AddDays(-40)));
            }
            await seed.SaveChangesAsync();
        }

        (await PurgeAsync()).Should().Be(3, "the old subtree (two pages) and the page deleted 31 days ago");

        await using var read = _db.CreateOwnerContext(SystemTenant());
        (await read.Pages.IgnoreQueryFilters().Where(p => p.WorkspaceId == workspace.Id).Select(p => p.Title).OrderBy(t => t).ToListAsync())
            .Should().Equal("Still here", "Trashed yesterday");
        (await read.DocumentVersions.IgnoreQueryFilters().Where(v => v.WorkspaceId == workspace.Id).Select(v => v.PageId).ToListAsync())
            .Should().Equal(active.Id);
        // L25: the purged page's comments and followers go with it; the active page keeps its own.
        (await read.Comments.IgnoreQueryFilters().Where(c => c.WorkspaceId == workspace.Id).Select(c => c.Target.ResourceId).ToListAsync())
            .Should().Equal(active.Id);
        (await read.ResourceWatchers.IgnoreQueryFilters().Where(w => w.WorkspaceId == workspace.Id).Select(w => w.Target.ResourceId).ToListAsync())
            .Should().Equal(active.Id);
        var audit = await read.EnterpriseAuditLogs.Where(a => a.Action == "PurgePage").Select(a => a.ResourceId).ToListAsync();
        audit.Should().BeEquivalentTo([parent.Id, child.Id, deleted.Id]);
        audit.IndexOf(child.Id).Should().BeLessThan(audit.IndexOf(parent.Id), "a child goes before its parent");

        (await PurgeAsync()).Should().Be(0, "a second pass finds nothing");
    }

    private async Task<int> PurgeAsync()
    {
        var tenant = new CurrentTenantContext();
        await using var context = PostgresTestContainer.CreateContextFor(_db.WorkerConnectionString, tenant);
        var rls = new RlsSessionContext(context, Options.Create(new RlsOptions { Enabled = true, SetSessionContext = true }), tenant);
        var clock = new Mock<IDateTimeProvider>();
        clock.Setup(c => c.UtcNow).Returns(Now);
        var purger = new DeletedPagePurger(
            context, new PostgresCollaborationTargetPurge(context), tenant, rls, clock.Object,
            Options.Create(new DeletedPagePurgeOptions { Enabled = true, BatchSize = 10 }),
            NullLogger<DeletedPagePurger>.Instance);
        return await purger.RunOnceAsync(default);
    }
}
