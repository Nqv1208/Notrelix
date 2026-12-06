using Notrelix.Application.Common.Messaging;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Common.Realtime;
using Notrelix.Application.Features.Collaboration.Notifications.Commands.MarkInboxEntryDone;
using Notrelix.Application.Features.Collaboration.Notifications.Commands.MarkInboxEntryRead;
using Notrelix.Application.Features.Collaboration.Notifications.Commands.MarkInboxEntryUnread;
using Notrelix.Application.Features.Collaboration.Notifications.Commands.MarkWorkspaceInboxRead;
using Notrelix.Application.Features.Collaboration.Notifications.Commands.ReopenInboxEntry;
using Notrelix.Application.Features.Collaboration.Notifications.Commands.SnoozeInboxEntry;
using Notrelix.Application.Features.Collaboration.Notifications.Realtime;
using Notrelix.Application.Features.Collaboration.Public.Notifications;

namespace Notrelix.Application.Tests.Features.Collaboration.Notifications;

/// <summary>
/// UC-COL-E02: read, unread, done, reopen and snooze are written with ExecuteUpdate, which no interceptor sees, so each
/// handler announces its own change on the caller's per-user stream, and only when a row changed.
/// </summary>
public class InboxStateRealtimeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);

    private readonly Guid _me = Guid.CreateVersion7();
    private readonly Guid _account = Guid.CreateVersion7();
    private readonly Guid _workspace = Guid.CreateVersion7();
    private readonly Guid _entry = Guid.CreateVersion7();
    private readonly Mock<INotificationInbox> _inbox = new();
    private readonly Mock<ICurrentRequestContext> _request = new();
    private readonly Mock<IDateTimeProvider> _clock = new();
    private readonly List<IIntegrationEvent> _added = [];
    private readonly Mock<IIntegrationEventCollector> _events = new();

    public InboxStateRealtimeTests()
    {
        _request.Setup(r => r.UserId).Returns(_me);
        _request.Setup(r => r.RequireAccountId()).Returns(_account);
        _clock.Setup(c => c.UtcNow).Returns(Now);
        _events.Setup(e => e.Add(It.IsAny<IIntegrationEvent>())).Callback<IIntegrationEvent>(_added.Add);
    }

    private void AnnouncedOnTheCallersOwnStream()
    {
        var frame = _added.Should().ContainSingle().Subject.Should().BeOfType<RealtimeResourceChangedV1>().Subject;
        frame.StreamKey.Should().Be($"user:notifications:{_me:N}");
        frame.ChangeKind.Should().Be(InboxRealtime.ChangedEvent);
        frame.WorkspaceId.Should().Be(_workspace);
        frame.Payload.GetProperty("workspaceId").GetGuid().Should().Be(_workspace);
    }

    private Task<Result> Read() =>
        new MarkInboxEntryReadCommandHandler(_inbox.Object, _request.Object, _clock.Object, _events.Object)
            .Handle(new MarkInboxEntryReadCommand(_workspace, _entry), CancellationToken.None);

    private Task<Result> Unread() =>
        new MarkInboxEntryUnreadCommandHandler(_inbox.Object, _request.Object, _clock.Object, _events.Object)
            .Handle(new MarkInboxEntryUnreadCommand(_workspace, _entry), CancellationToken.None);

    private Task<Result> Done() =>
        new MarkInboxEntryDoneCommandHandler(_inbox.Object, _request.Object, _clock.Object, _events.Object)
            .Handle(new MarkInboxEntryDoneCommand(_workspace, _entry), CancellationToken.None);

    private Task<Result> Reopen() =>
        new ReopenInboxEntryCommandHandler(_inbox.Object, _request.Object, _clock.Object, _events.Object)
            .Handle(new ReopenInboxEntryCommand(_workspace, _entry), CancellationToken.None);

    private Task<Result> Snooze() =>
        new SnoozeInboxEntryCommandHandler(_inbox.Object, _request.Object, _clock.Object, _events.Object)
            .Handle(new SnoozeInboxEntryCommand(_workspace, _entry, Now.AddHours(3)), CancellationToken.None);

    [Fact]
    public async Task Read_Unread_Done_Reopen_And_Snooze_EachAnnounceWhenARowChanged()
    {
        var any = It.IsAny<CancellationToken>();
        _inbox.Setup(i => i.MarkReadAsync(_workspace, _me, _entry, Now, any)).ReturnsAsync(true);
        _inbox.Setup(i => i.MarkUnreadAsync(_workspace, _me, _entry, Now, any)).ReturnsAsync(true);
        _inbox.Setup(i => i.MarkDoneAsync(_workspace, _me, _entry, Now, any)).ReturnsAsync(true);
        _inbox.Setup(i => i.ReopenAsync(_workspace, _me, _entry, Now, any)).ReturnsAsync(true);
        _inbox.Setup(i => i.SnoozeAsync(_workspace, _me, _entry, Now.AddHours(3), Now, any)).ReturnsAsync(true);

        foreach (var write in new Func<Task<Result>>[] { Read, Unread, Done, Reopen, Snooze })
        {
            _added.Clear();
            (await write()).Succeeded.Should().BeTrue();
            AnnouncedOnTheCallersOwnStream();
        }
    }

    [Fact]
    public async Task AWriteThatChangedNothing_AnnouncesNothing()
    {
        // Not the caller's entry, or already in that state: the port answers false and no frame goes out.
        foreach (var write in new Func<Task<Result>>[] { Read, Unread, Done, Reopen, Snooze })
            (await write()).Succeeded.Should().BeTrue();

        _added.Should().BeEmpty();
    }

    [Fact]
    public async Task MarkAllRead_AnnouncesOnceWhenSomethingWasMarked_AndNothingWhenNothingWas()
    {
        var handler = new MarkWorkspaceInboxReadCommandHandler(_inbox.Object, _request.Object, _clock.Object, _events.Object);
        _inbox.Setup(i => i.MarkAllReadAsync(_workspace, _me, Now, It.IsAny<CancellationToken>())).ReturnsAsync(0);

        await handler.Handle(new MarkWorkspaceInboxReadCommand(_workspace), CancellationToken.None);
        _added.Should().BeEmpty();

        _inbox.Setup(i => i.MarkAllReadAsync(_workspace, _me, Now, It.IsAny<CancellationToken>())).ReturnsAsync(4);
        await handler.Handle(new MarkWorkspaceInboxReadCommand(_workspace), CancellationToken.None);
        AnnouncedOnTheCallersOwnStream();
    }
}
