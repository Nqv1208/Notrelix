using System.Text.Json;
using Notrelix.Application.Features.WorkManagement.Ports.Collaboration;
using Notrelix.Domain.Collaboration.Attachments;
using Notrelix.Domain.Collaboration.Comments;
using Notrelix.Domain.Collaboration.ReadStates;
using Notrelix.Domain.SharedKernel;
using Notrelix.Infrastructure.CrossContext.WorkManagement.Collaboration;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.ReadPorts;

[Collection("Database")]
public class WorkManagementCollaborationReadAdapterTests : IAsyncLifetime
{
    private readonly PostgresTestContainer _db;
    private DatabaseReset _reset = null!;

    public WorkManagementCollaborationReadAdapterTests(PostgresTestContainer db)
    {
        _db = db;
    }

    public async Task InitializeAsync()
    {
        _reset = new DatabaseReset(_db.OwnerConnectionString);
        await _reset.ResetAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static readonly Guid AccountId = Guid.NewGuid();
    private static readonly Guid WorkspaceId = Guid.NewGuid();

    private static ResourceRef BoardItemRef(Guid itemId) =>
        ResourceRef.Create(ResourceKind.Create("work-management.board-item"), itemId, WorkspaceId);

    private static string JsonContent(string content) => JsonSerializer.Serialize(content);

    [Fact]
    public async Task GetCountsAsync_GroupsCommentsAndAttachments_ByItemId()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        await using var context = _db.CreateOwnerContext(tenant);
        var now = DateTimeOffset.UtcNow;

        var firstItem = Guid.NewGuid();
        var secondItem = Guid.NewGuid();

        context.Comments.Add(Comment.Create(AccountId, WorkspaceId, BoardItemRef(firstItem), JsonContent("one"), AccountId, now));
        context.Comments.Add(Comment.Create(AccountId, WorkspaceId, BoardItemRef(firstItem), JsonContent("two"), AccountId, now));
        context.Comments.Add(Comment.Create(AccountId, WorkspaceId, BoardItemRef(secondItem), JsonContent("three"), AccountId, now));
        context.Attachments.Add(Attachment.Create(
            AccountId, WorkspaceId, BoardItemRef(firstItem),
            AttachmentType.Document, FileMetadata.Create("a.pdf", 10, "application/pdf"), AccountId, now));
        await context.SaveChangesAsync();

        var sut = new WorkManagementCollaborationReadAdapter(new Notrelix.Infrastructure.CrossContext.Collaboration.ResourceSummary.PostgresCollaborationResourceSummary(context, new FakeCurrentRequestContext()), new Notrelix.Infrastructure.CrossContext.Collaboration.Watchers.PostgresResourceFollowers(context));
        var counts = await sut.GetCountsAsync([firstItem, secondItem], CancellationToken.None);

        counts[firstItem].Should().Be(new WorkItemCollaborationCounts(2, 1));
        counts[secondItem].Should().Be(new WorkItemCollaborationCounts(1, 0));
    }

    [Fact]
    public async Task GetCountsAsync_ReturnsZero_ForMissingIds()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        await using var context = _db.CreateOwnerContext(tenant);

        var sut = new WorkManagementCollaborationReadAdapter(new Notrelix.Infrastructure.CrossContext.Collaboration.ResourceSummary.PostgresCollaborationResourceSummary(context, new FakeCurrentRequestContext()), new Notrelix.Infrastructure.CrossContext.Collaboration.Watchers.PostgresResourceFollowers(context));
        var counts = await sut.GetCountsAsync([Guid.NewGuid()], CancellationToken.None);

        counts.Values.Single().Should().Be(new WorkItemCollaborationCounts(0, 0));
    }

    [Fact]
    public async Task GetCountsAsync_ExcludesSoftDeletedComments()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        await using var context = _db.CreateOwnerContext(tenant);
        var now = DateTimeOffset.UtcNow;

        var item = Guid.NewGuid();
        var active = Comment.Create(AccountId, WorkspaceId, BoardItemRef(item), JsonContent("active"), AccountId, now);
        var deleted = Comment.Create(AccountId, WorkspaceId, BoardItemRef(item), JsonContent("deleted"), AccountId, now);
        deleted.Delete(AccountId, now, "cleanup");
        context.Comments.Add(active);
        context.Comments.Add(deleted);
        await context.SaveChangesAsync();

        var sut = new WorkManagementCollaborationReadAdapter(new Notrelix.Infrastructure.CrossContext.Collaboration.ResourceSummary.PostgresCollaborationResourceSummary(context, new FakeCurrentRequestContext()), new Notrelix.Infrastructure.CrossContext.Collaboration.Watchers.PostgresResourceFollowers(context));
        var counts = await sut.GetCountsAsync([item], CancellationToken.None);

        counts[item].CommentCount.Should().Be(1);
    }

    [Fact]
    public async Task GetCountsAsync_CountsRepliesAndResolvedThreads_L28()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        await using var context = _db.CreateOwnerContext(tenant);
        var now = DateTimeOffset.UtcNow;

        var item = Guid.NewGuid();
        var open = Comment.Create(AccountId, WorkspaceId, BoardItemRef(item), JsonContent("open"), AccountId, now);
        var resolved = Comment.Create(AccountId, WorkspaceId, BoardItemRef(item), JsonContent("resolved"), AccountId, now);
        resolved.Resolve(AccountId, now);
        var reply = Comment.CreateReply(
            AccountId, WorkspaceId, BoardItemRef(item), JsonContent("reply"), AccountId, now,
            ParentCommentContext.Create(AccountId, WorkspaceId, open.Id, open.Target));
        var deletedReply = Comment.CreateReply(
            AccountId, WorkspaceId, BoardItemRef(item), JsonContent("deleted reply"), AccountId, now,
            ParentCommentContext.Create(AccountId, WorkspaceId, open.Id, open.Target));
        deletedReply.Delete(AccountId, now, "cleanup");
        context.Comments.AddRange(open, resolved, reply, deletedReply);
        await context.SaveChangesAsync();

        var sut = new WorkManagementCollaborationReadAdapter(new Notrelix.Infrastructure.CrossContext.Collaboration.ResourceSummary.PostgresCollaborationResourceSummary(context, new FakeCurrentRequestContext()), new Notrelix.Infrastructure.CrossContext.Collaboration.Watchers.PostgresResourceFollowers(context));
        var counts = await sut.GetCountsAsync([item], CancellationToken.None);

        counts[item].CommentCount.Should().Be(3, "L28: live comments count, replies and resolved threads included, deleted ones not");
    }

    [Fact]
    public async Task GetCountsAsync_IgnoresCommentsOnOtherResourceKinds()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        await using var context = _db.CreateOwnerContext(tenant);
        var now = DateTimeOffset.UtcNow;

        var item = Guid.NewGuid();
        context.Comments.Add(Comment.Create(
            AccountId, WorkspaceId,
            ResourceRef.Create(ResourceKind.Create("work-management.board"), item, WorkspaceId),
            JsonContent("board comment"), AccountId, now));
        await context.SaveChangesAsync();

        var sut = new WorkManagementCollaborationReadAdapter(new Notrelix.Infrastructure.CrossContext.Collaboration.ResourceSummary.PostgresCollaborationResourceSummary(context, new FakeCurrentRequestContext()), new Notrelix.Infrastructure.CrossContext.Collaboration.Watchers.PostgresResourceFollowers(context));
        var counts = await sut.GetCountsAsync([item], CancellationToken.None);

        counts[item].CommentCount.Should().Be(0);
    }

    [Fact]
    public async Task ResourceSummary_SameGuidDifferentKinds_ProduceIndependentSummaries()
    {
        // The shared GUID across two resource kinds is a collision regression:
        // the summary boundary must key by the full (kind, id) identity so two
        // different resources never overwrite each other.
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        await using var context = _db.CreateOwnerContext(tenant);
        var now = DateTimeOffset.UtcNow;

        var sharedId = Guid.NewGuid();
        var boardItemRef = ResourceRef.Create(ResourceKind.Create("work-management.board-item"), sharedId, WorkspaceId);
        context.Comments.Add(Comment.Create(AccountId, WorkspaceId, boardItemRef, JsonContent("item comment"), AccountId, now));
        context.Comments.Add(Comment.Create(
            AccountId, WorkspaceId,
            ResourceRef.Create(ResourceKind.Create("documents.page"), sharedId, WorkspaceId),
            JsonContent("page comment"), AccountId, now));
        context.Comments.Add(Comment.Create(
            AccountId, WorkspaceId,
            ResourceRef.Create(ResourceKind.Create("documents.page"), sharedId, WorkspaceId),
            JsonContent("page comment two"), AccountId, now));
        context.Attachments.Add(Attachment.Create(
            AccountId, WorkspaceId,
            ResourceRef.Create(ResourceKind.Create("documents.page"), sharedId, WorkspaceId),
            AttachmentType.Document, FileMetadata.Create("p.pdf", 10, "application/pdf"), AccountId, now));
        await context.SaveChangesAsync();

        var source = new Notrelix.Infrastructure.CrossContext.Collaboration.ResourceSummary.PostgresCollaborationResourceSummary(context, new FakeCurrentRequestContext());
        var summaries = await source.GetSummariesAsync(
            [("work-management.board-item", sharedId), ("documents.page", sharedId)],
            CancellationToken.None);

        summaries.Keys.Should().HaveCount(2, "two distinct resources share the id but not the identity");
        summaries[("work-management.board-item", sharedId)].CommentCount.Should().Be(1);
        summaries[("work-management.board-item", sharedId)].AttachmentCount.Should().Be(0);
        summaries[("documents.page", sharedId)].CommentCount.Should().Be(2);
        summaries[("documents.page", sharedId)].AttachmentCount.Should().Be(1);
    }

    [Fact]
    public async Task GetCountsAsync_CountsUnread_AsOthersLiveCommentsAfterTheViewersBoundary()
    {
        // UC-COL-G14: the card dot. Unread = live comments by someone else after the viewer's boundary;
        // no boundary means every such comment is unread; an item the viewer has read through has none.
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        await using var context = _db.CreateOwnerContext(tenant);
        var viewer = Guid.NewGuid();
        var other = Guid.NewGuid();
        var t0 = DateTimeOffset.UtcNow.AddHours(-2);

        var readThrough = Guid.NewGuid();
        var partlyRead = Guid.NewGuid();
        var neverOpened = Guid.NewGuid();

        context.Comments.Add(Comment.Create(AccountId, WorkspaceId, BoardItemRef(readThrough), JsonContent("old"), other, t0));
        var partlyOld = Comment.Create(AccountId, WorkspaceId, BoardItemRef(partlyRead), JsonContent("read"), other, t0);
        context.Comments.Add(partlyOld);
        context.Comments.Add(Comment.Create(AccountId, WorkspaceId, BoardItemRef(partlyRead), JsonContent("new one"), other, t0.AddMinutes(10)));
        context.Comments.Add(Comment.Create(AccountId, WorkspaceId, BoardItemRef(partlyRead), JsonContent("new two"), other, t0.AddMinutes(20)));
        context.Comments.Add(Comment.Create(AccountId, WorkspaceId, BoardItemRef(partlyRead), JsonContent("mine"), viewer, t0.AddMinutes(30)));
        var deleted = Comment.Create(AccountId, WorkspaceId, BoardItemRef(partlyRead), JsonContent("gone"), other, t0.AddMinutes(40));
        deleted.Delete(other, t0.AddMinutes(41));
        context.Comments.Add(deleted);
        context.Comments.Add(Comment.Create(AccountId, WorkspaceId, BoardItemRef(neverOpened), JsonContent("hi"), other, t0));

        var full = ResourceReadState.Create(AccountId, WorkspaceId, viewer, BoardItemRef(readThrough), t0);
        full.MarkAsRead(t0.AddMinutes(1));
        var partial = ResourceReadState.Create(AccountId, WorkspaceId, viewer, BoardItemRef(partlyRead), t0);
        partial.MarkAsRead(t0, partlyOld.Id);
        context.ResourceReadStates.AddRange(full, partial);
        await context.SaveChangesAsync();

        var request = new FakeCurrentRequestContext().AsUser(viewer);
        var sut = new WorkManagementCollaborationReadAdapter(
            new Notrelix.Infrastructure.CrossContext.Collaboration.ResourceSummary.PostgresCollaborationResourceSummary(context, request),
            new Notrelix.Infrastructure.CrossContext.Collaboration.Watchers.PostgresResourceFollowers(context));

        var counts = await sut.GetCountsAsync([readThrough, partlyRead, neverOpened], CancellationToken.None);

        counts[readThrough].UnreadCommentCount.Should().Be(0);
        counts[partlyRead].UnreadCommentCount.Should().Be(2, "own and deleted comments never count, the read one is behind the boundary");
        counts[partlyRead].CommentCount.Should().Be(4);
        counts[neverOpened].UnreadCommentCount.Should().Be(1, "without a boundary every comment by someone else is unread");

        var system = new WorkManagementCollaborationReadAdapter(
            new Notrelix.Infrastructure.CrossContext.Collaboration.ResourceSummary.PostgresCollaborationResourceSummary(context, new FakeCurrentRequestContext().AsAnonymous()),
            new Notrelix.Infrastructure.CrossContext.Collaboration.Watchers.PostgresResourceFollowers(context));
        (await system.GetCountsAsync([neverOpened], CancellationToken.None))[neverOpened].UnreadCommentCount.Should().Be(0);
    }
}
