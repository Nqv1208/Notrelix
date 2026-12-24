using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.Collaboration.Comments;
using Notrelix.Domain.Collaboration.Mentions;
using Notrelix.Domain.Documents.Pages;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.SharedKernel.Ordering;
using Notrelix.Domain.WorkManagement.BoardGroups;
using Notrelix.Domain.WorkManagement.Boards;
using Notrelix.Domain.WorkManagement.Items;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Domain.Workspaces.Spaces;
using Notrelix.Infrastructure.Data.Workspaces;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The collaboration activity report on the application role over real PostgreSQL: comments and mentions on an Item of a Private
/// Board and on a page of a Private Space are counted for the person who may read them and never for a member who may not, a
/// deleted comment, a trashed Item and anything older than the window are left out, no text reaches the answer, and another
/// workspace's comments never show.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class CollaborationActivityReportAppRoleTests : IAsyncLifetime
{
    private const string Text = "the-comment-text";
    private static readonly HttpStatusCode[] Refusals = [HttpStatusCode.Forbidden, HttpStatusCode.NotFound];

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private User _member = null!;
    private User _guest = null!;
    private WebApplicationFactory<Program>? _factory;

    public CollaborationActivityReportAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    private WebApplicationFactory<Program> Factory => _factory ??= AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);

    /// <summary>Monday 00:00 UTC of this week: the seeds sit on both sides of it, so the day the test runs on does not matter.</summary>
    private static readonly DateTimeOffset ThisMonday = Monday(DateTimeOffset.UtcNow);

    private static DateTimeOffset Monday(DateTimeOffset now) =>
        new(now.UtcDateTime.Date.AddDays(-(((int)now.UtcDateTime.DayOfWeek + 6) % 7)), TimeSpan.Zero);

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "collab-activity-a@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "collab-activity-b@example.com", "Bbb", "hash");
        _member = await AppRoleMembers.AddAsync(_fixture, _a, "Mem", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        _guest = await AppRoleMembers.AddAsync(_fixture, _a, "Gst", WorkspaceRole.Guest, WorkspaceMemberStatus.Active, "hash");

        var owner = _a.User.Id;
        var lastSunday = ThisMonday.AddSeconds(-1);
        var old = ThisMonday.AddDays(-7 * 30);

        var secretBoard = Board.Create(_a.AccountId, _a.WorkspaceId, owner, "Secret plan", null, old, BoardVisibility.Private);
        var privateSpace = Space.Create(_a.AccountId, _a.WorkspaceId, "Finance", SpaceVisibility.Private, owner, old);
        var secretPage = Page.Create(_a.AccountId, _a.WorkspaceId, "Salaries", owner, old, spaceId: privateSpace.Id);
        var openGroup = Group(_a, _a.BoardId, old);
        var secretGroup = Group(_a, secretBoard.Id, old);
        var otherGroup = Group(_b, _b.BoardId, old);
        var openItem = Item(_a, _a.BoardId, openGroup.Id, old);
        var trashedItem = Item(_a, _a.BoardId, openGroup.Id, old);
        trashedItem.Delete(owner, old);
        var secretItem = Item(_a, secretBoard.Id, secretGroup.Id, old);
        var otherItem = Item(_b, _b.BoardId, otherGroup.Id, old);

        var deleted = Comment(_a, OnItem(openItem.Id), ThisMonday);
        deleted.Delete(owner, ThisMonday);

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        ctx.Boards.Add(secretBoard);
        ctx.Spaces.Add(privateSpace);
        ctx.SpacePaths.Add(new SpacePathRecord(_a.AccountId, _a.WorkspaceId, privateSpace.Id, privateSpace.Id, 0));
        ctx.Pages.Add(secretPage);
        ctx.BoardGroups.AddRange(openGroup, secretGroup, otherGroup);
        ctx.BoardItems.AddRange(openItem, trashedItem, secretItem, otherItem);
        ctx.Comments.AddRange(
            // Readable by every member: two on the board Item and one on the page this week, one last week, one long ago.
            Comment(_a, OnItem(openItem.Id), ThisMonday), Comment(_a, OnItem(openItem.Id), ThisMonday),
            Comment(_a, OnPage(_a.PageId), ThisMonday), Comment(_a, OnPage(_a.PageId), lastSunday), Comment(_a, OnPage(_a.PageId), old),
            deleted, Comment(_a, OnItem(trashedItem.Id), ThisMonday),
            // Only the owner may read these.
            Comment(_a, OnItem(secretItem.Id), ThisMonday), Comment(_a, OnItem(secretItem.Id), ThisMonday),
            Comment(_a, OnPage(secretPage.Id), ThisMonday),
            Comment(_b, OnItem(otherItem.Id), ThisMonday));
        ctx.PageMentions.AddRange(
            Mention(_a, OnItem(openItem.Id), ThisMonday), Mention(_a, OnPage(_a.PageId), lastSunday), Mention(_a, OnPage(_a.PageId), old),
            Mention(_a, OnItem(secretItem.Id), ThisMonday), Mention(_a, OnPage(secretPage.Id), ThisMonday),
            Mention(_b, OnItem(otherItem.Id), ThisMonday));
        await ctx.SaveChangesAsync();
    }

    private static BoardGroup Group(AppRoleTenant t, Guid boardId, DateTimeOffset at) =>
        BoardGroup.Create(t.AccountId, t.WorkspaceId, boardId, "Todo", Color.Create("#808080"), FractionalIndex.Create("a0"), t.User.Id, at);

    private static BoardItem Item(AppRoleTenant t, Guid boardId, Guid groupId, DateTimeOffset at) =>
        BoardItem.CreateRoot(t.AccountId, t.WorkspaceId, boardId, groupId, "Task", FractionalIndex.Create("a0"), t.User.Id, at);

    private static (string Kind, Guid Id) OnItem(Guid id) => ("work-management.board-item", id);

    private static (string Kind, Guid Id) OnPage(Guid id) => ("documents.page", id);

    private static Comment Comment(AppRoleTenant t, (string Kind, Guid Id) on, DateTimeOffset at) =>
        Notrelix.Domain.Collaboration.Comments.Comment.Create(
            t.AccountId, t.WorkspaceId, ResourceRef.Create(ResourceKind.Create(on.Kind), on.Id, t.WorkspaceId), Text, t.User.Id, at);

    private static Mention Mention(AppRoleTenant t, (string Kind, Guid Id) on, DateTimeOffset at) =>
        Notrelix.Domain.Collaboration.Mentions.Mention.Create(
            t.AccountId, t.WorkspaceId, ResourceRef.Create(ResourceKind.Create(on.Kind), on.Id, t.WorkspaceId),
            MentionType.User, Guid.NewGuid(), t.User.Id, at);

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
        return await client.GetAsync($"/api/v1/workspaces/{workspaceId}/collaboration-report{query}");
    }

    private async Task<(int Boards, int Pages, (int Comments, int Mentions)[] Weeks)> ReportAsync(User who, Guid workspaceId)
    {
        using var response = await GetAsync(who, workspaceId, "?weeks=2");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync();
        body.Should().NotContain(Text, "the report carries counts only");
        var json = JsonNode.Parse(body)!;
        return (json["boardCount"]!.GetValue<int>(), json["pageCount"]!.GetValue<int>(),
            json["perWeek"]!.AsArray().Select(w => (w!["comments"]!.GetValue<int>(), w["mentions"]!.GetValue<int>())).ToArray());
    }

    [Fact]
    public async Task ActivityOnABoardOrPageTheMemberCannotRead_IsNotCounted_ButIsForTheOwner()
    {
        (await ReportAsync(_member, _a.WorkspaceId)).Should().BeEquivalentTo((1, 1, new[] { (1, 1), (3, 1) }));
        (await ReportAsync(_a.User, _a.WorkspaceId)).Should().BeEquivalentTo((2, 2, new[] { (1, 1), (6, 3) }));
    }

    [Fact]
    public async Task AGuestWithNothingSharedReadsAnEmptyReport()
    {
        (await ReportAsync(_guest, _a.WorkspaceId)).Should().BeEquivalentTo((0, 0, new[] { (0, 0), (0, 0) }));
    }

    [Fact]
    public async Task AnotherWorkspacesActivityNeverShows_AndItsReportIsRefused()
    {
        (await ReportAsync(_b.User, _b.WorkspaceId)).Should().BeEquivalentTo((1, 1, new[] { (0, 0), (1, 1) }));
        using var refused = await GetAsync(_a.User, _b.WorkspaceId);
        refused.StatusCode.Should().BeOneOf(Refusals);
        using var tooLong = await GetAsync(_a.User, _a.WorkspaceId, "?weeks=27");
        tooLong.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
