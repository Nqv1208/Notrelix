using Notrelix.Application.Common.Messaging;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Common.Realtime;
using Notrelix.Application.Features.Collaboration.Abstractions;
using Notrelix.Application.Features.Collaboration.Comments.Commands.CreateComment;
using Notrelix.Application.Features.Collaboration.RateLimits;
using Notrelix.Application.Features.Collaboration.Reactions.Commands.AddPageCommentReaction;
using Notrelix.Application.Features.Collaboration.Reactions.Commands.RemovePageCommentReaction;
using Notrelix.Domain.Collaboration.Comments;
using Notrelix.Domain.Collaboration.Reactions;

namespace Notrelix.Application.Tests.Features.Collaboration;

/// <summary>
/// UC-COL-A11: reactions on a page comment behave as on an item comment (UC-COL-A09): the same permission as
/// commenting on the page, the same palette, idempotent toggles, and a comment id cannot borrow another page.
/// </summary>
public class PageCommentReactionTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 10, 0, 0, TimeSpan.Zero);

    private readonly Guid _me = Guid.CreateVersion7();
    private readonly Guid _other = Guid.CreateVersion7();
    private readonly Guid _account = Guid.CreateVersion7();
    private readonly Guid _workspace = Guid.CreateVersion7();
    private readonly Guid _page = Guid.CreateVersion7();
    private readonly List<Comment> _comments = [];
    private readonly List<Reaction> _reactions = [];
    private readonly Mock<ICollaborationDbContext> _context = new();
    private readonly Mock<ICurrentRequestContext> _request = new();
    private readonly Mock<ICurrentUser> _user = new();
    private readonly Mock<IDateTimeProvider> _clock = new();
    private readonly Mock<IReactionWriteLock> _reactionLock = new();
    private readonly Mock<IIntegrationEventCollector> _events = new();

    public PageCommentReactionTests()
    {
        _request.Setup(r => r.UserId).Returns(_me);
        _request.Setup(r => r.RequireAccountId()).Returns(_account);
        _request.Setup(r => r.RequireWorkspaceId()).Returns(_workspace);
        _user.Setup(u => u.UserId).Returns(_me);
        _clock.Setup(c => c.UtcNow).Returns(Now);
        _context.Setup(c => c.Comments).Returns(TestDbSet.Create(_comments).Object);
        _context.Setup(c => c.Reactions).Returns(TestDbSet.Create(_reactions).Object);
    }

    private Comment On(string kind, Guid resourceId)
    {
        var comment = Comment.Create(_account, _workspace, ResourceRef.Create(ResourceKind.Create(kind), resourceId, _workspace), "Hello", _other, Now);
        _comments.Add(comment);
        return comment;
    }

    private Comment OnPage(Guid? page = null) => On("documents.page", page ?? _page);

    private void Holds(Comment comment, Guid user, string emoji) =>
        _reactions.Add(Reaction.Create(_account, _workspace,
            ResourceRef.Create(ResourceKind.Create("collaboration.comment"), comment.Id, _workspace), user, Emoji.Create(emoji), Now));

    private Task<Result> Add(Guid commentId, string emoji, ICollaborationRateLimiter? limits = null) =>
        new AddPageCommentReactionCommandHandler(_context.Object, _request.Object, _clock.Object, _reactionLock.Object, limits, _events.Object)
            .Handle(new AddPageCommentReactionCommand(_page, commentId, emoji), CancellationToken.None);

    private Task<Result> Remove(Guid commentId, string emoji) =>
        new RemovePageCommentReactionCommandHandler(_context.Object, _user.Object, _clock.Object, _events.Object)
            .Handle(new RemovePageCommentReactionCommand(_page, commentId, emoji), CancellationToken.None);

    [Fact]
    public async Task Adding_stores_one_reaction_on_the_comment_and_a_repeat_adds_nothing()
    {
        var comment = OnPage();

        (await Add(comment.Id, "🎉")).Succeeded.Should().BeTrue();
        _reactions.Should().ContainSingle(r => r.UserId == _me && r.Target.ResourceId == comment.Id && r.Emoji.Code == "🎉");

        (await Add(comment.Id, "🎉")).Succeeded.Should().BeTrue();
        _reactions.Should().ContainSingle("a reaction the person holds is a no-op");
        _reactionLock.Verify(l => l.AcquireAsync(comment.Id, _me, "🎉", It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task Removing_takes_only_the_callers_own_and_a_missing_one_is_a_no_op()
    {
        var comment = OnPage();
        Holds(comment, _me, "👍");
        Holds(comment, _other, "👍");

        (await Remove(comment.Id, "👍")).Succeeded.Should().BeTrue();
        (await Remove(comment.Id, "👀")).Succeeded.Should().BeTrue();

        _reactions.Should().ContainSingle().Which.UserId.Should().Be(_other);
    }

    [Fact]
    public async Task A_change_of_reactions_tells_the_open_page_and_a_no_op_does_not()
    {
        var comment = OnPage();
        Holds(comment, _me, "👍");

        await Add(comment.Id, "👍");
        await Remove(comment.Id, "👀");
        _events.Verify(e => e.Add(It.IsAny<IIntegrationEvent>()), Times.Never, "a repeat and a missing reaction change nothing");

        await Add(comment.Id, "🎉");
        await Remove(comment.Id, "👍");
        _events.Invocations.Select(i => i.Arguments[0]).Should().HaveCount(2)
            .And.AllSatisfy(e => e.Should().BeOfType<RealtimeResourceChangedV1>().Which.Should().Match<RealtimeResourceChangedV1>(f => f.ResourceId == _page && f.ChangeKind == "page.changed"));
    }

    [Fact]
    public async Task A_comment_on_another_page_or_on_an_item_is_not_found()
    {
        var elsewhere = OnPage(Guid.CreateVersion7());
        var onItem = On("work-management.board-item", _page);

        await FluentActions.Invoking(() => Add(elsewhere.Id, "👍")).Should().ThrowAsync<NotFoundException>();
        await FluentActions.Invoking(() => Add(onItem.Id, "👍")).Should().ThrowAsync<NotFoundException>(
            "the id of the page cannot reach an item's comment");
        await FluentActions.Invoking(() => Remove(elsewhere.Id, "👍")).Should().ThrowAsync<NotFoundException>();
        _reactions.Should().BeEmpty();
    }

    [Fact]
    public async Task A_deleted_comment_takes_no_reaction()
    {
        var comment = OnPage();
        comment.Delete(_other, Now);

        await FluentActions.Invoking(() => Add(comment.Id, "👍")).Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Over_the_limit_a_reaction_is_refused_and_nothing_is_stored()
    {
        var comment = OnPage();
        var limiter = new Mock<ICollaborationRateLimiter>();
        limiter.Setup(l => l.RequireAsync(CollaborationRateLimitPolicy.React, _workspace, _me, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TooManyRequestsException("Too many requests.", CollaborationRateLimiter.RuleCode, TimeSpan.FromSeconds(30)));

        await FluentActions.Invoking(() => Add(comment.Id, "👍", limiter.Object)).Should().ThrowAsync<TooManyRequestsException>();
        _reactions.Should().BeEmpty();
    }

    [Theory]
    [InlineData("🚀", true)]
    [InlineData("😡", false)]
    [InlineData("", false)]
    public void Only_the_palette_is_accepted(string emoji, bool valid)
    {
        new AddPageCommentReactionCommandValidator().Validate(new AddPageCommentReactionCommand(_page, Guid.NewGuid(), emoji)).IsValid.Should().Be(valid);
        new RemovePageCommentReactionCommandValidator().Validate(new RemovePageCommentReactionCommand(_page, Guid.NewGuid(), emoji)).IsValid.Should().Be(valid);
    }

    [Fact]
    public void Reacting_needs_the_same_permission_as_commenting_on_the_page()
    {
        var comment = CreateCommentCommand.ForPage(_page, "Hello", null);
        foreach (IRequirePermission reaction in new IRequirePermission[]
                 {
                     new AddPageCommentReactionCommand(_page, Guid.NewGuid(), "👍"),
                     new RemovePageCommentReactionCommand(_page, Guid.NewGuid(), "👍"),
                 })
        {
            reaction.Action.Should().Be(comment.Action);
            reaction.Resource.Kind.Should().Be(comment.Resource.Kind);
            reaction.Resource.ResourceId.Should().Be(comment.Resource.ResourceId);
        }
    }
}
