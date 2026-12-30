using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Domain.Billing.Entitlements;
using Notrelix.Domain.Billing.Plans;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The seat and usage report on the application role over real PostgreSQL: eight of ten seats read as eight of ten with the
/// members added per week, only a person with ViewBilling reads it, and another workspace's Owner gets nothing.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class SeatUsageReportAppRoleTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private User _member = null!;

    public SeatUsageReportAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "seats-a@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "seats-b@example.com", "Bbb", "hash");
        await AppRoleUsers.AddAccountOwnerAsync(_fixture, _a);
        await AppRoleUsers.AddAccountOwnerAsync(_fixture, _b);
        // The Owner and seven members are eight seats.
        for (var n = 1; n <= 7; n++)
            _member = await AppRoleMembers.AddAsync(_fixture, _a, $"Mem{n}", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        owner.Entitlements.Add(Entitlement.Create(
            _a.AccountId, FeatureCode.Create(BillingCapabilityCode.MemberSeat), 10, EntitlementSource.Manual, DateTimeOffset.UtcNow));
        await owner.SaveChangesAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static HttpClient ClientFor(User who, WebApplicationFactory<Program> factory)
    {
        string token;
        using (var scope = factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return client;
    }

    private static string Report(Guid workspaceId, string query = "") => $"/api/v1/workspaces/{workspaceId}/usage-report{query}";

    [Fact]
    public async Task EightOfTenSeatsReadAsEightOfTen_WithTheMembersAddedPerWeek()
    {
        await RollupAsync(_a.WorkspaceId, weeksAgo: 1, added: 5);
        await RollupAsync(_a.WorkspaceId, weeksAgo: 0, added: 2);
        await RollupAsync(_b.WorkspaceId, weeksAgo: 0, added: 40);
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var owner = ClientFor(_a.User, factory);

        var response = await owner.GetAsync(Report(_a.WorkspaceId, "?weeks=3"));
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        var seats = body.GetProperty("usage").EnumerateArray().Single(u => u.GetProperty("code").GetString() == "MEMBER_SEAT");
        seats.GetProperty("included").GetBoolean().Should().BeTrue();
        seats.GetProperty("used").GetInt32().Should().Be(8);
        seats.GetProperty("limit").GetInt32().Should().Be(10);
        body.GetProperty("membersAdded").EnumerateArray().Select(w => w.GetProperty("added").GetInt32())
            .Should().Equal([0, 5, 2], "oldest first, and another workspace's joins are not counted");
    }

    [Fact]
    public async Task OnlyAPersonWithViewBillingReadsIt()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var member = ClientFor(_member, factory);
        using var outsider = ClientFor(_b.User, factory);
        using var owner = ClientFor(_a.User, factory);

        (await member.GetAsync(Report(_a.WorkspaceId))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await outsider.GetAsync(Report(_a.WorkspaceId))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await owner.GetAsync(Report(_a.WorkspaceId, "?weeks=27"))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private async Task RollupAsync(Guid workspaceId, int weeksAgo, int added)
    {
        await using var owner = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await owner.OpenAsync();
        await using var insert = new NpgsqlCommand("""
            INSERT INTO analytics.workspace_usage_daily (workspace_id, usage_date, new_users, calculated_at)
            VALUES (@workspace, date_trunc('week', now() AT TIME ZONE 'UTC')::date - 7 * @weeks, @added, now())
            """, owner);
        insert.Parameters.AddWithValue("workspace", workspaceId);
        insert.Parameters.AddWithValue("weeks", weeksAgo);
        insert.Parameters.AddWithValue("added", added);
        await insert.ExecuteNonQueryAsync();
    }
}
