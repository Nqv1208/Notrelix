using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.Operators;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Integration.Tests.Rls;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Operators;

/// <summary>
/// The operator sees product usage added up across tenants. A week and metric with fewer than 5 tenants cannot be read
/// or worked out, every read is audited, and no tenant login reaches the figures.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class OperatorUsageTotalsIntegrationTests : IAsyncLifetime
{
    private const string OperatorEmail = "usage-ops@notrelix.test";
    private const string OperatorPassword = "Operator-Pass-12345";
    private const string Path = "/operator/v1/analytics/usage";

    private readonly AppRoleTestContainer _fixture;
    private WebApplicationFactory<Program> _api = null!;
    private readonly List<AppRoleTenant> _tenants = [];
    private HttpClient _operator = null!;

    public OperatorUsageTotalsIntegrationTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _api = AppRoleHost.CreateFactory(
            _fixture, _fixture.AppConnectionString, new Dictionary<string, string?> { ["Runtime:Roles"] = "api" });

        string hash;
        using (var scope = _api.Services.CreateScope())
            hash = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().HashPassword(OperatorPassword);
        await using (var owner = _fixture.CreateOwnerContext(new FakeCurrentTenantContext()))
        {
            owner.OperatorAccounts.Add(OperatorAccount.Create(OperatorEmail, "Ops", hash, DateTimeOffset.UtcNow));
            await owner.SaveChangesAsync();
        }

        for (var n = 1; n <= 5; n++)
            _tenants.Add(await AppRoleTenants.SeedAsync(_fixture, $"usage-{n}@example.com", $"Usage{n}", "hash"));

        using var signIn = _api.CreateClient();
        var response = await signIn.PostAsJsonAsync("/operator/v1/auth/sign-in", new { email = OperatorEmail, password = OperatorPassword });
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        _operator = _api.CreateClient();
        _operator.DefaultRequestHeaders.Authorization =
            new("Bearer", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!);
    }

    public Task DisposeAsync()
    {
        _operator.Dispose();
        _api.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task OnlyAWeekAndMetricWithFiveTenants_IsReturned_AndNothingLetsTheRestBeWorkedOut()
    {
        // Last week: five tenants created items (tenant n creates n), four of them created boards.
        for (var n = 0; n < 5; n++)
            await UsageAsync(_tenants[n], weeksAgo: 1, items: n + 1, boards: n < 4 ? 7 : 0);
        // Two weeks ago: four tenants only. This week: all five, but the week is not over.
        for (var n = 0; n < 4; n++)
            await UsageAsync(_tenants[n], weeksAgo: 2, items: 100, boards: 0);
        foreach (var tenant in _tenants)
            await UsageAsync(tenant, weeksAgo: 0, items: 50, boards: 0);

        var response = await _operator.GetAsync(Path);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        response.Headers.CacheControl!.NoStore.Should().BeTrue();

        // The whole answer is one bucket: no grand total, no per-metric total and no suppressed marker to subtract with.
        var rows = (await response.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().ToList();
        rows.Should().ContainSingle();
        rows[0].EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo("weekStart", "metric", "tenants", "total");
        rows[0].GetProperty("metric").GetString().Should().Be("items_created");
        rows[0].GetProperty("tenants").GetInt32().Should().Be(5);
        rows[0].GetProperty("total").GetInt64().Should().Be(15);

        // A range or a tenant filter in the query string changes nothing.
        var filtered = await _operator.GetStringAsync($"{Path}?from=2000-01-01&to=2000-01-02&accountId={_tenants[0].AccountId}");
        filtered.Should().Be(await _operator.GetStringAsync(Path));
    }

    [Fact]
    public async Task EveryReadIsAudited()
    {
        (await _operator.GetAsync(Path)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await _operator.GetAsync(Path)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await ScalarAsync("""
            SELECT count(*) FROM operators.operator_audit a
              JOIN operators.operator_accounts o ON o.id = a.operator_id
             WHERE a.action = 'analytics.usage.read'
            """)).Should().Be(2L);
    }

    [Fact]
    public async Task OnlyAnOperatorReadsIt_AndNoLoginGainsTheTableBehindIt()
    {
        using var tenant = _api.CreateClient();
        using (var scope = _api.Services.CreateScope())
            tenant.DefaultRequestHeaders.Authorization =
                new("Bearer", scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(_tenants[0].User));
        (await tenant.GetAsync(Path)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        const string function = "operators.usage_weekly()";
        foreach (var login in new[] { "notrelix_app", "notrelix_auth", "notrelix_worker", "notrelix_support_readonly" })
            (await ScalarAsync($"SELECT has_function_privilege('{login}', '{function}', 'EXECUTE') OR has_schema_privilege('{login}', 'operators', 'USAGE')"))
                .Should().Be(false, login);
        (await ScalarAsync($"SELECT has_function_privilege('notrelix_operator', '{function}', 'EXECUTE')")).Should().Be(true);
        (await ScalarAsync("SELECT has_table_privilege('notrelix_operator', 'analytics.workspace_usage_daily', 'SELECT')"))
            .Should().Be(false);

        await using var app = new NpgsqlConnection(_fixture.AppConnectionString);
        await app.OpenAsync();
        await using var call = new NpgsqlCommand("SELECT * FROM operators.usage_weekly()", app);
        (await FluentActions.Awaiting(() => call.ExecuteNonQueryAsync()).Should().ThrowAsync<PostgresException>())
            .Which.SqlState.Should().Be(PostgresErrorCodes.InsufficientPrivilege);
    }

    /// <summary>One rollup row on the Monday of the week that started <paramref name="weeksAgo"/> weeks before this one.</summary>
    private async Task UsageAsync(AppRoleTenant tenant, int weeksAgo, int items, int boards)
    {
        await using var owner = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await owner.OpenAsync();
        await using var insert = new NpgsqlCommand("""
            INSERT INTO analytics.workspace_usage_daily (workspace_id, usage_date, items_created, boards_created, calculated_at)
            VALUES (@workspace, date_trunc('week', now() AT TIME ZONE 'UTC')::date - 7 * @weeks, @items, @boards, now())
            """, owner);
        insert.Parameters.AddWithValue("workspace", tenant.WorkspaceId);
        insert.Parameters.AddWithValue("weeks", weeksAgo);
        insert.Parameters.AddWithValue("items", items);
        insert.Parameters.AddWithValue("boards", boards);
        await insert.ExecuteNonQueryAsync();
    }

    private async Task<object?> ScalarAsync(string sql)
    {
        await using var owner = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await owner.OpenAsync();
        await using var command = new NpgsqlCommand(sql, owner);
        return await command.ExecuteScalarAsync();
    }
}
