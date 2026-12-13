using Microsoft.EntityFrameworkCore;
using Notrelix.Application.Common.Context;
using Notrelix.Application.Features.Collaboration.Public.Watchers;
using Notrelix.Application.Features.Governance.Public.Visibility;
using Notrelix.Application.Features.WorkManagement.Public.ItemNotifications;
using Notrelix.Domain.Collaboration.Preferences;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Projections.Search;
using Notrelix.Infrastructure.Messaging.Consumers.Collaboration;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Infrastructure.Tests.Messaging.Consumers;

/// <summary>
/// UC-PLT-C03: a consumer acts as the worker, never as the person named in the envelope, and it asks the
/// current rights at each attempt. A message whose first attempt failed and whose recipient lost the Board
/// before the retry does not reach that recipient.
/// </summary>
public sealed class ConsumerRetryAuthorityTests
{
    private static readonly Guid Account = Guid.NewGuid();
    private static readonly Guid Workspace = Guid.NewGuid();
    private static readonly Guid Board = Guid.NewGuid();
    private static readonly Guid Item = Guid.NewGuid();
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly Guid Stays = Guid.NewGuid();
    private static readonly Guid Removed = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ARetryAfterTheRecipientLostTheBoard_DoesNotNotifyThem_AndStillNotifiesTheOthers()
    {
        var removedHasAccess = true;
        var failFirstRead = true;
        var (context, notifier) = Build(user =>
        {
            if (failFirstRead) { failFirstRead = false; throw new TimeoutException("first attempt failed"); }
            return user == Removed && !removedHasAccess ? [] : [Board];
        });
        var message = Guid.NewGuid();

        var first = () => Notify(notifier, message);
        await first.Should().ThrowAsync<TimeoutException>();
        context.NotificationRecipients.Should().BeEmpty("the failed attempt wrote nothing");

        removedHasAccess = false; // the person is removed between the attempt and its retry
        await Notify(notifier, message);

        var recipients = await context.NotificationRecipients.Select(r => r.RecipientUserId).ToListAsync();
        recipients.Should().BeEquivalentTo([Stays], "the retry re-checks the Board and the removed person is dropped");
    }

    [Fact]
    public async Task TheActorOfTheEnvelope_IsNeverARecipientByVirtueOfBeingTheActor()
    {
        var (context, notifier) = Build(_ => [Board]);

        await Notify(notifier, Guid.NewGuid());

        context.NotificationRecipients.Should().NotContain(r => r.RecipientUserId == Actor);
    }

    private static Task Notify(ItemFollowerNotifier notifier, Guid message) =>
        notifier.NotifyFollowersAsync(Account, Workspace, Item, Actor, message,
            NotificationTypes.ItemAssignedProducedType, "Changed", null, [], Now, CancellationToken.None);

    private static (ApplicationDbContext Context, ItemFollowerNotifier Notifier) Build(Func<Guid, Guid[]> visibleBoards)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        var context = new TestContext(options, tenant);

        var work = new Mock<IWorkItemNotificationFacts>();
        work.Setup(w => w.FindAsync(Workspace, Item, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WorkItemNotificationFacts(Board, "Item", false, null));
        var visibility = new Mock<IResourceVisibility>();
        visibility.Setup(v => v.VisibleBoardIdsAsync(Workspace, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, Guid user, CancellationToken _) => visibleBoards(user));
        var followers = new Mock<IResourceFollowers>();
        followers.Setup(f => f.FollowerIdsAsync(ItemFollowerNotifier.BoardItemKind, Item, It.IsAny<CancellationToken>()))
            .ReturnsAsync([Actor, Stays, Removed]);

        return (context, new ItemFollowerNotifier(context, context, followers.Object, new ItemAudience(work.Object, visibility.Object)));
    }

    private sealed class TestContext(DbContextOptions<ApplicationDbContext> options, ICurrentTenantContext tenant)
        : ApplicationDbContext(options, tenant)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Ignore<SearchDocumentRecord>();
        }
    }
}
