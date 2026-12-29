using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Integration.Tests.Containers;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The composed report on the application role over real PostgreSQL: every source is ready for the Owner, a Member sees
/// the admin sources as not permitted, a source the database refuses is unavailable while the others still show, and
/// another workspace's Owner gets nothing.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class ComposedReportAppRoleTests : IAsyncLifetime
{
    private static readonly string[] Sources = ["work", "documents", "collaboration", "automation", "integrations"];

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private User _member = null!;

    public ComposedReportAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "composed-a@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "composed-b@example.com", "Bbb", "hash");
        _member = await AppRoleMembers.AddAsync(_fixture, _a, "Mem", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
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

    private static string Report(Guid workspaceId, string query = "") => $"/api/v1/workspaces/{workspaceId}/composed-report{query}";

    private static string Status(JsonElement body, string source) => body.GetProperty(source).GetProperty("status").GetString()!;

    [Fact]
    public async Task TheOwnerReadsEverySource_AndAMemberSeesTheAdminSourcesAsNotPermitted()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var owner = ClientFor(_a.User, factory);
        using var member = ClientFor(_member, factory);

        var all = await owner.GetFromJsonAsync<JsonElement>(Report(_a.WorkspaceId, "?weeks=4"));
        all.GetProperty("complete").GetBoolean().Should().BeTrue();
        foreach (var source in Sources)
        {
            Status(all, source).Should().Be("ready", source);
            all.GetProperty(source).GetProperty("data").GetProperty("generatedAt").GetDateTimeOffset()
                .Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(5), source);
        }

        var narrow = await member.GetFromJsonAsync<JsonElement>(Report(_a.WorkspaceId));
        narrow.GetProperty("complete").GetBoolean().Should().BeTrue("nothing failed");
        foreach (var source in Sources[..3])
            Status(narrow, source).Should().Be("ready", source);
        foreach (var source in Sources[3..])
        {
            Status(narrow, source).Should().Be("not_permitted", source);
            narrow.GetProperty(source).GetProperty("data").ValueKind.Should().Be(JsonValueKind.Null, source);
        }
    }

    [Fact]
    public async Task WhenAutomationCannotBeRead_ItsSectionSaysUnavailable_AndTheOthersShow()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var owner = ClientFor(_a.User, factory);

        // A real database error, so the test also proves the failed source does not poison the ones read after it.
        await OwnerAsync("REVOKE SELECT ON automation.automation_executions FROM notrelix_app");
        try
        {
            var response = await owner.GetAsync(Report(_a.WorkspaceId));
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();

            body.GetProperty("complete").GetBoolean().Should().BeFalse();
            Status(body, "automation").Should().Be("unavailable");
            body.GetProperty("automation").GetProperty("data").ValueKind.Should().Be(JsonValueKind.Null);
            foreach (var source in Sources.Where(s => s != "automation"))
                Status(body, source).Should().Be("ready", source);
        }
        finally
        {
            await OwnerAsync("GRANT SELECT ON automation.automation_executions TO notrelix_app");
        }
    }

    [Fact]
    public async Task AnOutsiderGetsNothing_AndABadPeriodIsRefused()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var outsider = ClientFor(_b.User, factory);
        using var owner = ClientFor(_a.User, factory);

        (await outsider.GetAsync(Report(_a.WorkspaceId))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await owner.GetAsync(Report(_a.WorkspaceId, "?weeks=27"))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private async Task OwnerAsync(string sql)
    {
        await using var owner = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await owner.OpenAsync();
        await using var command = new NpgsqlCommand(sql, owner);
        await command.ExecuteNonQueryAsync();
    }
}
