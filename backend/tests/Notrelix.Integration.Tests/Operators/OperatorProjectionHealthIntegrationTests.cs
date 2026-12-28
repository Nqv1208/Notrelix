using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.Operators;
using Notrelix.Infrastructure.Data.Messaging;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Integration.Tests.Rls;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Operators;

/// <summary>
/// The operator sees from the delivery records whether each Analytics projection is current: a consumer that stopped, a
/// fact that waits, a dead letter and the drift the last reconcile found each change its state. The answer names
/// projections and facts and never a workspace or a person, and the operator login reads it without any table privilege.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class OperatorProjectionHealthIntegrationTests : IAsyncLifetime
{
    private const string OperatorEmail = "projection-ops@notrelix.test";
    private const string OperatorPassword = "Operator-Pass-12345";
    private const string Placements = "work-item-placements";
    private const string DailyUsage = "daily-usage";
    private const string Moved = "board_item.moved";
    private const string MovedConsumer = "notrelix-board-item-moved-placement";

    private readonly AppRoleTestContainer _fixture;
    private WebApplicationFactory<Program> _host = null!;
    private AppRoleTenant _tenant = null!;
    private HttpClient _operator = null!;

    public OperatorProjectionHealthIntegrationTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        // The api role only: the hosted outbox dispatcher would deliver the seeded rows while the test reads them.
        _host = AppRoleHost.CreateFactory(
            _fixture, _fixture.AppConnectionString, new Dictionary<string, string?> { ["Runtime:Roles"] = "api" });

        string hash;
        using (var scope = _host.Services.CreateScope())
            hash = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().HashPassword(OperatorPassword);
        await using (var owner = _fixture.CreateOwnerContext(new FakeCurrentTenantContext()))
        {
            owner.OperatorAccounts.Add(OperatorAccount.Create(OperatorEmail, "Ops", hash, DateTimeOffset.UtcNow));
            await owner.SaveChangesAsync();
        }

        _tenant = await AppRoleTenants.SeedAsync(_fixture, "projection-tenant@example.com", "Projtenant", "hash");
        await OwnerAsync("DELETE FROM messaging.outbox_messages");

        using var signIn = _host.CreateClient();
        var response = await signIn.PostAsJsonAsync("/operator/v1/auth/sign-in", new { email = OperatorEmail, password = OperatorPassword });
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        _operator = _host.CreateClient();
        _operator.DefaultRequestHeaders.Authorization =
            new("Bearer", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!);
    }

    public Task DisposeAsync()
    {
        _operator.Dispose();
        _host.Dispose();
        return Task.CompletedTask;
    }

    private async Task OwnerAsync(string sql)
    {
        await using var c = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await c.OpenAsync();
        await using var command = new NpgsqlCommand(sql, c);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<MessagingOutboxMessage> FactAsync(
        TimeSpan age, Action<MessagingOutboxMessage, DateTimeOffset> state, string name = Moved, int version = 2)
    {
        var at = DateTimeOffset.UtcNow - age;
        var message = new MessagingOutboxMessage(
            Guid.NewGuid(), null, OutboxConstants.SourceContexts.Work, name, version, null, null, null, null, null,
            _tenant.WorkspaceId, _tenant.AccountId, _tenant.User.Id, Guid.NewGuid().ToString(), null, null,
            JsonDocument.Parse("""{"title":"tenant content"}"""), null, null, at);
        state(message, at);
        await using var owner = _fixture.CreateOwnerContext(new FakeCurrentTenantContext());
        owner.MessagingOutboxMessages.Add(message);
        await owner.SaveChangesAsync();
        return message;
    }

    private static void Sent(MessagingOutboxMessage m, DateTimeOffset at) => m.MarkProcessed(at);
    private static void Waiting(MessagingOutboxMessage m, DateTimeOffset at) { }

    private async Task AppliedAsync(MessagingOutboxMessage message, string consumer = MovedConsumer)
    {
        var claim = new MessagingProcessedEvent(
            message.EventId, consumer, null, message.MessageName, message.SchemaVersion, null, null, null,
            _tenant.WorkspaceId, null, null, null, DateTimeOffset.UtcNow);
        claim.MarkSucceeded(DateTimeOffset.UtcNow);
        await using var owner = _fixture.CreateOwnerContext(new FakeCurrentTenantContext());
        owner.MessagingProcessedEvents.Add(claim);
        await owner.SaveChangesAsync();
    }

    private async Task<Dictionary<string, JsonElement>> HealthAsync()
    {
        var response = await _operator.GetAsync("/operator/v1/analytics/projections");
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        body.Should().NotContain(_tenant.WorkspaceId.ToString()).And.NotContain(_tenant.AccountId.ToString())
            .And.NotContain(_tenant.User.Id.ToString()).And.NotContain("tenant content");
        return JsonDocument.Parse(body).RootElement.EnumerateArray().ToDictionary(p => p.GetProperty("name").GetString()!);
    }

    private static string State(JsonElement projection) => projection.GetProperty("state").GetString()!;
    private static JsonElement Fact(JsonElement projection, string name) =>
        projection.GetProperty("facts").EnumerateArray().Single(f => f.GetProperty("messageName").GetString() == name);

    [Fact]
    public async Task AConsumerThatStopped_ShowsAsStalled_AndCurrentAgainOnceItHasCaughtUp()
    {
        var before = await HealthAsync();
        before.Keys.Should().BeEquivalentTo([Placements, DailyUsage]);
        before.Values.Select(State).Should().AllBe("Current", "there is no fact to apply");
        before[Placements].GetProperty("lagSeconds").GetInt64().Should().Be(0);

        var sent = await FactAsync(TimeSpan.FromHours(2), Sent);
        var behind = (await HealthAsync())[Placements];

        State(behind).Should().Be("Stalled");
        behind.GetProperty("lagSeconds").GetInt64().Should().BeInRange(7200, 7300);
        Fact(behind, Moved).GetProperty("notApplied").GetInt32().Should().Be(1, "it was sent, and this projection never applied it");

        await AppliedAsync(sent, "notrelix-some-other-consumer");
        State((await HealthAsync())[Placements]).Should().Be("Stalled", "another consumer's record says nothing about this projection");

        await AppliedAsync(sent);
        var after = (await HealthAsync())[Placements];
        State(after).Should().Be("Current");
        Fact(after, Moved).GetProperty("lastAppliedAt").GetDateTimeOffset().Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task AFactThatWaits_ShowsAsLagging_AndAYoungOneDoesNot()
    {
        await FactAsync(TimeSpan.FromSeconds(30), Waiting, "page.created", 1);
        State((await HealthAsync())[DailyUsage]).Should().Be("Current", "a delivery takes a moment");

        await FactAsync(TimeSpan.FromMinutes(10), Waiting, "page.created", 1);
        var health = await HealthAsync();

        State(health[DailyUsage]).Should().Be("Lagging");
        Fact(health[DailyUsage], "page.created").GetProperty("waiting").GetInt32().Should().Be(2);
        State(health[Placements]).Should().Be("Current", "placements are not fed by pages");
        health.Keys.First().Should().Be(DailyUsage, "the projection in the worst state comes first");
    }

    [Fact]
    public async Task ADeadLetter_ShowsAsStalledAtOnce_AndADiscardedOneIsCountedWithoutLag()
    {
        var dead = await FactAsync(TimeSpan.FromSeconds(10), (m, at) => m.MarkDeadLetter("DispatchFailed", "boom", at));
        var stalled = (await HealthAsync())[Placements];
        State(stalled).Should().Be("Stalled");
        Fact(stalled, Moved).GetProperty("deadLettered").GetInt32().Should().Be(1);
        Fact(stalled, Moved).GetProperty("waiting").GetInt32().Should().Be(0);

        (await _operator.PostAsJsonAsync($"/operator/v1/outbox/dead-letters/{dead.Id}/discard", new { reason = "known bad" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        var settled = (await HealthAsync())[Placements];
        State(settled).Should().Be("Current", "nothing more will arrive");
        Fact(settled, Moved).GetProperty("discarded").GetInt32().Should().Be(1, "the figure misses this fact until a reconcile");
    }

    [Fact]
    public async Task ReconcileResults_ShowDrift_AndFactsAPassHasProvenAreNotLag()
    {
        await FactAsync(TimeSpan.FromHours(3), Sent);
        await OwnerAsync($"""
            INSERT INTO analytics.projection_checks (projection_name, checked_at, verified_through, workspaces, drifted, missing_rows, extra_rows, stale_rows, failed, repaired)
            VALUES ('{Placements}', now(), now() - interval '5 minutes', 4, 0, 0, 0, 0, 0, 0)
            """);

        var verified = (await HealthAsync())[Placements];
        State(verified).Should().Be("Current", "the pass found the rows equal to the boards after that fact");
        verified.GetProperty("lastCheck").GetProperty("workspaces").GetInt32().Should().Be(4);

        await OwnerAsync("UPDATE analytics.projection_checks SET drifted = 1, extra_rows = 2");
        var drifted = (await HealthAsync())[Placements];
        State(drifted).Should().Be("Drifted");
        drifted.GetProperty("lastCheck").GetProperty("extra").GetInt32().Should().Be(2);

        await OwnerAsync("UPDATE analytics.projection_checks SET repaired = 1");
        State((await HealthAsync())[Placements]).Should().Be("Current", "the pass repaired what it found");
    }

    [Fact]
    public async Task OnlyAnOperatorReadsIt_AndNoLoginGainsTheTablesBehindIt()
    {
        using var tenant = _host.CreateClient();
        using (var scope = _host.Services.CreateScope())
            tenant.DefaultRequestHeaders.Authorization =
                new("Bearer", scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(_tenant.User));
        (await tenant.GetAsync("/operator/v1/analytics/projections")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        await using var c = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await c.OpenAsync();
        await using var command = new NpgsqlCommand("""
            SELECT has_table_privilege('notrelix_operator', 'messaging.outbox_messages', 'SELECT')
                OR has_table_privilege('notrelix_operator', 'messaging.processed_events', 'SELECT')
                OR has_table_privilege('notrelix_operator', 'analytics.projection_checks', 'SELECT')
                OR has_table_privilege('notrelix_operator', 'reporting.workspace_work_item_placements', 'SELECT')
                OR has_function_privilege('notrelix_app', 'operators.projection_checks()', 'EXECUTE')
                OR has_function_privilege('notrelix_app', 'operators.projection_facts(text[], text[], integer[], text[], text[], timestamptz)', 'EXECUTE')
            """, c);
        (await command.ExecuteScalarAsync()).Should().Be(false);
    }
}
