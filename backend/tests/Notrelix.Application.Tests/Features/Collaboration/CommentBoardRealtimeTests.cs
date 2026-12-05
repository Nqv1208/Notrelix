using Notrelix.Application.Common.Messaging;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Common.Realtime;
using Notrelix.Application.Features.Collaboration.Attachments.Commands.CreateBoardItemAttachment;
using Notrelix.Application.Features.Collaboration.Attachments.Commands.DeleteAttachment;
using Notrelix.Application.Features.Collaboration.Attachments.Commands.UploadBoardItemAttachment;
using Notrelix.Application.Features.Collaboration.Comments.Commands.CreateComment;
using Notrelix.Application.Features.Collaboration.Comments.Commands.DeleteComment;
using Notrelix.Application.Features.Collaboration.Comments.Commands.ReopenComment;
using Notrelix.Application.Features.Collaboration.Comments.Commands.ResolveComment;
using Notrelix.Application.Features.Collaboration.Comments.Commands.UpdateComment;
using Notrelix.Application.Features.Collaboration.Reactions.Commands.AddReaction;
using Notrelix.Application.Features.Collaboration.Reactions.Commands.RemoveReaction;
using Notrelix.Application.Features.WorkManagement.Ports.Realtime;
using Notrelix.Application.Features.WorkManagement.Public.BoardRealtime;
using Notrelix.Application.Features.WorkManagement.Realtime;

namespace Notrelix.Application.Tests.Features.Collaboration;

/// <summary>
/// UC-COL-E01: an item comment announces itself on its Board's stream, so the other people on the open item refetch.
/// A page comment never does (pages have their own stream, fed by the page interceptor).
/// </summary>
public class CommentBoardRealtimeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);

    private readonly Guid _board = Guid.CreateVersion7();
    private readonly Guid _item = Guid.CreateVersion7();
    private readonly Guid _page = Guid.CreateVersion7();
    private readonly List<IIntegrationEvent> _added = [];
    private readonly Mock<IIntegrationEventCollector> _events = new();
    private readonly Mock<IBoardRealtimeScopeFacts> _scope = new();
    private readonly Mock<IExecutionContextReader> _context = new();
    private readonly Mock<IDateTimeProvider> _clock = new();

    public CommentBoardRealtimeTests()
    {
        _events.Setup(e => e.Add(It.IsAny<IIntegrationEvent>())).Callback<IIntegrationEvent>(_added.Add);
        _clock.Setup(c => c.UtcNow).Returns(Now);
        _scope.Setup(s => s.HasPendingChanges()).Returns(true);
        // Work Management resolves a board item to its Board; a page is no Board child.
        _scope.Setup(s => s.ResolveBoardIdAsync("work-management.board-item", _item, It.IsAny<CancellationToken>())).ReturnsAsync(_board);
        _scope.Setup(s => s.ResolveBoardIdAsync("documents.page", _page, It.IsAny<CancellationToken>())).ReturnsAsync((Guid?)null);
    }

    private BoardRealtimeNotifier Notifier() => new(_scope.Object, _events.Object, _context.Object, _clock.Object);

    [Fact]
    public async Task AnItemComment_AnnouncesOnItsBoardStream()
    {
        var command = CreateCommentCommand.ForBoardItem(_item, "hello", null);

        await Notifier().NotifyAsync(command, Result<Guid>.Success(Guid.NewGuid()), CancellationToken.None);

        var frame = _added.Should().ContainSingle().Subject.Should().BeOfType<RealtimeResourceChangedV1>().Subject;
        frame.StreamKey.Should().Be($"board:Board:{_board:N}");
        frame.ChangeKind.Should().Be("CreateComment");
    }

    [Fact]
    public async Task APageComment_AnnouncesNothingOnAnyBoard()
    {
        var command = CreateCommentCommand.ForPage(_page, "hello", null);

        await Notifier().NotifyAsync(command, Result<Guid>.Success(Guid.NewGuid()), CancellationToken.None);

        _added.Should().BeEmpty();
    }

    [Fact]
    public async Task ARefusedComment_AnnouncesNothing()
    {
        var command = CreateCommentCommand.ForBoardItem(_item, "hello", null);

        await Notifier().NotifyAsync(command, Result<Guid>.Failure("no"), CancellationToken.None);

        _added.Should().BeEmpty();
    }

    [Theory]
    [InlineData(typeof(CreateCommentCommandHandler))]
    [InlineData(typeof(UpdateCommentCommandHandler))]
    [InlineData(typeof(DeleteCommentCommandHandler))]
    [InlineData(typeof(ResolveCommentCommandHandler))]
    [InlineData(typeof(ReopenCommentCommandHandler))]
    [InlineData(typeof(AddReactionCommandHandler))]
    [InlineData(typeof(RemoveReactionCommandHandler))]
    [InlineData(typeof(CreateBoardItemAttachmentCommandHandler))]
    [InlineData(typeof(UploadBoardItemAttachmentCommandHandler))]
    [InlineData(typeof(DeleteAttachmentCommandHandler))]
    public void EveryCommentReactionAndAttachmentWrite_TakesTheBoardNotifier(Type handler) =>
        handler.GetConstructors().Single().GetParameters()
            .Should().Contain(p => p.ParameterType == typeof(IBoardRealtimeNotifier));
}
