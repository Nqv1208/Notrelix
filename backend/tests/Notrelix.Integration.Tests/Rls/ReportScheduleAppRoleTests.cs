using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.API.Contracts.Analytics.Dashboards.Requests;
using Notrelix.Application.Features.Analytics.Schedules;
using Notrelix.Domain.Analytics.Dashboards;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// Report schedules on the application role: only the owner of a dashboard creates, lists and stops its schedules (anyone else, and a
/// person outside the Workspace, is answered like a made-up id); recipients must be active members and, on a private dashboard, only the
/// owner; a retry under the same Idempotency-Key returns the first schedule; the limit is five per dashboard; deleting the dashboard
/// removes its schedules.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class ReportScheduleAppRoleTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private User _member = null!;
    private WebApplicationFactory<Program>? _factory;

    public ReportScheduleAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    private WebApplicationFactory<Program> Factory => _factory ??= AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "a-report-schedule@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "b-report-schedule@example.com", "Bbb", "hash");
        _member = await AppRoleMembers.AddAsync(_fixture, _a, "Mem", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
    }

    public Task DisposeAsync()
    {
        _factory?.Dispose();
        return Task.CompletedTask;
    }

    private string Root => $"/api/v1/workspaces/{_a.WorkspaceId}/dashboards";

    private async Task<HttpResponseMessage> SendAsync(User who, HttpMethod method, string url, object? body = null, string? key = null)
    {
        string token;
        using (var scope = Factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
        using var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        using var request = new HttpRequestMessage(method, url);
        if (body is not null) request.Content = JsonContent.Create(body);
        if (method == HttpMethod.Post) request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString("D"));
        return await client.SendAsync(request);
    }

    private async Task<Guid> CreateDashboardAsync(User who, string name, bool share)
    {
        var created = await SendAsync(who, HttpMethod.Post, Root, new CreateDashboardRequest(name));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = await created.Content.ReadFromJsonAsync<Guid>();
        if (share)
            (await SendAsync(who, HttpMethod.Put, $"{Root}/{id}/visibility", new ChangeDashboardVisibilityRequest(DashboardVisibility.Workspace, 1)))
                .StatusCode.Should().Be(HttpStatusCode.NoContent);
        return id;
    }

    private Task<HttpResponseMessage> ScheduleAsync(User who, Guid dashboard, string cadence, Guid[] recipients, string? key = null) =>
        SendAsync(who, HttpMethod.Post, $"{Root}/{dashboard}/schedules", new CreateReportScheduleRequest(cadence, recipients), key);

    [Fact]
    public async Task TheOwnerSchedulesListsAndStopsAndARetryReturnsTheFirstSchedule()
    {
        var shared = await CreateDashboardAsync(_a.User, "Weekly", share: true);
        var key = Guid.NewGuid().ToString("D");

        var created = await ScheduleAsync(_a.User, shared, "weekly", [_a.User.Id, _member.Id], key);
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var first = (await created.Content.ReadFromJsonAsync<ReportScheduleDto>())!;
        var retry = (await (await ScheduleAsync(_a.User, shared, "weekly", [_a.User.Id, _member.Id], key)).Content.ReadFromJsonAsync<ReportScheduleDto>())!;
        retry.Id.Should().Be(first.Id);
        first.Cadence.Should().Be("weekly");
        first.NextRunAt.DayOfWeek.Should().Be(DayOfWeek.Monday);

        var list = (await (await SendAsync(_a.User, HttpMethod.Get, $"{Root}/{shared}/schedules")).Content.ReadFromJsonAsync<List<ReportScheduleDto>>())!;
        list.Should().ContainSingle(s => s.Id == first.Id);

        (await SendAsync(_a.User, HttpMethod.Delete, $"{Root}/{shared}/schedules/{first.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await SendAsync(_a.User, HttpMethod.Delete, $"{Root}/{shared}/schedules/{first.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task OnlyTheOwnerSeesOrStopsASchedule_AndAnOutsiderIsAnsweredLikeAMadeUpWorkspace()
    {
        var shared = await CreateDashboardAsync(_a.User, "Weekly", share: true);
        var schedule = (await (await ScheduleAsync(_a.User, shared, "daily", [_a.User.Id])).Content.ReadFromJsonAsync<ReportScheduleDto>())!;

        // A member who may open the dashboard still is not its owner.
        (await SendAsync(_member, HttpMethod.Get, $"{Root}/{shared}/schedules")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ScheduleAsync(_member, shared, "daily", [_member.Id])).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(_member, HttpMethod.Delete, $"{Root}/{shared}/schedules/{schedule.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var found = await SendAsync(_b.User, HttpMethod.Get, $"{Root}/{shared}/schedules");
        var made = await SendAsync(_b.User, HttpMethod.Get, $"/api/v1/workspaces/{Guid.NewGuid()}/dashboards/{shared}/schedules");
        made.StatusCode.Should().BeOneOf(new[] { HttpStatusCode.NotFound, HttpStatusCode.Forbidden });
        found.StatusCode.Should().Be(made.StatusCode);
        (await SendAsync(_b.User, HttpMethod.Delete, $"{Root}/{shared}/schedules/{schedule.Id}")).StatusCode.Should().Be(made.StatusCode);

        // The other tenant's rows are not visible to the application role at all.
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        (await ctx.ReportSchedules.CountAsync(s => s.WorkspaceId == _b.WorkspaceId)).Should().Be(0);
    }

    [Fact]
    public async Task RecipientsMustBeActiveMembers_AndAPrivateDashboardCanOnlyGoToItsOwner()
    {
        var own = await CreateDashboardAsync(_a.User, "Private", share: false);
        (await ScheduleAsync(_a.User, own, "daily", [_a.User.Id])).StatusCode.Should().Be(HttpStatusCode.Created);
        (await ScheduleAsync(_a.User, own, "daily", [_member.Id])).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var shared = await CreateDashboardAsync(_a.User, "Shared", share: true);
        (await ScheduleAsync(_a.User, shared, "monthly", [_member.Id])).StatusCode.Should().Be(HttpStatusCode.Created);
        (await ScheduleAsync(_a.User, shared, "monthly", [_b.User.Id])).StatusCode.Should().Be(HttpStatusCode.BadRequest, "another tenant's person is no member");
        (await ScheduleAsync(_a.User, shared, "hourly", [_member.Id])).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ScheduleAsync(_a.User, shared, "weekly", [])).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ADashboardHoldsAtMostFiveSchedules_AndDeletingTheDashboardRemovesThem()
    {
        var own = await CreateDashboardAsync(_a.User, "Weekly", share: false);
        for (var i = 0; i < 5; i++)
            (await ScheduleAsync(_a.User, own, "daily", [_a.User.Id])).StatusCode.Should().Be(HttpStatusCode.Created);
        (await ScheduleAsync(_a.User, own, "daily", [_a.User.Id])).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        (await ctx.ReportSchedules.CountAsync(s => s.DashboardId == own)).Should().Be(5);

        var version = (await ctx.Dashboards.AsNoTracking().SingleAsync(d => d.Id == own)).Version;
        (await SendAsync(_a.User, HttpMethod.Delete, $"{Root}/{own}?expectedVersion={version}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ctx.ReportSchedules.CountAsync(s => s.DashboardId == own)).Should().Be(0);
    }
}
