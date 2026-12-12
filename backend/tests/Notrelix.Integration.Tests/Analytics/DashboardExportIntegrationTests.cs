using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.Analytics.Dashboards;
using Notrelix.Domain.Analytics.Widgets;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Integration.Tests.Rls;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Analytics;

/// <summary>
/// Exporting a dashboard runs on the application role with the same access as opening it. The creator downloads a CSV
/// of what the screen shows; a colleague in the same Workspace and a person outside it are answered like a made-up id.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class DashboardExportIntegrationTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private User _colleague = null!;
    private Guid _dashboardId;
    private WebApplicationFactory<Program>? _factory;

    public DashboardExportIntegrationTests(AppRoleTestContainer fixture) => _fixture = fixture;

    private WebApplicationFactory<Program> Factory => _factory ??= AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "a-dashboard-export@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "b-dashboard-export@example.com", "Bbb", "hash");
        _colleague = await AppRoleMembers.AddAsync(_fixture, _a, "Col", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");

        var now = DateTimeOffset.UtcNow;
        var dashboard = Dashboard.Create(_a.AccountId, _a.WorkspaceId, "Q4, =plan", _a.User.Id, now);
        dashboard.AddWidget("Status note", WidgetType.ItemsByStatus, JsonValue.Create("{\"weeks\":8,\"scope\":{}}"),
            WidgetPosition.Create(0, 0, 4, 2), _a.User.Id, now);
        _dashboardId = dashboard.Id;

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        ctx.Dashboards.Add(dashboard);
        await ctx.SaveChangesAsync();
    }

    public Task DisposeAsync()
    {
        _factory?.Dispose();
        return Task.CompletedTask;
    }

    private async Task<HttpResponseMessage> GetAsync(User who, string url)
    {
        string token;
        using (var scope = Factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
        using var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return await client.GetAsync(url);
    }

    [Fact]
    public async Task The_creator_downloads_the_csv_of_what_the_screen_shows()
    {
        var response = await GetAsync(_a.User, $"/api/v1/workspaces/{_a.WorkspaceId}/dashboards/{_dashboardId}/export?format=csv");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/csv");
        response.Content.Headers.ContentDisposition!.DispositionType.Should().Be("attachment");
        var csv = (await response.Content.ReadAsStringAsync()).TrimStart('\uFEFF');
        csv.Should().StartWith("widget,metric,metric_version,generated_at,dimension,label,value,detail");
        csv.Should().Contain("Status note,items-by-status,1,");
    }

    [Fact]
    public async Task A_colleague_is_answered_like_a_made_up_dashboard()
    {
        var found = await GetAsync(_colleague, $"/api/v1/workspaces/{_a.WorkspaceId}/dashboards/{_dashboardId}/export?format=csv");
        var made = await GetAsync(_colleague, $"/api/v1/workspaces/{_a.WorkspaceId}/dashboards/{Guid.NewGuid()}/export?format=csv");

        made.StatusCode.Should().BeOneOf(new[] { HttpStatusCode.NotFound, HttpStatusCode.Forbidden });
        found.StatusCode.Should().Be(made.StatusCode, "a colleague cannot export someone else's private dashboard");
        found.StatusCode.Should().NotBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_person_outside_the_workspace_is_refused_like_a_made_up_workspace()
    {
        var found = await GetAsync(_b.User, $"/api/v1/workspaces/{_a.WorkspaceId}/dashboards/{_dashboardId}/export?format=csv");
        var made = await GetAsync(_b.User, $"/api/v1/workspaces/{Guid.NewGuid()}/dashboards/{Guid.NewGuid()}/export?format=csv");

        made.StatusCode.Should().BeOneOf(new[] { HttpStatusCode.NotFound, HttpStatusCode.Forbidden });
        found.StatusCode.Should().Be(made.StatusCode);
    }

    [Fact]
    public async Task Another_format_is_refused()
    {
        var response = await GetAsync(_a.User, $"/api/v1/workspaces/{_a.WorkspaceId}/dashboards/{_dashboardId}/export?format=pdf");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
