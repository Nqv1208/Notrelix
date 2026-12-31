using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Application.Features.Billing.Usage;
using Notrelix.Domain.Billing.Usage;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Domain.Workspaces.Workspaces;
using Notrelix.Infrastructure.Data;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// Automation runs are counted once per execution on the worker login, and read on the application login: the month's total,
/// named only for the workspaces the reader belongs to. A tenant request can neither write a metered fact nor read
/// another account's.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class BillingUsageMeteringRealRoleTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;
    private WebApplicationFactory<Program> _host = null!;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private Guid _otherWorkspaceId;

    public BillingUsageMeteringRealRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "usage-a@example.com", "UsageA", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "usage-b@example.com", "UsageB", "hash");

        await AppRoleUsers.AddAccountOwnerAsync(_fixture, _a);
        await AppRoleUsers.AddAccountOwnerAsync(_fixture, _b);

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        var other = Workspace.Create(_a.AccountId, _a.User.Id, "Not Mine", $"ws-{Guid.NewGuid():N}"[..16], DateTimeOffset.UtcNow);
        owner.Workspaces.Add(other);
        await owner.SaveChangesAsync();
        _otherWorkspaceId = other.Id;
        _host = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        _ = _host.Services;
    }

    public Task DisposeAsync()
    {
        _host.Dispose();
        return Task.CompletedTask;
    }

    private MeteredUsage Run(Guid workspaceId, Guid? execution = null, DateTimeOffset? at = null, int quantity = 1) => new(
        _a.AccountId, workspaceId, UsageMetrics.AutomationRun, quantity, execution ?? Guid.NewGuid(), at ?? DateTimeOffset.UtcNow);

    private async Task<bool> RecordAsync(MeteredUsage usage)
    {
        await using var scope = _host.Services.GetRequiredService<IServiceScopeFactory>().CreateWorkerAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IBillingUsageStore>().RecordAsync(usage, CancellationToken.None);
    }

    private async Task<T> ScalarAsync<T>(string sql)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    private async Task<(HttpStatusCode Status, JsonElement Body)> GetUsageAsync(User who, Guid workspaceId)
    {
        using var client = _host.CreateClient();
        using (var scope = _host.Services.CreateScope())
            client.DefaultRequestHeaders.Authorization = new("Bearer", scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who));
        using var response = await client.GetAsync($"/api/v1/workspaces/{workspaceId}/billing/usage");
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, response.IsSuccessStatusCode ? JsonDocument.Parse(text).RootElement.Clone() : default);
    }

    [Fact]
    public async Task ARun_CountsOnce_HoweverOftenAndHoweverConcurrentlyItIsReported()
    {
        var execution = Guid.NewGuid();
        var same = Run(_a.WorkspaceId, execution);

        var first = await Task.WhenAll(RecordAsync(same), RecordAsync(same), RecordAsync(same));
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => RecordAsync(Run(_a.WorkspaceId))));

        first.Count(recorded => recorded).Should().Be(1);
        (await ScalarAsync<int>("SELECT current_value FROM billing.usage_metrics")).Should().Be(6);
        (await ScalarAsync<long>("SELECT count(*) FROM billing.feature_usage_ledger WHERE feature_code = 'AUTOMATION_RUN'")).Should().Be(6);

        var conflicting = () => RecordAsync(same with { Quantity = 2 });
        await conflicting.Should().ThrowAsync<InvalidOperationException>();
        (await ScalarAsync<int>("SELECT current_value FROM billing.usage_metrics")).Should().Be(6);
    }

    [Fact]
    public async Task ARunThatArrivesAfterItsMonthClosed_CountsInTheOpenMonth_AndKeepsItsTime()
    {
        var earlier = DateTimeOffset.UtcNow.AddMonths(-2);

        await RecordAsync(Run(_a.WorkspaceId, at: earlier));

        var month = UsagePeriod.MonthOf(DateTimeOffset.UtcNow).Start;
        (await ScalarAsync<DateTime>("SELECT period_start FROM billing.usage_metrics")).Should().Be(month.UtcDateTime);
        (await ScalarAsync<DateTime>("SELECT occurred_at FROM billing.feature_usage_ledger WHERE period_start IS NOT NULL"))
            .Should().BeCloseTo(earlier.UtcDateTime, TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public async Task TheRead_NamesOnlyTheReadersWorkspaces_AndNeverAnotherAccount()
    {
        await RecordAsync(Run(_a.WorkspaceId));
        await RecordAsync(Run(_otherWorkspaceId));
        await RecordAsync(Run(_otherWorkspaceId));

        var (status, body) = await GetUsageAsync(_a.User, _a.WorkspaceId);

        status.Should().Be(HttpStatusCode.OK);
        body.GetProperty("runs").GetInt64().Should().Be(3);
        var rows = body.GetProperty("workspaces").EnumerateArray().ToList();
        rows.Should().HaveCount(2);
        rows[0].GetProperty("used").GetInt64().Should().Be(1);
        rows[0].GetProperty("name").GetString().Should().NotBeNullOrEmpty();
        rows[1].GetProperty("name").ValueKind.Should().Be(JsonValueKind.Null);
        rows[1].GetProperty("workspaceCount").GetInt32().Should().Be(1);
        rows[1].GetProperty("used").GetInt64().Should().Be(2);
        rows[0].GetProperty("memberCount").GetInt32().Should().Be(1);
        rows[0].GetProperty("storageBytes").GetInt64().Should().Be(0);
        body.GetRawText().Should().NotContain("Not Mine").And.NotContain(_otherWorkspaceId.ToString());

        (await GetUsageAsync(_b.User, _a.WorkspaceId)).Status.Should().NotBe(HttpStatusCode.OK);
        var theirs = await GetUsageAsync(_b.User, _b.WorkspaceId);
        theirs.Body.GetProperty("runs").GetInt64().Should().Be(0);

        var member = await AppRoleMembers.AddAsync(_fixture, _a, "Plain", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        (await GetUsageAsync(member, _a.WorkspaceId)).Status.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ATenantLogin_WritesNoMeteredFact_AndNobodyOnTheProductRewritesTheLedger()
    {
        await RecordAsync(Run(_a.WorkspaceId));

        var insert = () => AsTenantAsync(
            "INSERT INTO billing.feature_usage_ledger (id, account_id, workspace_id, feature_code, delta, occurred_at, period_start) " +
            $"VALUES (gen_random_uuid(), '{_a.AccountId}', '{_a.WorkspaceId}', 'AUTOMATION_RUN', 100, now(), now())");
        await insert.Should().ThrowAsync<PostgresException>();
        var total = () => AsTenantAsync("UPDATE billing.usage_metrics SET current_value = 0");
        await total.Should().ThrowAsync<PostgresException>();
        var rewrite = () => AsTenantAsync("UPDATE billing.feature_usage_ledger SET delta = 0");
        await rewrite.Should().ThrowAsync<PostgresException>();
        (await ScalarAsync<bool>(
            "SELECT has_table_privilege('notrelix_worker', 'billing.feature_usage_ledger', 'UPDATE') " +
            "OR has_table_privilege('notrelix_worker', 'billing.feature_usage_ledger', 'DELETE')")).Should().BeFalse();
    }

    private async Task AsTenantAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var scope = new NpgsqlCommand(
            "SELECT set_config('app.current_user_id', @u, true), set_config('app.current_account_id', @a, true), " +
            "set_config('app.current_workspace_id', @w, true), set_config('app.request_scope', 'app', true)",
            connection, transaction))
        {
            scope.Parameters.AddWithValue("u", _a.User.Id.ToString());
            scope.Parameters.AddWithValue("a", _a.AccountId.ToString());
            scope.Parameters.AddWithValue("w", _a.WorkspaceId.ToString());
            await scope.ExecuteNonQueryAsync();
        }

        await using var command = new NpgsqlCommand(sql, connection, transaction);
        await command.ExecuteNonQueryAsync();
    }
}
