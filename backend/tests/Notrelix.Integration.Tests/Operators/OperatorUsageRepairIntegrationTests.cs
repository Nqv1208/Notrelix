using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Application.Features.Billing.Usage;
using Notrelix.Domain.Billing.Usage;
using Notrelix.Domain.Operators;
using Notrelix.Infrastructure.BackgroundJobs;
using Notrelix.Infrastructure.Data;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Integration.Tests.Rls;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Operators;

/// <summary>
/// Repair and correction of metered usage on the production-shaped database, over the operator console and the worker login.
/// Both only append to the ledger; a repeat changes nothing.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class OperatorUsageRepairIntegrationTests : IAsyncLifetime
{
    private const string OperatorEmail = "ops-usage@notrelix.test";
    private const string OperatorPassword = "Operator-Pass-12345";

    private readonly AppRoleTestContainer _fixture;
    private WebApplicationFactory<Program> _host = null!;
    private AppRoleTenant _tenant = null!;

    public OperatorUsageRepairIntegrationTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _host = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        string hash;
        using (var scope = _host.Services.CreateScope())
            hash = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().HashPassword(OperatorPassword);
        _tenant = await AppRoleTenants.SeedAsync(_fixture, "usage-repair@example.com", "UsageRepair", "hash");

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        owner.OperatorAccounts.Add(OperatorAccount.Create(OperatorEmail, "Ops", hash, DateTimeOffset.UtcNow));
        await owner.SaveChangesAsync();
    }

    public Task DisposeAsync()
    {
        _host.Dispose();
        return Task.CompletedTask;
    }

    private async Task<HttpClient> OperatorAsync()
    {
        var client = _host.CreateClient();
        var response = await client.PostAsJsonAsync("/operator/v1/auth/sign-in", new { email = OperatorEmail, password = OperatorPassword });
        var token = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return client;
    }

    private string Url(string action) => $"/operator/v1/accounts/{_tenant.AccountId}/billing/usage/{action}";

    private async Task<Guid> RecordRunAsync()
    {
        var execution = Guid.NewGuid();
        await using var scope = _host.Services.GetRequiredService<IServiceScopeFactory>().CreateWorkerAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IBillingUsageStore>().RecordAsync(
            new MeteredUsage(_tenant.AccountId, _tenant.WorkspaceId, UsageMetrics.AutomationRun, 1, execution, DateTimeOffset.UtcNow),
            CancellationToken.None);
        return execution;
    }

    private async Task<int> RunRepairAsync()
    {
        await using var scope = _host.Services.GetRequiredService<IServiceScopeFactory>().CreateWorkerAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<BillingUsageRepairRunner>().RunOnceAsync(CancellationToken.None);
    }

    private async Task<T> ScalarAsync<T>(string sql)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    private Task<int> TotalAsync() => ScalarAsync<int>("SELECT current_value FROM billing.usage_metrics");

    private Task<long> LedgerRowsAsync() => ScalarAsync<long>("SELECT count(*) FROM billing.feature_usage_ledger");

    [Fact]
    public async Task ACorrectionAppendsACompensatingRow_Once_WithAnAuditRow()
    {
        var execution = await RecordRunAsync();
        await RecordRunAsync();
        using var op = await OperatorAsync();
        var body = new { executionId = execution, quantity = 0, reason = "ran twice for one trigger", operationId = Guid.NewGuid() };

        var first = await op.PostAsJsonAsync(Url("corrections"), body);
        var again = await op.PostAsJsonAsync(Url("corrections"), body);

        first.StatusCode.Should().Be(HttpStatusCode.OK, await first.Content.ReadAsStringAsync());
        again.StatusCode.Should().Be(HttpStatusCode.OK);
        (await again.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("outcome").GetString().Should().Be("Repeated");
        (await TotalAsync()).Should().Be(1);
        (await LedgerRowsAsync()).Should().Be(3, "the original stays and one row compensates it");
        (await ScalarAsync<decimal>("SELECT sum(delta) FROM billing.feature_usage_ledger")).Should().Be(1);
        (await ScalarAsync<long>("SELECT count(*) FROM operators.operator_audit WHERE action = 'usage.correct'")).Should().Be(1);

        (await op.PostAsJsonAsync(Url("corrections"), body with { quantity = 5 }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict, "the operation id belongs to another correction");
        (await op.PostAsJsonAsync(Url("corrections"), body with { executionId = Guid.NewGuid(), operationId = Guid.NewGuid() }))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await op.PostAsJsonAsync(Url("corrections"), body with { reason = " ", operationId = Guid.NewGuid() }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task AReasonTheAuditRefuses_ChangesNothing()
    {
        var execution = await RecordRunAsync();
        await ScalarAsync<int>("UPDATE billing.usage_metrics SET current_value = 9 RETURNING current_value");
        using var op = await OperatorAsync();
        var reason = new string('x', 501);

        var correction = await op.PostAsJsonAsync(
            Url("corrections"), new { executionId = execution, quantity = 0, reason, operationId = Guid.NewGuid() });
        var repair = await op.PostAsJsonAsync(Url("repair"), new { reason });

        correction.IsSuccessStatusCode.Should().BeFalse();
        ((int)correction.StatusCode).Should().BeLessThan(500);
        repair.IsSuccessStatusCode.Should().BeFalse();
        ((int)repair.StatusCode).Should().BeLessThan(500);
        (await TotalAsync()).Should().Be(9);
        (await LedgerRowsAsync()).Should().Be(1);
    }

    [Fact]
    public async Task ADriftedMonth_AndADriftedRuleCapacity_AreRepairedByAppending_AndARepeatFindsNothing()
    {
        await RecordRunAsync();
        await RecordRunAsync();
        await ScalarAsync<int>("UPDATE billing.usage_metrics SET current_value = 9 RETURNING current_value");
        // Two slots held in the books, no rule holds one.
        await ScalarAsync<int>(
            $"""
            WITH usage AS (
                INSERT INTO billing.workspace_feature_usages
                    (id, account_id, workspace_id, feature_code, current_usage, overage_allowed, reset_period, version, created_at)
                VALUES (gen_random_uuid(), '{_tenant.AccountId}', '{_tenant.WorkspaceId}', 'AUTOMATION_RULE', 2, false, 'None', 0, now()))
            INSERT INTO billing.feature_usage_ledger (id, account_id, workspace_id, feature_code, delta, occurred_at)
            VALUES (gen_random_uuid(), '{_tenant.AccountId}', '{_tenant.WorkspaceId}', 'AUTOMATION_RULE', 2, now())
            RETURNING 1
            """);
        var rows = await LedgerRowsAsync();

        (await RunRepairAsync()).Should().Be(2);

        (await TotalAsync()).Should().Be(2);
        (await ScalarAsync<decimal>("SELECT current_usage FROM billing.workspace_feature_usages")).Should().Be(0);
        (await ScalarAsync<decimal>("SELECT sum(delta) FROM billing.feature_usage_ledger WHERE feature_code = 'AUTOMATION_RULE'")).Should().Be(0);
        (await LedgerRowsAsync()).Should().Be(rows + 1, "one adjustment row, nothing removed");
        (await RunRepairAsync()).Should().Be(0);

        using var op = await OperatorAsync();
        var onDemand = await op.PostAsJsonAsync(Url("repair"), new { reason = "support ticket" });
        onDemand.StatusCode.Should().Be(HttpStatusCode.OK, await onDemand.Content.ReadAsStringAsync());
        (await onDemand.Content.ReadFromJsonAsync<JsonElement>()).GetArrayLength().Should().Be(0);
    }
}
