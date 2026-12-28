using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.API.Contracts.Analytics.Dashboards.Requests;
using Notrelix.Application.Common.Storage;
using Notrelix.Application.Features.Analytics.Dashboards.Exports;
using Notrelix.Domain.Analytics.Dashboards;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The dashboard file export job on the application role: a member who may open a dashboard starts a job and a retry under the same
/// Idempotency-Key returns it; only the person who asked reads it or downloads its file; the download checks again that the person may
/// still open the dashboard; an expired file is gone; a person outside the Workspace is answered like a made-up Workspace.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class DashboardExportJobAppRoleTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private const string Csv = "widget,metric\r\n";

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private User _member = null!;
    private WebApplicationFactory<Program>? _factory;

    public DashboardExportJobAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    /// <summary>
    /// The API process alone, as it is deployed. These tests decide when a job is built: the export worker of a host with every role
    /// takes a queued job within two seconds, builds it before "not built yet" is read, and removes the file <see cref="CompleteAsync"/> left.
    /// </summary>
    private WebApplicationFactory<Program> Factory => _factory ??= AppRoleHost.CreateFactory(
        _fixture, _fixture.AppConnectionString, new Dictionary<string, string?> { ["Runtime:Roles"] = "api" });

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "a-dashboard-export@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "b-dashboard-export@example.com", "Bbb", "hash");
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

    private async Task<DashboardExportDto> StartAsync(User who, Guid dashboard, string? key = null)
    {
        var response = await SendAsync(who, HttpMethod.Post, $"{Root}/{dashboard}/exports", new StartDashboardExportRequest("csv"), key);
        response.StatusCode.Should().Be(HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<DashboardExportDto>())!;
    }

    /// <summary>What the worker leaves: the file in storage and the row completed (or expired when <paramref name="expiresIn"/> is past).</summary>
    private async Task CompleteAsync(DashboardExportDto job, TimeSpan expiresIn)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        var row = await ctx.ExportJobs.SingleAsync(j => j.Id == job.Id);
        var key = $"{_a.AccountId:N}/{_a.WorkspaceId:N}/dashboard-exports/{job.Id:N}";
        using (var scope = Factory.Services.CreateScope())
        using (var file = new MemoryStream(Encoding.UTF8.GetBytes(Csv)))
            await scope.ServiceProvider.GetRequiredService<IStorageService>().WriteAsync(key, file, "text/csv", CancellationToken.None);
        row.Status = "completed";
        row.StorageKey = key;
        row.OptionsJson = "{\"fileName\":\"Weekly.csv\",\"size\":15}";
        row.CompletedAt = Now;
        row.ExpiresAt = Now + expiresIn;
        await ctx.SaveChangesAsync();
    }

    [Fact]
    public async Task AMemberStartsAJob_ARetryReturnsIt_AndOnlyThePersonWhoAskedReadsIt()
    {
        var shared = await CreateDashboardAsync(_a.User, "Weekly", share: true);
        var key = Guid.NewGuid().ToString("D");

        var first = await StartAsync(_member, shared, key);
        var retry = await StartAsync(_member, shared, key);

        first.Status.Should().Be("queued");
        first.DownloadPath.Should().BeNull();
        retry.Id.Should().Be(first.Id, "the same Idempotency-Key never starts a second job");
        (await SendAsync(_member, HttpMethod.Get, $"{Root}/{shared}/exports/{first.Id}")).StatusCode.Should().Be(HttpStatusCode.OK);
        // The owner of the dashboard did not ask: another person's job answers like a made-up id.
        (await SendAsync(_a.User, HttpMethod.Get, $"{Root}/{shared}/exports/{first.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(_a.User, HttpMethod.Get, $"{Root}/{shared}/exports/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(_member, HttpMethod.Get, $"{Root}/{shared}/exports/{first.Id}/content")).StatusCode.Should().Be(HttpStatusCode.NotFound, "not built yet");

        // A dashboard the member may not open cannot be exported.
        var secret = await CreateDashboardAsync(_a.User, "Private", share: false);
        (await SendAsync(_member, HttpMethod.Post, $"{Root}/{secret}/exports", new StartDashboardExportRequest("csv"))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(_member, HttpMethod.Post, $"{Root}/{shared}/exports", new StartDashboardExportRequest("pdf"))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task TheFileIsDownloadedByThePersonWhoAskedOnly_ChecksAccessAgain_AndIsGoneWhenExpired()
    {
        var shared = await CreateDashboardAsync(_a.User, "Weekly", share: true);
        var job = await StartAsync(_member, shared);
        await CompleteAsync(job, TimeSpan.FromHours(24));

        var state = (await (await SendAsync(_member, HttpMethod.Get, $"{Root}/{shared}/exports/{job.Id}")).Content.ReadFromJsonAsync<DashboardExportDto>())!;
        state.Status.Should().Be("completed");
        state.DownloadPath.Should().Be($"{Root}/{shared}/exports/{job.Id}/content");
        var download = await SendAsync(_member, HttpMethod.Get, state.DownloadPath!);
        download.StatusCode.Should().Be(HttpStatusCode.OK);
        (await download.Content.ReadAsStringAsync()).Should().Be(Csv);
        (await SendAsync(_a.User, HttpMethod.Get, state.DownloadPath!)).StatusCode.Should().Be(HttpStatusCode.NotFound, "only the requester downloads");

        // Taking the dashboard back to private closes the member's file at once.
        (await SendAsync(_a.User, HttpMethod.Put, $"{Root}/{shared}/visibility", new ChangeDashboardVisibilityRequest(DashboardVisibility.Private, 2)))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await SendAsync(_member, HttpMethod.Get, state.DownloadPath!)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AnExpiredFileSaysExpiredAndCannotBeDownloaded()
    {
        var own = await CreateDashboardAsync(_a.User, "Weekly", share: false);
        var job = await StartAsync(_a.User, own);
        await CompleteAsync(job, TimeSpan.FromMinutes(-1));

        var state = (await (await SendAsync(_a.User, HttpMethod.Get, $"{Root}/{own}/exports/{job.Id}")).Content.ReadFromJsonAsync<DashboardExportDto>())!;
        state.Status.Should().Be("expired");
        state.DownloadPath.Should().BeNull();
        (await SendAsync(_a.User, HttpMethod.Get, $"{Root}/{own}/exports/{job.Id}/content")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task APersonOutsideTheWorkspaceIsAnsweredLikeAMadeUpWorkspace()
    {
        var shared = await CreateDashboardAsync(_a.User, "Weekly", share: true);
        var job = await StartAsync(_a.User, shared);

        var found = await SendAsync(_b.User, HttpMethod.Post, $"{Root}/{shared}/exports", new StartDashboardExportRequest("csv"));
        var made = await SendAsync(_b.User, HttpMethod.Post, $"/api/v1/workspaces/{Guid.NewGuid()}/dashboards/{shared}/exports", new StartDashboardExportRequest("csv"));
        made.StatusCode.Should().BeOneOf(new[] { HttpStatusCode.NotFound, HttpStatusCode.Forbidden });
        found.StatusCode.Should().Be(made.StatusCode);

        var read = await SendAsync(_b.User, HttpMethod.Get, $"{Root}/{shared}/exports/{job.Id}");
        var readMade = await SendAsync(_b.User, HttpMethod.Get, $"/api/v1/workspaces/{Guid.NewGuid()}/dashboards/{shared}/exports/{job.Id}");
        read.StatusCode.Should().Be(readMade.StatusCode);
        read.StatusCode.Should().NotBe(HttpStatusCode.OK);
    }
}
