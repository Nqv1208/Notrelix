using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.API.Contracts.Analytics.Dashboards.Requests;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Analytics.Dashboards.DTOs;
using Notrelix.Domain.Analytics.Dashboards;
using Notrelix.Domain.Analytics.Widgets;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.SharedKernel.Ordering;
using Notrelix.Domain.WorkManagement.BoardGroups;
using Notrelix.Domain.WorkManagement.Boards;
using Notrelix.Domain.WorkManagement.Items;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// Dashboard sharing and per-viewer figures over the production graph on the application role: only an Owner or Admin
/// makes a dashboard Workspace-visible, a member opens (never changes) a shared dashboard, a private or archived one stays
/// invisible to others, and each viewer's widgets count only the boards that viewer may read, with no count of what is left
/// out. The person filter of the work report stays inside the same readable boards.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class DashboardSharingAppRoleTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private const string ScopeNone = "{\"weeks\":8,\"scope\":{}}";

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private User _admin = null!;
    private User _member = null!;
    private Guid _openBoard;
    private Guid _secretBoard;
    private WebApplicationFactory<Program>? _factory;

    public DashboardSharingAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    private WebApplicationFactory<Program> Factory => _factory ??= AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "a-dashboard-share@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "b-dashboard-share@example.com", "Bbb", "hash");
        _admin = await AppRoleMembers.AddAsync(_fixture, _a, "Adm", WorkspaceRole.Admin, WorkspaceMemberStatus.Active, "hash");
        _member = await AppRoleMembers.AddAsync(_fixture, _a, "Mem", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");

        var open = Board.Create(_a.AccountId, _a.WorkspaceId, _a.User.Id, "Open plan", null, Now, BoardVisibility.Workspace);
        var secret = Board.Create(_a.AccountId, _a.WorkspaceId, _a.User.Id, "Secret plan", null, Now, BoardVisibility.Private);
        var openGroup = Group(open);
        var secretGroup = Group(secret);
        var openItem = Item(open, openGroup, "open one", "a0");
        var secretOne = Item(secret, secretGroup, "secret one", "a0");
        var secretTwo = Item(secret, secretGroup, "secret two", "a1", due: Now.AddDays(-3));

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        ctx.Boards.AddRange(open, secret);
        ctx.BoardGroups.AddRange(openGroup, secretGroup);
        ctx.BoardItems.AddRange(openItem, secretOne, secretTwo);
        // The member is assigned work on the private board, so a person filter has something to leak.
        ctx.BoardItemMembers.Add(BoardItemMember.Create(_a.AccountId, _a.WorkspaceId, secret.Id, secretOne.Id, _member.Id, _a.User.Id, Now));
        ctx.BoardItemMembers.Add(BoardItemMember.Create(_a.AccountId, _a.WorkspaceId, open.Id, openItem.Id, _member.Id, _a.User.Id, Now));
        await ctx.SaveChangesAsync();
        _openBoard = open.Id;
        _secretBoard = secret.Id;
    }

    public Task DisposeAsync()
    {
        _factory?.Dispose();
        return Task.CompletedTask;
    }

    private BoardGroup Group(Board board) =>
        BoardGroup.Create(_a.AccountId, _a.WorkspaceId, board.Id, "G", Color.Create("#808080"), FractionalIndex.Create("a0"), _a.User.Id, Now);

    private BoardItem Item(Board board, BoardGroup group, string name, string position, DateTimeOffset? due = null) =>
        BoardItem.CreateRoot(_a.AccountId, _a.WorkspaceId, board.Id, group.Id, name, FractionalIndex.Create(position), _a.User.Id, Now, dueAt: due);

    private string Root => $"/api/v1/workspaces/{_a.WorkspaceId}/dashboards";

    private async Task<HttpResponseMessage> SendAsync(User who, HttpMethod method, string url, object? body = null, string? idempotencyKey = null)
    {
        string token;
        using (var scope = Factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
        using var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        using var request = new HttpRequestMessage(method, url);
        if (body is not null) request.Content = JsonContent.Create(body);
        if (method == HttpMethod.Post)
            request.Headers.Add("Idempotency-Key", idempotencyKey ?? Guid.NewGuid().ToString("D"));
        return await client.SendAsync(request);
    }

    private async Task<Guid> CreateAsync(User who, string name)
    {
        var response = await SendAsync(who, HttpMethod.Post, Root, new CreateDashboardRequest(name));
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return await response.Content.ReadFromJsonAsync<Guid>();
    }

    private async Task<DashboardDetailDto> GetAsync(User who, Guid id)
    {
        var response = await SendAsync(who, HttpMethod.Get, $"{Root}/{id}");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<DashboardDetailDto>())!;
    }

    private Task<HttpResponseMessage> TryGetAsync(User who, Guid id) => SendAsync(who, HttpMethod.Get, $"{Root}/{id}");

    private async Task<HttpResponseMessage> AddWidgetAsync(User who, Guid dashboard, WidgetType type, string config, long version, string? key = null, int x = 0, int y = 0) =>
        await SendAsync(who, HttpMethod.Post, $"{Root}/{dashboard}/widgets",
            new { title = "Widget", type = type.ToString(), config = JsonDocument.Parse(config).RootElement, x, y, w = 4, h = 1, expectedVersion = version },
            key);

    private Task<HttpResponseMessage> ShareAsync(User who, Guid dashboard, DashboardVisibility visibility, long version) =>
        SendAsync(who, HttpMethod.Put, $"{Root}/{dashboard}/visibility", new ChangeDashboardVisibilityRequest(visibility, version));

    [Fact]
    public async Task OnlyAnOwnerOrAdminMakesADashboardVisibleToTheWorkspace_AMemberCannot_AndPublicIsRefused()
    {
        var byMember = await CreateAsync(_member, "Member board");
        (await ShareAsync(_member, byMember, DashboardVisibility.Workspace, 1)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await TryGetAsync(_admin, byMember)).StatusCode.Should().Be(HttpStatusCode.NotFound, "a refused share changed nothing");

        var byAdmin = await CreateAsync(_admin, "Admin board");
        (await ShareAsync(_admin, byAdmin, DashboardVisibility.Workspace, 1)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var byOwner = await CreateAsync(_a.User, "Owner board");
        (await ShareAsync(_a.User, byOwner, DashboardVisibility.Workspace, 1)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await ShareAsync(_a.User, byOwner, DashboardVisibility.Public, 2)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await GetAsync(_a.User, byOwner)).Visibility.Should().Be("Workspace");
    }

    [Fact]
    public async Task AMemberOpensASharedDashboardButNeverChangesIt_AndAPrivateOrUnsharedOneStaysInvisible()
    {
        var id = await CreateAsync(_a.User, "Team numbers");

        (await TryGetAsync(_member, id)).StatusCode.Should().Be(HttpStatusCode.NotFound, "private to its owner");
        (await ShareAsync(_a.User, id, DashboardVisibility.Workspace, 1)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var opened = await GetAsync(_member, id);
        opened.IsOwner.Should().BeFalse();
        opened.OwnerUserId.Should().Be(_a.User.Id);
        var listed = (await (await SendAsync(_member, HttpMethod.Get, Root)).Content.ReadFromJsonAsync<CursorPage<DashboardSummaryDto>>())!;
        listed.Items.Should().ContainSingle(d => d.Id == id).Which.IsOwner.Should().BeFalse();

        // Changing it is the owner's alone: every write answers like a made-up id.
        (await SendAsync(_member, HttpMethod.Put, $"{Root}/{id}", new RenameDashboardRequest("Mine now", opened.Version))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(_member, HttpMethod.Post, $"{Root}/{id}/archive", new DashboardVersionRequest(opened.Version))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(_member, HttpMethod.Delete, $"{Root}/{id}?expectedVersion={opened.Version}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await AddWidgetAsync(_member, id, WidgetType.ItemsByStatus, ScopeNone, opened.Version)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ShareAsync(_member, id, DashboardVisibility.Private, opened.Version)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Taking it back makes it invisible again, and an archived dashboard is never another member's to open.
        (await ShareAsync(_a.User, id, DashboardVisibility.Private, opened.Version)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await TryGetAsync(_member, id)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AnArchivedSharedDashboardLeavesEveryoneElsesView_AndTheOwnerListsItToRestoreIt()
    {
        var id = await CreateAsync(_a.User, "Soon archived");
        (await ShareAsync(_a.User, id, DashboardVisibility.Workspace, 1)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await SendAsync(_a.User, HttpMethod.Post, $"{Root}/{id}/archive", new DashboardVersionRequest(2))).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await TryGetAsync(_member, id)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var others = (await (await SendAsync(_member, HttpMethod.Get, $"{Root}?archived=true")).Content.ReadFromJsonAsync<CursorPage<DashboardSummaryDto>>())!;
        others.Items.Should().NotContain(d => d.Id == id);
        var mine = (await (await SendAsync(_a.User, HttpMethod.Get, $"{Root}?archived=true")).Content.ReadFromJsonAsync<CursorPage<DashboardSummaryDto>>())!;
        mine.Items.Should().ContainSingle(d => d.Id == id);
    }

    [Fact]
    public async Task EachViewersWidgetCountsOnlyTheBoardsThatViewerMayRead_WithNoCountOfWhatIsLeftOut()
    {
        var id = await CreateAsync(_a.User, "By board");
        var scope = $"{{\"weeks\":8,\"scope\":{{\"boardIds\":[\"{_secretBoard}\",\"{_openBoard}\"]}}}}";
        (await AddWidgetAsync(_a.User, id, WidgetType.ItemsByStatus, scope, 1)).StatusCode.Should().Be(HttpStatusCode.Created);
        (await ShareAsync(_a.User, id, DashboardVisibility.Workspace, 2)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var owner = (await GetAsync(_a.User, id)).Widgets.Single().Figures;
        owner.State.Should().Be("Ready");
        owner.SomeBoardsHidden.Should().BeFalse();
        owner.Total.Should().Be(3, "the owner reads both boards: one open item and two secret ones");

        var viewed = (await GetAsync(_member, id)).Widgets.Single();
        viewed.Figures.State.Should().Be("Ready");
        viewed.Figures.SomeBoardsHidden.Should().BeTrue();
        viewed.Figures.BoardCount.Should().Be(1);
        viewed.Figures.Total.Should().Be(1, "only the open board's item: the secret board's two never reach the member's number");
        viewed.Config.ToString().Should().NotContain(_secretBoard.ToString(), "the member's copy of the config names no board they cannot read");
    }

    [Fact]
    public async Task AWidgetOverOnlyUnreadableBoardsShowsNoFigureInsteadOfAZero()
    {
        var id = await CreateAsync(_a.User, "Secret only");
        var scope = $"{{\"weeks\":4,\"scope\":{{\"boardIds\":[\"{_secretBoard}\"]}}}}";
        (await AddWidgetAsync(_a.User, id, WidgetType.OverdueItems, scope, 1)).StatusCode.Should().Be(HttpStatusCode.Created);
        (await ShareAsync(_a.User, id, DashboardVisibility.Workspace, 2)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await GetAsync(_a.User, id)).Widgets.Single().Figures.OverdueTotal.Should().Be(1);

        var figures = (await GetAsync(_member, id)).Widgets.Single().Figures;
        figures.State.Should().Be("NoReadableBoards");
        figures.SomeBoardsHidden.Should().BeTrue();
        figures.OverdueTotal.Should().BeNull();
        figures.Overdue.Should().BeNull();
    }

    [Fact]
    public async Task AWidgetNamingABoardItsOwnerCannotReadIsRefusedLikeAMadeUpBoard_AndABadConfigIs422()
    {
        var id = await CreateAsync(_member, "Member's own");
        var scope = $"{{\"weeks\":8,\"scope\":{{\"boardIds\":[\"{_secretBoard}\"]}}}}";
        var unreadable = await AddWidgetAsync(_member, id, WidgetType.ItemsByStatus, scope, 1);
        var made = await AddWidgetAsync(_member, id, WidgetType.ItemsByStatus, $"{{\"weeks\":8,\"scope\":{{\"boardIds\":[\"{Guid.NewGuid()}\"]}}}}", 1);
        unreadable.StatusCode.Should().Be(HttpStatusCode.NotFound);
        made.StatusCode.Should().Be(unreadable.StatusCode, "a hidden board answers like a made-up one");
        (await GetAsync(_member, id)).Widgets.Should().BeEmpty("a refused add saved nothing");

        (await AddWidgetAsync(_member, id, WidgetType.ItemsByStatus, "{\"weeks\":8,\"scope\":{},\"extra\":1}", 1)).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await AddWidgetAsync(_member, id, WidgetType.ItemsByStatus, "{\"weeks\":5,\"scope\":{}}", 1)).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await AddWidgetAsync(_member, id, WidgetType.ItemsByStatus, ScopeNone, 1, x: 9)).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity, "x + w reaches past the twelve-column grid");
    }

    [Fact]
    public async Task AddingAWidgetTwiceUnderOneKeyAddsOneWidget_AndAStaleVersionIsRefused()
    {
        var id = await CreateAsync(_member, "Idempotent");
        var key = Guid.NewGuid().ToString("D");
        var first = await AddWidgetAsync(_member, id, WidgetType.OpenItemsPerAssignee, ScopeNone, 1, key);
        var second = await AddWidgetAsync(_member, id, WidgetType.OpenItemsPerAssignee, ScopeNone, 1, key);

        first.StatusCode.Should().Be(HttpStatusCode.Created);
        (await second.Content.ReadFromJsonAsync<Guid>()).Should().Be(await first.Content.ReadFromJsonAsync<Guid>());
        (await GetAsync(_member, id)).Widgets.Should().HaveCount(1);

        (await AddWidgetAsync(_member, id, WidgetType.ItemsByStatus, ScopeNone, 1, x: 4)).StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
    }

    [Fact]
    public async Task TheItemsBehindAWorkloadRowAreOnlyThoseOnBoardsTheViewerMayRead_AndOtherWidgetsHaveNoList()
    {
        var id = await CreateAsync(_a.User, "Workload");
        (await AddWidgetAsync(_a.User, id, WidgetType.OpenItemsPerAssignee, ScopeNone, 1)).StatusCode.Should().Be(HttpStatusCode.Created);
        (await AddWidgetAsync(_a.User, id, WidgetType.ItemsByStatus, ScopeNone, 2, x: 4)).StatusCode.Should().Be(HttpStatusCode.Created);
        (await ShareAsync(_a.User, id, DashboardVisibility.Workspace, 3)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var widgets = (await GetAsync(_a.User, id)).Widgets;
        var workload = widgets.Single(w => w.Type == nameof(WidgetType.OpenItemsPerAssignee)).Id;
        var byStatus = widgets.Single(w => w.Type == nameof(WidgetType.ItemsByStatus)).Id;

        async Task<HttpResponseMessage> ItemsAsync(User who, Guid widget, string query) =>
            await SendAsync(who, HttpMethod.Get, $"{Root}/{id}/widgets/{widget}/items?{query}");

        async Task<WidgetItemsDto> ListAsync(User who, string query)
        {
            var response = await ItemsAsync(who, workload, query);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            return (await response.Content.ReadFromJsonAsync<WidgetItemsDto>())!;
        }

        var forOwner = await ListAsync(_a.User, $"assigneeId={_member.Id}");
        forOwner.Total.Should().Be(2, "the owner reads both boards where the member has an open item");
        forOwner.Items.Select(i => i.BoardId).Should().BeEquivalentTo([_openBoard, _secretBoard]);
        forOwner.AssigneeName.Should().NotBeNullOrEmpty();

        var forMember = await ListAsync(_member, $"assigneeId={_member.Id}");
        forMember.Total.Should().Be(1, "the member's own item on the private board is not theirs to list through a shared widget");
        forMember.Items.Should().ContainSingle().Which.BoardId.Should().Be(_openBoard);

        (await ListAsync(_a.User, "unassigned=true")).Items.Should().ContainSingle().Which.Name.Should().Be("secret two");
        (await ListAsync(_member, "unassigned=true")).Items.Should().BeEmpty("the one unassigned item sits on a board the member cannot read");

        (await ItemsAsync(_member, workload, "")).StatusCode.Should().Be(HttpStatusCode.BadRequest, "neither an assignee nor unassigned");
        (await ItemsAsync(_member, workload, $"assigneeId={_member.Id}&unassigned=true")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ItemsAsync(_member, byStatus, "unassigned=true")).StatusCode.Should().Be(HttpStatusCode.NotFound, "only a workload widget has a list");
        (await ItemsAsync(_member, Guid.NewGuid(), "unassigned=true")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Taking the dashboard back to private closes the list to everyone else, like the dashboard itself.
        (await ShareAsync(_a.User, id, DashboardVisibility.Private, 4)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ItemsAsync(_member, workload, "unassigned=true")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ADuplicateIsAPrivateCopyOwnedByTheCaller_KeepsWidgetsOverBoardsTheCallerCannotRead_AndLeavesTheOriginalAlone()
    {
        var id = await CreateAsync(_a.User, "Team numbers");
        var scope = $"{{\"weeks\":8,\"scope\":{{\"boardIds\":[\"{_secretBoard}\",\"{_openBoard}\"]}}}}";
        (await AddWidgetAsync(_a.User, id, WidgetType.ItemsByStatus, scope, 1)).StatusCode.Should().Be(HttpStatusCode.Created);

        // Private to its owner: the member cannot copy it, and is answered like a made-up id.
        (await SendAsync(_member, HttpMethod.Post, $"{Root}/{id}/duplicate", new DuplicateDashboardRequest("Mine"))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(_member, HttpMethod.Post, $"{Root}/{Guid.NewGuid()}/duplicate", new DuplicateDashboardRequest("Mine"))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ShareAsync(_a.User, id, DashboardVisibility.Workspace, 2)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var before = await GetAsync(_a.User, id);

        var key = Guid.NewGuid().ToString("D");
        var first = await SendAsync(_member, HttpMethod.Post, $"{Root}/{id}/duplicate", new DuplicateDashboardRequest("  Mine  "), key);
        var retry = await SendAsync(_member, HttpMethod.Post, $"{Root}/{id}/duplicate", new DuplicateDashboardRequest("  Mine  "), key);
        first.StatusCode.Should().Be(HttpStatusCode.Created, await first.Content.ReadAsStringAsync());
        retry.StatusCode.Should().Be(HttpStatusCode.Created, await retry.Content.ReadAsStringAsync());
        var copyId = await first.Content.ReadFromJsonAsync<Guid>();
        (await retry.Content.ReadFromJsonAsync<Guid>()).Should().Be(copyId, "the same Idempotency-Key never makes a second copy");

        var copy = await GetAsync(_member, copyId);
        copy.Name.Should().Be("Mine");
        copy.IsOwner.Should().BeTrue();
        copy.Visibility.Should().Be("Private");
        var widget = copy.Widgets.Should().ContainSingle().Which;
        widget.Title.Should().Be("Widget");
        widget.Figures.SomeBoardsHidden.Should().BeTrue("the member cannot read the secret board, so the copied widget shows it as left out");
        widget.Figures.Total.Should().Be(1, "only the open board is counted for the member");
        (await TryGetAsync(_a.User, copyId)).StatusCode.Should().Be(HttpStatusCode.NotFound, "the copy is private to the member");

        var after = await GetAsync(_a.User, id);
        after.Version.Should().Be(before.Version);
        after.Name.Should().Be("Team numbers");
        after.Widgets.Should().ContainSingle();
    }

    [Fact]
    public async Task APersonOutsideTheWorkspaceCannotDuplicateItsDashboardsAndIsAnsweredLikeAMadeUpWorkspace()
    {
        var id = await CreateAsync(_a.User, "Team numbers");
        (await ShareAsync(_a.User, id, DashboardVisibility.Workspace, 1)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var found = await SendAsync(_b.User, HttpMethod.Post, $"{Root}/{id}/duplicate", new DuplicateDashboardRequest("Stolen"));
        var made = await SendAsync(_b.User, HttpMethod.Post, $"/api/v1/workspaces/{Guid.NewGuid()}/dashboards/{id}/duplicate", new DuplicateDashboardRequest("Stolen"));

        made.StatusCode.Should().BeOneOf(new[] { HttpStatusCode.NotFound, HttpStatusCode.Forbidden });
        found.StatusCode.Should().Be(made.StatusCode);
    }

    [Fact]
    public async Task ThePersonFilterOfTheWorkReportStaysInsideTheBoardsTheCallerMayRead()
    {
        async Task<JsonNode> ReportAsync(User who, Guid person)
        {
            var response = await SendAsync(who, HttpMethod.Get, $"/api/v1/workspaces/{_a.WorkspaceId}/work-report?assigneeId={person}");
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            return JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        }

        var forOwner = await ReportAsync(_a.User, _member.Id);
        forOwner["report"]!["total"]!.GetValue<int>().Should().Be(2, "the owner reads both boards where the member has work");

        var forMember = await ReportAsync(_member, _member.Id);
        forMember["report"]!["total"]!.GetValue<int>().Should().Be(1, "the member's own work on the private board is not theirs to see through the filter");

        var forAdmin = await ReportAsync(_admin, _member.Id);
        forAdmin["report"]!["total"]!.GetValue<int>().Should().Be(1, "an admin who cannot read the private board cannot count it either");
    }
}
