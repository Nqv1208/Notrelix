using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Notrelix.Application.Common.Context;
using Notrelix.Application.Common.Tenancy;
using Notrelix.Application.Features.Identity.Public.DeliveryAddresses;
using Notrelix.Application.Features.Identity.Public.Queries;
using Notrelix.Domain.Collaboration.Preferences;
using Notrelix.Infrastructure.Configuration;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Notifications;
using Notrelix.Infrastructure.Data.Projections.Search;
using Notrelix.Infrastructure.Notifications.NotificationEmail;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Infrastructure.Tests.Notifications;

/// <summary>
/// one email per notification when the recipient's email cell for its type is on. A repeated pass queues nothing more, the
/// preference decides (mention on by default, watching off by default, a person's own choice wins), and nothing goes for a notification that
/// was read first, a chat notification (it has its own digest), a person without an address, or a notification older than the maximum age.
/// Every row ends settled, so a later pass looks at none of them again.
/// </summary>
public sealed class NotificationEmailComposerTests
{
    private static readonly Guid Account = Guid.NewGuid();
    private static readonly Guid Workspace = Guid.NewGuid();
    private static readonly Guid Quan = Guid.NewGuid();
    private static readonly Guid Ha = Guid.NewGuid();
    private static readonly Guid Guest = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 3, 40, 0, TimeSpan.Zero);
    private static readonly TimeSpan MaxAge = TimeSpan.FromHours(24);

    private readonly ApplicationDbContext _context = CreateContext();
    private readonly Mock<IActorLookupService> _actors = new();
    private readonly Mock<IIdentityUserFacts> _identity = new();
    private readonly Mock<IMemberDeliveryAddresses> _addresses = new();

    public NotificationEmailComposerTests()
    {
        _actors.Setup(a => a.FindManyAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ActorSnapshot(Quan, "Trần Minh Quân", null)]);
        _identity.Setup(i => i.FindLocaleAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync("vi");
        _addresses.Setup(a => a.FindAsync(Workspace, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, IReadOnlyCollection<Guid> ids, CancellationToken _) =>
                ids.Where(id => id == Ha).ToDictionary(id => id, _ => "ha@example.test"));
    }

    private NotificationEmailComposer Composer() => new(
        _context, _actors.Object, _identity.Object, _addresses.Object,
        Microsoft.Extensions.Options.Options.Create(new FrontendOptions { AppBaseUrl = new Uri("https://app.test/") }),
        new NotificationQuietHoursGate(_context, _identity.Object),
        NullLogger<NotificationEmailComposer>.Instance);

    private Task<NotificationEmailRunResult> Run() => Composer().RunAsync(200, MaxAge, Now, CancellationToken.None);

    private async Task<NotificationRecipientRecord> Notify(
        Guid recipient,
        string type = NotificationTypes.MentionProducedType,
        DateTimeOffset? at = null,
        string sourceContext = "collaboration",
        Action<NotificationRecipientRecord>? before = null)
    {
        var when = at ?? Now.AddMinutes(-1);
        var item = NotificationItemRecord.Create(
            Account, Workspace, sourceContext, type, NotificationSeverity.Info, "You were mentioned", when,
            actorUserId: Quan, body: "@Nguyễn Thu Hà chị xem giúp file đối chiếu công nợ đầu kỳ nhé.");
        var row = NotificationRecipientRecord.Create(Account, item.Id, Workspace, recipient, when);
        before?.Invoke(row);
        _context.NotificationItems.Add(item);
        _context.NotificationRecipients.Add(row);
        await _context.SaveChangesAsync();
        return row;
    }

    private async Task Prefer(Guid person, string type, bool email)
    {
        _context.NotificationPreferenceSets.Add(
            NotificationPreferenceSet.Create(person, [new NotificationPreferenceChange(type, NotificationChannels.Email, email)], Now)!);
        foreach (var tracked in _context.ChangeTracker.Entries())
        {
            if (tracked.Metadata.FindProperty("QuietHoursJson") is not null)
                tracked.Property("QuietHoursJson").CurrentValue = JsonDocument.Parse("{}");
        }

        await _context.SaveChangesAsync();
    }

    private Task<List<EmailOutboxMessage>> Mails() => _context.EmailOutboxMessages.AsNoTracking().ToListAsync();

    private async Task<bool> Settled(Guid rowId) =>
        (await _context.NotificationRecipients.AsNoTracking().SingleAsync(r => r.Id == rowId)).EmailHandledAt is not null;

    [Fact]
    public async Task AMentionIsOneEmail_AndARepeatedPassQueuesNoSecond_UCCOLD13()
    {
        var row = await Notify(Ha);

        var first = await Run();
        var second = await Run();

        var mail = Assert.Single(await Mails());
        Assert.Equal(1, first.Queued);
        Assert.Equal(0, second.Looked);
        Assert.Equal(NotificationEmailComposer.DeduplicationKey(row.Id), mail.DeduplicationKey);
        Assert.Equal("ha@example.test", mail.RecipientEmail);
        Assert.Equal("Trần Minh Quân nhắc đến bạn", mail.Subject);
        Assert.Contains("đối chiếu công nợ đầu kỳ", mail.BodyText);
        Assert.Contains($"https://app.test/workspaces/{Workspace}/inbox", mail.BodyText);
        Assert.Contains($"https://app.test/workspaces/{Workspace}/account/notifications", mail.BodyText);
        Assert.True(await Settled(row.Id));
    }

    [Fact]
    public async Task APersonWhoTurnedMentionEmailOff_GetsNoEmail_UCCOLD13()
    {
        await Prefer(Ha, NotificationTypes.Mention, email: false);
        var row = await Notify(Ha);

        var result = await Run();

        Assert.Empty(await Mails());
        Assert.Equal(1, result.Settled);
        Assert.True(await Settled(row.Id));
    }

    [Fact]
    public async Task WatchingIsOffByDefault_AndOnWhenThePersonTurnsItOn_UCCOLD13()
    {
        await Notify(Ha, NotificationTypes.ItemCommentedProducedType);
        await Run();
        Assert.Empty(await Mails());

        await Prefer(Ha, NotificationTypes.Watching, email: true);
        await Notify(Ha, NotificationTypes.ItemCommentedProducedType);
        await Run();
        Assert.Equal("Trần Minh Quân bình luận trong một việc bạn theo dõi", Assert.Single(await Mails()).Subject);
    }

    [Fact]
    public async Task ReadFirst_Chat_NoAddress_OrTooOld_SendNothing_AndAreSettled_UCCOLD13()
    {
        var read = await Notify(Ha, before: r => r.MarkAsRead(Now.AddSeconds(-30)));
        var chat = await Notify(Ha, NotificationTypes.ChatMentionProducedType, sourceContext: "chat");
        var guest = await Notify(Guest);
        var old = await Notify(Ha, at: Now - MaxAge - TimeSpan.FromMinutes(1));

        var result = await Run();

        Assert.Empty(await Mails());
        Assert.Equal(4, result.Settled);
        foreach (var row in new[] { read, chat, guest, old })
            Assert.True(await Settled(row.Id));
    }

    [Fact]
    public async Task AnEmailThatCannotBeQueued_IsSettled_AndThePassGoesOn_UCCOLD13()
    {
        var broken = Guid.NewGuid();
        _addresses.Setup(a => a.FindAsync(Workspace, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, IReadOnlyCollection<Guid> ids, CancellationToken _) => ids
                .Where(id => id == Ha || id == broken)
                .ToDictionary(id => id, id => id == Ha ? "ha@example.test" : " "));
        var bad = await Notify(broken, at: Now.AddMinutes(-2));
        var good = await Notify(Ha);

        var result = await Run();

        Assert.Equal("ha@example.test", Assert.Single(await Mails()).RecipientEmail);
        Assert.Equal(1, result.Queued);
        Assert.Equal(1, result.Settled);
        Assert.True(await Settled(bad.Id));
        Assert.True(await Settled(good.Id));
    }

    [Fact]
    public async Task InsideQuietHours_TheEmailWaits_AndGoesWhenTheWindowEnds_UCCOLG13()
    {
        // 03:40 UTC is 10:40 in Hanoi; a 10:00-11:00 window every day holds the mail until 11:00.
        _identity.Setup(i => i.FindTimezonesAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, string> { [Ha] = "Asia/Ho_Chi_Minh" });
        _context.NotificationPreferenceSets.Add(NotificationPreferenceSet.Create(
            Ha, [], Now, new NotificationQuietHours(true, new TimeOnly(10, 0), new TimeOnly(11, 0), NotificationQuietHours.EveryDay))!);
        await _context.SaveChangesAsync();
        var row = await Notify(Ha);

        var held = await Run();
        Assert.Equal(0, held.Looked);
        Assert.Empty(await Mails());
        Assert.False(await Settled(row.Id));

        var after = await Composer().RunAsync(200, MaxAge, Now.AddMinutes(25), CancellationToken.None);
        Assert.Equal(1, after.Queued);
        Assert.Single(await Mails());
    }

    [Fact]
    public async Task WhilePaused_TheEmailWaits_AndGoesWhenThePauseEnds_UCCOLG13()
    {
        _context.NotificationPreferenceSets.Add(NotificationPreferenceSet.Create(
            Ha, [], Now, pause: new NotificationPause(Now.AddMinutes(20)))!);
        await _context.SaveChangesAsync();
        var row = await Notify(Ha);

        var held = await Run();
        Assert.Equal(0, held.Looked);
        Assert.Empty(await Mails());
        Assert.False(await Settled(row.Id), "the in-app entry exists and the mail is not settled");

        var after = await Composer().RunAsync(200, MaxAge, Now.AddMinutes(25), CancellationToken.None);
        Assert.Equal(1, after.Queued);
        Assert.Single(await Mails());
    }

    private static ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        return new EmailTestContext(options, tenant);
    }

    private sealed class EmailTestContext(DbContextOptions<ApplicationDbContext> options, ICurrentTenantContext tenant)
        : ApplicationDbContext(options, tenant)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Ignore<SearchDocumentRecord>();
        }
    }
}
