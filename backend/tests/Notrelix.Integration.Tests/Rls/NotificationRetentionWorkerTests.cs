using Microsoft.Extensions.DependencyInjection;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Notifications;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// UC-COL-F06 on the real stack, over the worker connection: an Inbox entry read 181 days ago and one that arrived
/// 366 days ago go, an unread entry of 200 days and one read yesterday stay, and a notification nobody holds any
/// more goes with its last entry (Lead decision L10).
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class NotificationRetentionWorkerTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;

    public NotificationRetentionWorkerTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "inbox-retention@example.com", "Inbx", "hash");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<string> OwnerScalarAsync(string sql)
    {
        await using var c = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await c.OpenAsync();
        await using var command = new NpgsqlCommand(sql, c);
        return Convert.ToString(await command.ExecuteScalarAsync()) ?? "";
    }

    [Fact]
    public async Task OldReadAndVeryOldEntriesGo_UnreadAndRecentStay_AndAnOrphanNotificationGoes()
    {
        var now = DateTimeOffset.UtcNow;
        var user = _a.User.Id;
        var system = new FakeCurrentTenantContext();
        system.SetSystem();

        NotificationItemRecord Item(string title, DateTimeOffset at) => NotificationItemRecord.Create(
            _a.AccountId, _a.WorkspaceId, "collaboration", "mention.created", NotificationSeverity.Info, title, at);

        var readLongAgo = Item("read long ago", now.AddDays(-200));
        var veryOld = Item("very old", now.AddDays(-366));
        var unread = Item("unread", now.AddDays(-200));
        var readYesterday = Item("read yesterday", now.AddDays(-200));
        await using (var ctx = _fixture.CreateOwnerContext(system))
        {
            ctx.NotificationItems.AddRange(readLongAgo, veryOld, unread, readYesterday);
            var r1 = NotificationRecipientRecord.Create(_a.AccountId, readLongAgo.Id, _a.WorkspaceId, user, now.AddDays(-200));
            r1.MarkAsRead(now.AddDays(-181));
            var r2 = NotificationRecipientRecord.Create(_a.AccountId, veryOld.Id, _a.WorkspaceId, user, now.AddDays(-366));
            var r3 = NotificationRecipientRecord.Create(_a.AccountId, unread.Id, _a.WorkspaceId, user, now.AddDays(-200));
            var r4 = NotificationRecipientRecord.Create(_a.AccountId, readYesterday.Id, _a.WorkspaceId, user, now.AddDays(-200));
            r4.MarkAsRead(now.AddDays(-1));
            ctx.NotificationRecipients.AddRange(r1, r2, r3, r4);
            await ctx.SaveChangesAsync();
        }

        // The hosted loop would sweep at host start; the test runs one pass itself.
        using var factory = AppRoleHost.CreateFactory(
            _fixture, _fixture.AppConnectionString,
            new Dictionary<string, string?> { ["Collaboration:Notifications:Retention:Enabled"] = "false" });
        await using var scope = factory.Services.GetRequiredService<IServiceScopeFactory>().CreateWorkerAsyncScope();
        var type = typeof(Notrelix.Infrastructure.BackgroundJobs.NotificationRetentionOptions).Assembly
            .GetType("Notrelix.Infrastructure.BackgroundJobs.NotificationRetentionSweeper")!;
        var sweeper = scope.ServiceProvider.GetRequiredService(type);
        var run = () => (Task<(int, int)>)type.GetMethod("RunOnceAsync")!.Invoke(sweeper, [CancellationToken.None])!;

        (await run()).Should().Be((2, 2), "the entry read 181 days ago and the one from 366 days ago, with their notifications");
        (await OwnerScalarAsync("SELECT string_agg(title, ',' ORDER BY title) FROM notifications.notification_items"))
            .Should().Be("read yesterday,unread");
        (await OwnerScalarAsync("SELECT count(*) FROM notifications.notification_recipients")).Should().Be("2");
        (await run()).Should().Be((0, 0), "a second pass finds nothing");
    }
}
