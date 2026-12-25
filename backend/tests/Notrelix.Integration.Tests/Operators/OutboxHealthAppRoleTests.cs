using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Notrelix.API;
using Notrelix.API.Endpoints.Health;
using Notrelix.Infrastructure.Data.Messaging;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Integration.Tests.Rls;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Operators;

/// <summary>
/// The outbox alert under the enforced database logins. The application login sees no outbox row, so a check that reads as
/// it calls an outbox full of dead letters healthy; the worker login sees them.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class OutboxHealthAppRoleTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;
    private WebApplicationFactory<Program> _host = null!;

    public OutboxHealthAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _host = AppRoleHost.CreateFactory(
            _fixture, _fixture.AppConnectionString, new Dictionary<string, string?> { ["Runtime:Roles"] = "worker" });
    }

    public Task DisposeAsync()
    {
        _host.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task ADeadLetter_TurnsTheFullStatusUnhealthy_AndLeavesTheWorkerReady_UntilItIsSettled()
    {
        (await OutboxAsync()).Status.Should().Be(HealthStatus.Healthy);
        // A dead letter is never claimed again, so the running dispatcher leaves it alone.
        await AddAsync(m => m.MarkDeadLetter("DispatchFailed", "boom", DateTimeOffset.UtcNow));

        (await VisibleToTheApplicationLoginAsync()).Should().Be(0, "this is why the check must not read as the application login");
        var alert = await OutboxAsync();
        alert.Status.Should().Be(HealthStatus.Unhealthy);
        alert.Description.Should().Be("Dead-letter count: 1");

        var ready = await Health.CheckHealthAsync(c => c.Tags.Contains(RuntimeHealthTags.Ready));
        ready.Entries.Keys.Should().BeEquivalentTo("database", "redis");
        ready.Status.Should().Be(HealthStatus.Healthy, "a dead letter does not stop the worker from working");

        await ExecuteAsync(_fixture.OwnerConnectionString, "UPDATE messaging.outbox_messages SET status = 'Processed'");
        (await OutboxAsync()).Status.Should().Be(HealthStatus.Healthy, "an operator settled it");
    }

    [Fact]
    public async Task AMessageNobodySends_TurnsTheFullStatusUnhealthy()
    {
        var waiting = await AddAsync(_ => { }, TimeSpan.FromMinutes(20));
        waiting.Status.Should().Be("Pending");

        (await OutboxAsync()).Status.Should().Be(HealthStatus.Unhealthy);
    }

    private HealthCheckService Health => _host.Services.GetRequiredService<HealthCheckService>();

    private async Task<HealthReportEntry> OutboxAsync() => (await Health.CheckHealthAsync()).Entries["outbox"];

    private async Task<MessagingOutboxMessage> AddAsync(Action<MessagingOutboxMessage> state, TimeSpan age = default)
    {
        var message = new MessagingOutboxMessage(
            Guid.NewGuid(), null, OutboxConstants.SourceContexts.Work, "board_item.moved", 2, null, null, null, null, null,
            null, null, null, null, null, null, JsonDocument.Parse("{}"), null, null, DateTimeOffset.UtcNow - age);
        state(message);
        await using (var owner = _fixture.CreateOwnerContext(new FakeCurrentTenantContext()))
        {
            owner.MessagingOutboxMessages.Add(message);
            // Not due yet, so the running dispatcher does not send it while the test looks.
            owner.Entry(message).Property(m => m.NextAttemptAt).CurrentValue = DateTimeOffset.UtcNow.AddHours(1);
            await owner.SaveChangesAsync();
        }

        return message;
    }

    private Task<long> VisibleToTheApplicationLoginAsync() =>
        ExecuteAsync(_fixture.AppConnectionString, "SELECT count(*) FROM messaging.outbox_messages");

    private static async Task<long> ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync() is long count ? count : 0;
    }
}
