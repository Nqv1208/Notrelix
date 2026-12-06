using Microsoft.Extensions.DependencyInjection;
using Notrelix.Application.EventMappers.Collaboration;
using Notrelix.Application.Features.Collaboration.Reactions.Commands.AddPageCommentReaction;
using Notrelix.Application.Features.Collaboration.Reactions.Commands.RemovePageCommentReaction;
using Notrelix.Domain.Collaboration.Attachments;
using Notrelix.Domain.Collaboration.Comments;
using Notrelix.Domain.Collaboration.Reactions;
using Notrelix.Domain.Documents.Pages;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.Workspaces.Workspaces;
using Notrelix.Infrastructure.Data.Interceptors;
using Notrelix.Infrastructure.Data.Messaging;
using Notrelix.Infrastructure.Events;
using Notrelix.Infrastructure.Messaging;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Collaboration;

/// <summary>
/// UC-COL-D10 producer side on real Postgres: each comment, reaction and attachment fact other contexts consume is
/// staged in the outbox with the change that caused it, once, under the authoritative account and Workspace; a
/// no-op change (resolving a resolved thread, saving the same text) stages nothing.
/// </summary>
[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class CollaborationFactsOutboxEvidenceTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private readonly PostgresTestContainer _db;
    private DatabaseReset _reset = null!;

    public CollaborationFactsOutboxEvidenceTests(PostgresTestContainer db) => _db = db;

    public async Task InitializeAsync()
    {
        _reset = new DatabaseReset(_db.OwnerConnectionString);
        await _reset.ResetAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static ICurrentTenantContext SystemTenant()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        return tenant;
    }

    private static DomainEventInterceptor Outbox(IIntegrationEventCollector? collector = null) => new(
        new FixedClock(Now),
        new EventTypeRegistry(),
        ClassificationPolicy.CreateBuilder().Build(),
        DeliveryPolicy.CreateBuilder().Build(),
        new CompositeIntegrationEventMapper(
            new ServiceCollection()
                .AddScoped<IIntegrationEventMapper, CommentEventMapper>()
                .AddScoped<IIntegrationEventMapper, CollaborationFactEventMapper>()
                .BuildServiceProvider()),
        collector ?? new IntegrationEventCollector());

    private async Task<Dictionary<string, int>> OutboxCountsAsync(Guid workspaceId)
    {
        await using var probe = _db.CreateOwnerContext(SystemTenant());
        return await probe.Set<MessagingOutboxMessage>().IgnoreQueryFilters()
            .Where(m => m.WorkspaceId == workspaceId)
            .GroupBy(m => m.MessageName)
            .ToDictionaryAsync(g => g.Key, g => g.Count());
    }

    private sealed class FixedClock(DateTimeOffset now) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow => now;
    }

    [Fact]
    public async Task APageCommentReaction_StagesOnePageFrame_ThroughTheRealHandlers_AndARepeatOrAMissingWithdrawalStagesNone()
    {
        var accountId = Guid.NewGuid();
        var authorId = Guid.NewGuid();
        var workspace = Workspace.Create(accountId, authorId, "Frame WS", $"frame-{Guid.NewGuid():N}", Now);
        var page = Page.Create(accountId, workspace.Id, "Frame page", authorId, Now);
        var pageRef = ResourceRef.Create(ResourceKind.Create("documents.page"), page.Id, workspace.Id);
        var comment = Comment.Create(accountId, workspace.Id, pageRef, "React to me", authorId, Now);
        await using (var seed = _db.CreateOwnerContext(SystemTenant()))
        {
            seed.Workspaces.Add(workspace);
            seed.Pages.Add(page);
            seed.Comments.Add(comment);
            await seed.SaveChangesAsync();
        }

        var collector = new IntegrationEventCollector();
        await using var context = _db.CreateOwnerContext(SystemTenant(), Outbox(collector));
        var request = new Mock<ICurrentRequestContext>();
        request.Setup(r => r.UserId).Returns(authorId);
        request.Setup(r => r.RequireAccountId()).Returns(accountId);
        request.Setup(r => r.RequireWorkspaceId()).Returns(workspace.Id);
        var user = new Mock<ICurrentUser>();
        user.Setup(u => u.UserId).Returns(authorId);
        var gate = new Mock<Notrelix.Application.Features.Collaboration.Abstractions.IReactionWriteLock>();
        var clock = new FixedClock(Now);
        var add = new AddPageCommentReactionCommandHandler(context, request.Object, clock, gate.Object, events: collector);
        var remove = new RemovePageCommentReactionCommandHandler(context, user.Object, clock, collector);

        async Task<int> FramesAsync()
        {
            await using var probe = _db.CreateOwnerContext(SystemTenant());
            return await probe.Set<MessagingOutboxMessage>().IgnoreQueryFilters()
                .CountAsync(m => m.WorkspaceId == workspace.Id && m.MessageName == "realtime.resource-changed" && m.ResourceId == page.Id);
        }

        await add.Handle(new AddPageCommentReactionCommand(page.Id, comment.Id, "🎉"), default);
        await context.SaveChangesAsync();
        (await FramesAsync()).Should().Be(1, "readers of the open page reread the comments");

        await add.Handle(new AddPageCommentReactionCommand(page.Id, comment.Id, "🎉"), default);
        await remove.Handle(new RemovePageCommentReactionCommand(page.Id, comment.Id, "👀"), default);
        await context.SaveChangesAsync();
        (await FramesAsync()).Should().Be(1, "a repeat and a missing withdrawal change nothing");

        await remove.Handle(new RemovePageCommentReactionCommand(page.Id, comment.Id, "🎉"), default);
        await context.SaveChangesAsync();
        (await FramesAsync()).Should().Be(2);
    }

    [Fact]
    public async Task EveryFact_IsStagedOnce_WithItsChange_AndANoOpStagesNothing()
    {
        var accountId = Guid.NewGuid();
        var authorId = Guid.NewGuid();
        var workspace = Workspace.Create(accountId, authorId, "Facts WS", $"facts-{Guid.NewGuid():N}", Now);
        var page = Page.Create(accountId, workspace.Id, "Facts page", authorId, Now);
        await using (var seed = _db.CreateOwnerContext(SystemTenant()))
        {
            seed.Workspaces.Add(workspace);
            seed.Pages.Add(page);
            await seed.SaveChangesAsync();
        }

        var pageRef = ResourceRef.Create(ResourceKind.Create("documents.page"), page.Id, workspace.Id);
        await using var context = _db.CreateOwnerContext(SystemTenant(), Outbox());
        var comment = Comment.Create(accountId, workspace.Id, pageRef, "First", authorId, Now);
        context.Comments.Add(comment);
        await context.SaveChangesAsync();

        comment.UpdateContent("First, edited", authorId, Now);
        await context.SaveChangesAsync();
        comment.UpdateContent("First, edited", authorId, Now); // same text: no fact
        comment.Resolve(authorId, Now);
        await context.SaveChangesAsync();
        comment.Resolve(authorId, Now); // already resolved: no fact
        await context.SaveChangesAsync();
        comment.Reopen(authorId, Now);
        await context.SaveChangesAsync();

        var commentRef = ResourceRef.Create(ResourceKind.Create("collaboration.comment"), comment.Id, workspace.Id);
        var reaction = Reaction.Create(accountId, workspace.Id, commentRef, authorId, Emoji.Create("👍"), Now);
        context.Reactions.Add(reaction);
        await context.SaveChangesAsync();
        reaction.Remove(Now);
        context.Reactions.Remove(reaction);
        await context.SaveChangesAsync();

        context.Attachments.Add(Attachment.Create(accountId, workspace.Id, pageRef, AttachmentType.Link,
            FileMetadata.Create("spec", 0, "text/uri-list", url: "https://example.com/spec"), authorId, Now));
        await context.SaveChangesAsync();

        comment.Delete(authorId, Now);
        await context.SaveChangesAsync();

        var counts = await OutboxCountsAsync(workspace.Id);
        foreach (var name in new[]
                 {
                     "comment.created", "comment.updated", "comment.resolved", "comment.reopened",
                     "reaction.added", "reaction.removed", "attachment.added", "comment.deleted",
                 })
        {
            counts.GetValueOrDefault(name).Should().Be(1, $"'{name}' is staged once with its change");
        }

        await using var probe = _db.CreateOwnerContext(SystemTenant());
        var resolved = await probe.Set<MessagingOutboxMessage>().IgnoreQueryFilters()
            .SingleAsync(m => m.WorkspaceId == workspace.Id && m.MessageName == "comment.resolved");
        resolved.AccountId.Should().Be(accountId);
        resolved.PayloadJson.RootElement.GetRawText().Should().Contain(page.Id.ToString()).And.Contain("documents.page");
    }
}
