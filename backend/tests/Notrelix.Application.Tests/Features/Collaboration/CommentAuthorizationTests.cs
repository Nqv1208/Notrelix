using Notrelix.Application.Common.Auditing;
using Notrelix.Domain.Common.Auditing;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Collaboration.Abstractions;
using Notrelix.Application.Features.Collaboration.Comments.Commands.DeleteComment;
using Notrelix.Application.Features.Collaboration.Comments.Commands.ReopenComment;
using Notrelix.Application.Features.Collaboration.Comments.Commands.RestoreComment;
using Notrelix.Application.Features.Collaboration.Comments.Commands.ResolveComment;
using Notrelix.Application.Features.Collaboration.Comments.Commands.UpdateComment;
using Notrelix.Application.Features.Collaboration.Comments.Services;
using Notrelix.Domain.Collaboration.Comments;
using Notrelix.Domain.Collaboration.Comments.Events;
using Notrelix.Domain.Governance.Permissions;

namespace Notrelix.Application.Tests.Features.Collaboration;

/// <summary>
/// Edit and delete belong to the comment's author while they can still see its target; resolve and reopen to the
/// thread starter or an editor of the target. No view access is the same NotFound as a missing comment.
/// </summary>
public class CommentAuthorizationTests
{
    private static readonly DateTimeOffset Now = new(2025, 1, 15, 10, 0, 0, TimeSpan.Zero);

    private readonly Guid _author = Guid.CreateVersion7();
    private readonly Guid _other = Guid.CreateVersion7();
    private readonly Guid _account = Guid.CreateVersion7();
    private readonly Guid _workspace = Guid.CreateVersion7();
    private readonly List<Comment> _rows = [];
    private readonly Mock<ICollaborationDbContext> _context = new();
    private readonly Mock<ICurrentUser> _user = new();
    private readonly Mock<IDateTimeProvider> _clock = new();
    private readonly Mock<ICommentTargetAccess> _access = new();
    private readonly Mock<IAuditService> _audit = new();
    private bool _canView = true;
    private bool _canEdit;
    private bool _canModerate;

    public CommentAuthorizationTests()
    {
        _clock.Setup(c => c.UtcNow).Returns(Now);
        _context.Setup(c => c.Comments).Returns(TestDbSet.Create(_rows).Object);
        _access.Setup(a => a.HasAsync(It.IsAny<ResourceRef>(), It.IsAny<CommentTargetRight>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ResourceRef _, CommentTargetRight right, CancellationToken _) => right switch
            {
                CommentTargetRight.View => _canView,
                CommentTargetRight.Moderate => _canModerate,
                _ => _canEdit,
            });
    }

    private Comment Thread(string kind = "work-management.board-item")
    {
        var target = ResourceRef.Create(ResourceKind.Create(kind), Guid.CreateVersion7(), _workspace);
        var comment = Comment.Create(_account, _workspace, target, "Hello", _author, Now);
        _rows.Add(comment);
        return comment;
    }

    private Comment Reply(Comment parent)
    {
        var context = ParentCommentContext.Create(_account, _workspace, parent.Id, parent.Target, false);
        var reply = Comment.CreateReply(_account, _workspace, parent.Target, "Reply", _other, Now, context);
        _rows.Add(reply);
        return reply;
    }

    private Task<Result> Run(string action, Guid actor, Guid commentId)
    {
        _user.Setup(u => u.UserId).Returns(actor);
        return action switch
        {
            "edit" => new UpdateCommentCommandHandler(_context.Object, _user.Object, _clock.Object, _access.Object).Handle(new UpdateCommentCommand(commentId, "Changed", 1), default),
            "delete" => new DeleteCommentCommandHandler(_context.Object, _user.Object, _clock.Object, _access.Object, _audit.Object).Handle(new DeleteCommentCommand(commentId, 1), default),
            "resolve" => new ResolveCommentCommandHandler(_context.Object, _user.Object, _clock.Object, _access.Object).Handle(new ResolveCommentCommand(commentId, 1), default),
            _ => new ReopenCommentCommandHandler(_context.Object, _user.Object, _clock.Object, _access.Object).Handle(new ReopenCommentCommand(commentId, 1), default),
        };
    }

    [Theory]
    [InlineData("edit")]
    [InlineData("delete")]
    public async Task Author_WhoCanViewTheTarget_MayChangeTheComment(string action)
    {
        var comment = Thread();

        (await Run(action, _author, comment.Id)).Succeeded.Should().BeTrue();

        comment.Version.Should().BeGreaterThan(1);
    }

    [Theory]
    [InlineData("edit")]
    [InlineData("delete")]
    public async Task AnotherPersonWhoCanView_EvenAnEditor_IsForbiddenWithAStableCode(string action)
    {
        _canEdit = true;
        var comment = Thread();
        var version = comment.Version;

        var act = () => Run(action, _other, comment.Id);

        (await act.Should().ThrowAsync<ForbiddenException>()).Which.Code.Should().Be(CommentAccessRules.AuthorOnlyCode);
        comment.Version.Should().Be(version);
    }

    [Theory]
    [InlineData("edit")]
    [InlineData("delete")]
    [InlineData("resolve")]
    [InlineData("reopen")]
    public async Task NoViewAccessToTheTarget_IsNotFound_EvenForTheAuthor(string action)
    {
        _canView = false;
        var comment = Thread("documents.page");

        var act = () => Run(action, _author, comment.Id);

        // Identical to what the pipeline says for a missing comment, so a hidden one cannot be told apart.
        var pipeline = new UpdateCommentCommand(comment.Id, "x", 1).Resource;
        (await act.Should().ThrowAsync<NotFoundException>()).Which.Message
            .Should().Be(new NotFoundException(pipeline.Kind.ToString(), pipeline.ResourceId).Message);
    }

    [Fact]
    public async Task AMissingComment_GivesTheSameNotFoundShapeAsAHiddenOne()
    {
        var missing = Guid.CreateVersion7();

        var act = () => Run("edit", _author, missing);

        (await act.Should().ThrowAsync<NotFoundException>()).Which.Message
            .Should().Be(new NotFoundException(new UpdateCommentCommand(missing, "x", 1).Resource.Kind.ToString(), missing).Message);
    }

    [Fact]
    public async Task Moderator_MayDeleteAnotherPersonsComment_AndTheDomainRecordsThemAsActor()
    {
        _canModerate = true;
        var comment = Thread();

        (await Run("delete", _other, comment.Id)).Succeeded.Should().BeTrue();

        comment.IsDeleted.Should().BeTrue();
        comment.DomainEvents.OfType<CommentDeletedDomainEvent>().Should().ContainSingle(e => e.DeletedBy == _other);
    }

    [Fact]
    public async Task Moderator_MayNotEditAnotherPersonsComment()
    {
        _canModerate = true;
        _canEdit = true;
        var comment = Thread();
        var version = comment.Version;

        var act = () => Run("edit", _other, comment.Id);

        (await act.Should().ThrowAsync<ForbiddenException>()).Which.Code.Should().Be(CommentAccessRules.AuthorOnlyCode);
        comment.Version.Should().Be(version);
    }

    [Fact]
    public async Task Moderator_WithoutViewOfTheTarget_IsNotFound()
    {
        _canView = false;
        _canModerate = true;
        var comment = Thread("documents.page");

        var act = () => Run("delete", _other, comment.Id);

        await act.Should().ThrowAsync<NotFoundException>();
        comment.IsDeleted.Should().BeFalse();
    }

    [Theory]
    [InlineData("resolve")]
    [InlineData("reopen")]
    public async Task ThreadStarter_MayResolveAndReopen_WithoutEditRights(string action)
    {
        var comment = Thread();
        if (action == "reopen") comment.Resolve(_author, Now);

        (await Run(action, _author, comment.Id)).Succeeded.Should().BeTrue();

        comment.CommentStatus.Should().Be(action == "resolve" ? CommentStatus.Resolved : CommentStatus.Active);
    }

    [Theory]
    [InlineData("resolve")]
    [InlineData("reopen")]
    public async Task EditorOfTheTarget_MayResolveAndReopenAnotherPersonsThread(string action)
    {
        _canEdit = true;
        var comment = Thread();
        if (action == "reopen") comment.Resolve(_author, Now);

        (await Run(action, _other, comment.Id)).Succeeded.Should().BeTrue();
    }

    [Theory]
    [InlineData("resolve")]
    [InlineData("reopen")]
    public async Task PlainCommenter_IsForbiddenFromResolvingOrReopening(string action)
    {
        var comment = Thread();
        if (action == "reopen") comment.Resolve(_author, Now);
        var status = comment.CommentStatus;

        var act = () => Run(action, _other, comment.Id);

        (await act.Should().ThrowAsync<ForbiddenException>()).Which.Code.Should().Be(CommentAccessRules.ThreadStarterOrEditorCode);
        comment.CommentStatus.Should().Be(status);
    }

    [Fact]
    public async Task TheStarterOfAThread_MayResolveWhenTheIdNamesAReply()
    {
        var parent = Thread();
        var reply = Reply(parent);

        (await Run("resolve", _author, reply.Id)).Succeeded.Should().BeTrue();
    }

    [Fact]
    public void TheWorkspaceGate_IsNoLongerOwnerOnly()
    {
        new UpdateCommentCommand(Guid.CreateVersion7(), "x", 1).Action.Should().NotBe(PermissionAction.UpdateItem);
        new DeleteCommentCommand(Guid.CreateVersion7(), 1).Action.Should().NotBe(PermissionAction.UpdateItem);
    }

    // ---- UC-COL-C02 / F07: the moderator permission and its audit fact (owner decision 2026-12-06)

    [Fact]
    public async Task ModeratorDelete_IsAudited_WithTheModeratorAsActorAndTheAuthorNamed_AndNoText()
    {
        _canModerate = true;
        var comment = Thread();

        await Run("delete", _other, comment.Id);

        _audit.Verify(a => a.RecordAsync(
            _workspace, _other, CommentModerationAudit.Deleted,
            It.Is<ResourceRef>(r => r.ResourceId == comment.Id),
            It.IsAny<AuditMetadata>(), It.IsAny<AuditSeverity>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>(),
            It.Is<AuditChange?>(c => c != null && c.SubjectId == _author && !c.After!.ToString()!.Contains("Hello"))), Times.Once);
    }

    [Fact]
    public async Task AuthorsOwnDelete_WritesNoModerationFact()
    {
        var comment = Thread();

        await Run("delete", _author, comment.Id);

        _audit.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ARefusedDelete_WritesNoFact()
    {
        var comment = Thread();

        var act = () => Run("delete", _other, comment.Id);

        await act.Should().ThrowAsync<ForbiddenException>();
        _audit.VerifyNoOtherCalls();
    }

    private Task<Result> Restore(Guid actor, Guid commentId, DateTimeOffset? at = null)
    {
        _user.Setup(u => u.UserId).Returns(actor);
        if (at is { } when) _clock.Setup(c => c.UtcNow).Returns(when);
        return new RestoreCommentCommandHandler(new InMemoryCommentTombstones(_rows), _user.Object, _clock.Object, _access.Object, _audit.Object)
            .Handle(new RestoreCommentCommand(commentId), default);
    }

    [Fact]
    public async Task Author_UndoesTheirOwnDelete_WithinTheWindow_WithoutAFact()
    {
        var comment = Thread();
        comment.Delete(_author, Now);

        (await Restore(_author, comment.Id, Now.AddSeconds(8))).Succeeded.Should().BeTrue();

        comment.IsDeleted.Should().BeFalse();
        _audit.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Author_CannotRestoreAfterTheWindow()
    {
        var comment = Thread();
        comment.Delete(_author, Now);

        var act = () => Restore(_author, comment.Id, Now.Add(RestoreCommentCommandHandler.AuthorUndoWindow).AddSeconds(1));

        await act.Should().ThrowAsync<ForbiddenException>();
        comment.IsDeleted.Should().BeTrue();
    }

    [Fact]
    public async Task Author_CannotUndoADeleteAModeratorMade()
    {
        var comment = Thread();
        comment.Delete(_other, Now);

        var act = () => Restore(_author, comment.Id, Now.AddSeconds(5));

        await act.Should().ThrowAsync<ForbiddenException>();
        comment.IsDeleted.Should().BeTrue();
    }

    [Fact]
    public async Task Moderator_RestoresAnyComment_AndItIsAudited()
    {
        _canModerate = true;
        var comment = Thread();
        comment.Delete(_author, Now);

        (await Restore(_other, comment.Id, Now.AddDays(3))).Succeeded.Should().BeTrue();

        comment.IsDeleted.Should().BeFalse();
        _audit.Verify(a => a.RecordAsync(_workspace, _other, CommentModerationAudit.Restored, It.IsAny<ResourceRef>(),
            It.IsAny<AuditMetadata>(), It.IsAny<AuditSeverity>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>(), It.IsAny<AuditChange?>()), Times.Once);
    }

    [Fact]
    public async Task APersonWhoIsNotAModerator_CannotRestoreSomeoneElsesComment()
    {
        var comment = Thread();
        comment.Delete(_author, Now);

        var act = () => Restore(_other, comment.Id, Now.AddSeconds(5));

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task RestoringALiveOrMissingComment_IsNotFound_AndNoViewIsTheSameNotFound()
    {
        var live = Thread();
        (await FluentActions.Awaiting(() => Restore(_author, live.Id)).Should().ThrowAsync<NotFoundException>()).And.Should().NotBeNull();

        _canView = false;
        var hidden = Thread("documents.page");
        hidden.Delete(_author, Now);
        await FluentActions.Awaiting(() => Restore(_author, hidden.Id, Now.AddSeconds(1))).Should().ThrowAsync<NotFoundException>();
        hidden.IsDeleted.Should().BeTrue();
    }
}
