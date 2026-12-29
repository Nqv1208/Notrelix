using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.Documents.Pages;
using Notrelix.Domain.Documents.Versions;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Domain.Workspaces.Spaces;
using Notrelix.Infrastructure.Data.Workspaces;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The documents activity report on the application role over real PostgreSQL: a week counts the pages created and the pages
/// edited (once each), ten edits on a page of a Private Space are counted for its owner and never for a member who cannot read
/// it, a page in the trash and anything older than the window are left out, and another workspace's pages never show.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class DocumentsActivityReportAppRoleTests : IAsyncLifetime
{
    private static readonly HttpStatusCode[] Refusals = [HttpStatusCode.Forbidden, HttpStatusCode.NotFound];

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private User _member = null!;
    private User _guest = null!;
    private WebApplicationFactory<Program>? _factory;

    public DocumentsActivityReportAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    private WebApplicationFactory<Program> Factory => _factory ??= AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);

    /// <summary>Monday 00:00 UTC of this week: the seeds sit on both sides of it, so the day the test runs on does not matter.</summary>
    private static readonly DateTimeOffset ThisMonday = Monday(DateTimeOffset.UtcNow);

    private static DateTimeOffset Monday(DateTimeOffset now) =>
        new(now.UtcDateTime.Date.AddDays(-(((int)now.UtcDateTime.DayOfWeek + 6) % 7)), TimeSpan.Zero);

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        // Each tenant is seeded with one page, created now.
        _a = await AppRoleTenants.SeedAsync(_fixture, "docs-activity-a@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "docs-activity-b@example.com", "Bbb", "hash");
        _member = await AppRoleMembers.AddAsync(_fixture, _a, "Mem", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        _guest = await AppRoleMembers.AddAsync(_fixture, _a, "Gst", WorkspaceRole.Guest, WorkspaceMemberStatus.Active, "hash");

        var owner = _a.User.Id;
        var lastSunday = ThisMonday.AddSeconds(-1);
        var old = ThisMonday.AddDays(-7 * 30);
        var privateSpace = Space.Create(_a.AccountId, _a.WorkspaceId, "Finance", SpaceVisibility.Private, owner, old);
        var open = Page.Create(_a.AccountId, _a.WorkspaceId, "Handbook", owner, lastSunday);
        var secret = Page.Create(_a.AccountId, _a.WorkspaceId, "Salaries", owner, ThisMonday, spaceId: privateSpace.Id);
        var ancient = Page.Create(_a.AccountId, _a.WorkspaceId, "Archive", owner, old);
        var trashed = Page.Create(_a.AccountId, _a.WorkspaceId, "Draft", owner, ThisMonday);
        trashed.Archive(owner, ThisMonday);

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        ctx.Spaces.Add(privateSpace);
        ctx.SpacePaths.Add(new SpacePathRecord(_a.AccountId, _a.WorkspaceId, privateSpace.Id, privateSpace.Id, 0));
        ctx.Pages.AddRange(open, secret, ancient, trashed);
        // Three edits of one page in one week are one edited page; the same page edited in another week counts there too.
        ctx.DocumentVersions.AddRange(Edits(_a, open.Id, 1, 3, ThisMonday));
        ctx.DocumentVersions.AddRange(Edits(_a, open.Id, 4, 1, lastSunday));
        ctx.DocumentVersions.AddRange(Edits(_a, ancient.Id, 1, 1, old));
        ctx.DocumentVersions.AddRange(Edits(_a, trashed.Id, 1, 2, ThisMonday));
        ctx.DocumentVersions.AddRange(Edits(_a, secret.Id, 1, 10, ThisMonday));
        ctx.DocumentVersions.AddRange(Edits(_b, _b.PageId, 1, 4, ThisMonday));
        await ctx.SaveChangesAsync();
    }

    private static IEnumerable<DocumentVersion> Edits(AppRoleTenant tenant, Guid pageId, int firstNumber, int count, DateTimeOffset at) =>
        Enumerable.Range(firstNumber, count).Select(number => DocumentVersion.Create(
            tenant.AccountId, tenant.WorkspaceId, pageId, number, DocumentSnapshot.Create(Notrelix.Domain.SharedKernel.JsonValue.Create("""{"blocks":[]}""")), tenant.User.Id, at));

    public Task DisposeAsync()
    {
        _factory?.Dispose();
        return Task.CompletedTask;
    }

    private async Task<HttpResponseMessage> GetAsync(User who, Guid workspaceId, string query = "")
    {
        string token;
        using (var scope = Factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
        using var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return await client.GetAsync($"/api/v1/workspaces/{workspaceId}/documents-report{query}");
    }

    private async Task<(int Pages, (int Created, int Edited)[] Weeks)> ReportAsync(User who, Guid workspaceId, string query = "?weeks=2")
    {
        using var response = await GetAsync(who, workspaceId, query);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var json = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        return (json["pageCount"]!.GetValue<int>(),
            json["perWeek"]!.AsArray().Select(w => (w!["created"]!.GetValue<int>(), w["edited"]!.GetValue<int>())).ToArray());
    }

    [Fact]
    public async Task TenEditsOnAPrivatePageAreNotCountedForAMemberWhoCannotReadIt_ButAreForItsOwner()
    {
        // The seeded page and "Handbook", "Archive"; the page of the Private Space neither counts nor shows in the page count.
        (await ReportAsync(_member, _a.WorkspaceId)).Should().BeEquivalentTo((3, new[] { (1, 1), (1, 1) }));

        // The owner reads the private page as well: one more page created and one more edited this week, not ten.
        (await ReportAsync(_a.User, _a.WorkspaceId)).Should().BeEquivalentTo((4, new[] { (1, 1), (2, 2) }));
    }

    [Fact]
    public async Task AGuestWithNothingSharedReadsAnEmptyReport()
    {
        (await ReportAsync(_guest, _a.WorkspaceId)).Should().BeEquivalentTo((0, new[] { (0, 0), (0, 0) }));
    }

    [Fact]
    public async Task AnotherWorkspacesActivityNeverShows_AndItsReportIsRefused()
    {
        (await ReportAsync(_b.User, _b.WorkspaceId)).Should().BeEquivalentTo((1, new[] { (0, 0), (1, 1) }));
        using var refused = await GetAsync(_a.User, _b.WorkspaceId);
        refused.StatusCode.Should().BeOneOf(Refusals);
    }

    [Fact]
    public async Task EveryWeekOfThePeriodIsListed_EightByDefault_AndTwentySevenIsRefused()
    {
        (await ReportAsync(_a.User, _a.WorkspaceId, "")).Weeks.Should().HaveCount(8);
        (await ReportAsync(_a.User, _a.WorkspaceId, "?weeks=26")).Weeks.Should().HaveCount(26);
        using var refused = await GetAsync(_a.User, _a.WorkspaceId, "?weeks=27");
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
