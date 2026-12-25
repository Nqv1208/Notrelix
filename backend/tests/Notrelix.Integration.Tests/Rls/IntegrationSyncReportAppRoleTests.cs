using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Integrations;
using Notrelix.Domain.Integrations.Calendar;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Domain.Integrations.Webhooks;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The integration sync health report on the application role over real PostgreSQL: finished and failed deliveries per connection
/// and the days since the last success, a delivery that never finished or is older than the window is not counted, a calendar
/// connection has no count (null, not zero) but shows its last good sync and its failed last run, a disconnected connection is
/// gone, nothing secret is in the answer, a Member is refused, and another workspace's connections never show.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class IntegrationSyncReportAppRoleTests : IAsyncLifetime
{
    private const string Address = "https://hooks.example.test/address-with-token";
    private const string SecretReference = "opaque-sync-report-reference";
    private const string ErrorText = "the receiver said no";
    private static readonly HttpStatusCode[] Refusals = [HttpStatusCode.Forbidden, HttpStatusCode.NotFound];
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly DateTimeOffset LongAgo = Now.AddDays(-7 * 30);

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private User _member = null!;
    private Guid _webhook;
    private Guid _calendar;
    private Guid _otherWebhook;
    private WebApplicationFactory<Program>? _factory;

    public IntegrationSyncReportAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    private WebApplicationFactory<Program> Factory => _factory ??= AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "sync-report-a@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "sync-report-b@example.com", "Bbb", "hash");
        _member = await AppRoleMembers.AddAsync(_fixture, _a, "Mem", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");

        // Two days without a success: the last delivery that got through is two days old and later ones failed.
        var webhook = Connection(_a, IntegrationProvider.Webhook, LongAgo);
        webhook.RecordSuccess(Now.AddDays(-2).AddMinutes(-5));
        webhook.RecordFailure(ErrorText, Now.AddHours(-1));
        var disconnected = Connection(_a, IntegrationProvider.Webhook, LongAgo.AddMinutes(1));
        disconnected.Disconnect(_a.User.Id, Now);
        var calendar = Connection(_a, IntegrationProvider.Google, LongAgo.AddMinutes(2));
        var otherWebhook = Connection(_b, IntegrationProvider.Webhook, LongAgo);

        var good = Binding(calendar);
        var goodRun = Guid.NewGuid();
        good.TryBeginSync(goodRun, Now.AddDays(-1).AddMinutes(-6), TimeSpan.FromMinutes(10));
        good.CompleteSync(goodRun, 3, Now.AddDays(-1).AddMinutes(-5));
        var failing = Binding(calendar);
        var failedRun = Guid.NewGuid();
        failing.TryBeginSync(failedRun, Now.AddMinutes(-5), TimeSpan.FromMinutes(10));
        failing.FailSync(failedRun, "provider_unavailable", null, DateTimeOffset.UtcNow);

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        ctx.IntegrationConnections.AddRange(webhook, disconnected, calendar, otherWebhook);
        ctx.CalendarIntegrations.AddRange(good, failing);
        ctx.OutboundDeliveryLog.AddRange(
            Sent(_a, webhook.Id, Now), Sent(_a, webhook.Id, Now), Sent(_a, webhook.Id, Now),
            Failed(_a, webhook.Id, Now), Failed(_a, webhook.Id, Now),
            // None of these is a sync that finished in the window.
            Delivery(_a, webhook.Id, Now), Skipped(_a, webhook.Id, Now), Retrying(_a, webhook.Id, Now), Failed(_a, webhook.Id, LongAgo),
            Failed(_a, disconnected.Id, Now),
            Sent(_b, otherWebhook.Id, Now));
        await ctx.SaveChangesAsync();

        (_webhook, _calendar, _otherWebhook) = (webhook.Id, calendar.Id, otherWebhook.Id);
    }

    private static IntegrationConnection Connection(AppRoleTenant t, IntegrationProvider provider, DateTimeOffset at)
    {
        var connection = IntegrationConnection.Create(
            t.AccountId, t.WorkspaceId, provider, t.User.Id, at, targetUrl: provider == IntegrationProvider.Webhook ? Address : null);
        connection.RotateSecret("1", SecretRef.Create(SecretReference), t.User.Id, at);
        return connection;
    }

    private CalendarIntegration Binding(IntegrationConnection connection) => CalendarIntegration.Create(
        _a.AccountId, _a.WorkspaceId, connection.Id, $"path-{Guid.NewGuid():N}", CalendarProvider.Google, CalendarSyncDirection.Pull,
        _a.User.Id, LongAgo, "primary");

    private static OutboundDeliveryLogEntry Delivery(AppRoleTenant t, Guid connectionId, DateTimeOffset at) =>
        OutboundDeliveryLogEntry.Create(Guid.NewGuid(), t.AccountId, t.WorkspaceId, connectionId, "item.created", at);

    private static OutboundDeliveryLogEntry Sent(AppRoleTenant t, Guid connectionId, DateTimeOffset at)
    {
        var entry = Delivery(t, connectionId, at);
        entry.RecordDelivered(200, at);
        return entry;
    }

    private static OutboundDeliveryLogEntry Failed(AppRoleTenant t, Guid connectionId, DateTimeOffset at)
    {
        var entry = Delivery(t, connectionId, at);
        entry.RecordFailed(500, OutboundDeliveryFailureClass.ReceiverError, at);
        return entry;
    }

    private static OutboundDeliveryLogEntry Retrying(AppRoleTenant t, Guid connectionId, DateTimeOffset at)
    {
        var entry = Delivery(t, connectionId, at);
        entry.RecordRetrying(500, OutboundDeliveryFailureClass.ReceiverError, at);
        return entry;
    }

    private static OutboundDeliveryLogEntry Skipped(AppRoleTenant t, Guid connectionId, DateTimeOffset at)
    {
        var entry = Delivery(t, connectionId, at);
        entry.RecordSkipped(OutboundDeliverySkipReason.ConnectionPaused, at);
        return entry;
    }

    public Task DisposeAsync()
    {
        _factory?.Dispose();
        return Task.CompletedTask;
    }

    private async Task<(HttpStatusCode Status, string Body)> GetAsync(User who, Guid workspaceId, string query = "")
    {
        string token;
        using (var scope = Factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
        using var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        using var response = await client.GetAsync($"/api/v1/workspaces/{workspaceId}/integration-report{query}");
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private async Task<JsonArray> ConnectionsAsync(User who, Guid workspaceId, string query = "")
    {
        var (status, body) = await GetAsync(who, workspaceId, query);
        status.Should().Be(HttpStatusCode.OK, body);
        return JsonNode.Parse(body)!["connections"]!.AsArray();
    }

    [Fact]
    public async Task AFailingConnectionShowsItsCountsAndTwoDaysSinceItsLastSuccess_AndADisconnectedOneIsGone()
    {
        var connections = await ConnectionsAsync(_a.User, _a.WorkspaceId);

        connections.Select(c => c!["connectionId"]!.GetValue<Guid>()).Should().Equal(_webhook, _calendar);
        var webhook = connections[0]!;
        webhook["provider"]!.GetValue<string>().Should().Be("webhook");
        webhook["syncs"]!.GetValue<int>().Should().Be(5);
        webhook["failures"]!.GetValue<int>().Should().Be(2);
        webhook["daysSinceLastSuccess"]!.GetValue<int>().Should().Be(2);
        webhook["syncHealth"]!.GetValue<string>().Should().Be("failed");
    }

    [Fact]
    public async Task ACalendarConnectionHasNoCount_ButShowsItsLastGoodSyncAndThatOneCalendarFails()
    {
        var calendar = (await ConnectionsAsync(_a.User, _a.WorkspaceId, $"?connectionId={_calendar}")).Single()!;

        calendar["provider"]!.GetValue<string>().Should().Be("google-calendar");
        calendar["syncs"].Should().BeNull("no row is kept per calendar run, and an unknown count is not zero");
        calendar["failures"].Should().BeNull();
        calendar["daysSinceLastSuccess"]!.GetValue<int>().Should().Be(1);
        calendar["syncHealth"]!.GetValue<string>().Should().Be("failed");
    }

    [Fact]
    public async Task NoSecretAddressOrErrorTextIsInTheAnswer()
    {
        var (_, body) = await GetAsync(_a.User, _a.WorkspaceId);
        body.Should().NotContain(SecretReference).And.NotContain("address-with-token").And.NotContain(ErrorText).And.NotContain("path-");
    }

    [Fact]
    public async Task AMemberIsRefused_AndAnotherWorkspacesConnectionsNeverShow()
    {
        (await GetAsync(_member, _a.WorkspaceId)).Status.Should().BeOneOf(Refusals);
        (await GetAsync(_a.User, _b.WorkspaceId)).Status.Should().BeOneOf(Refusals);
        (await ConnectionsAsync(_a.User, _a.WorkspaceId, $"?connectionId={_otherWebhook}")).Should().BeEmpty();
        (await ConnectionsAsync(_b.User, _b.WorkspaceId)).Single()!["syncs"]!.GetValue<int>().Should().Be(1);
        (await GetAsync(_a.User, _a.WorkspaceId, "?weeks=27")).Status.Should().Be(HttpStatusCode.BadRequest);
    }
}
