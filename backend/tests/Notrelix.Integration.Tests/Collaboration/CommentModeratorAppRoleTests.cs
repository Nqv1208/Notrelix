using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.Collaboration.Comments;
using Notrelix.Domain.Governance.Permissions;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.SharedKernel.Ordering;
using Notrelix.Domain.WorkManagement.BoardGroups;
using Notrelix.Domain.WorkManagement.Boards;
using Notrelix.Domain.WorkManagement.Items;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Integration.Tests.Rls;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Collaboration;

/// <summary>
/// UC-COL-C02 and UC-COL-F07 over HTTP on the application login through the production host (real PostgreSQL, row-level
/// security on, real pipeline): who may delete, and bring back, another person's comment (owner decision 2026-12-06). The
/// workspace Owner and Admin and the Manager of the board or page the comment belongs to may; a Member, a Guest and a person
/// of another tenant may not, a board Manager only on their own board, and the audit fact names the moderator as actor and
/// the original author. The comment list tells each reader whether Delete is theirs.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class CommentModeratorAppRoleTests : IAsyncLifetime
{
    private const string BoardKind = "work-management.board";
    private const string PageKind = "documents.page";
    private const string ItemKind = "work-management.board-item";
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private User _author = null!;
    private User _member = null!;
    private User _boardManager = null!;
    private User _pageManager = null!;
    private User _admin = null!;
    private User _guest = null!;
    private Guid _item1;
    private Guid _item2;
    private Guid _commentOnBoard1;
    private Guid _commentOnBoard2;
    private Guid _commentOnPage;
    private WebApplicationFactory<Program>? _factory;

    public CommentModeratorAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "a-comment-mod@example.com", "Acm", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "b-comment-mod@example.com", "Bcm", "hash");
        _author = await AppRoleMembers.AddAsync(_fixture, _a, "CmAuthor", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        _member = await AppRoleMembers.AddAsync(_fixture, _a, "CmMember", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        _boardManager = await AppRoleMembers.AddAsync(_fixture, _a, "CmBoardMgr", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        _pageManager = await AppRoleMembers.AddAsync(_fixture, _a, "CmPageMgr", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        _admin = await AppRoleMembers.AddAsync(_fixture, _a, "CmAdmin", WorkspaceRole.Admin, WorkspaceMemberStatus.Active, "hash");
        _guest = await AppRoleMembers.AddAsync(_fixture, _a, "CmGuest", WorkspaceRole.Guest, WorkspaceMemberStatus.Active, "hash");

        var owner = _a.User.Id;
        var board1 = Board.Create(_a.AccountId, _a.WorkspaceId, owner, "Board one", null, Now);
        var board2 = Board.Create(_a.AccountId, _a.WorkspaceId, owner, "Board two", null, Now);
        var group1 = BoardGroup.Create(_a.AccountId, _a.WorkspaceId, board1.Id, "Todo", Color.Create("#808080"), FractionalIndex.Create("a0"), owner, Now);
        var group2 = BoardGroup.Create(_a.AccountId, _a.WorkspaceId, board2.Id, "Todo", Color.Create("#808080"), FractionalIndex.Create("a0"), owner, Now);
        var item1 = BoardItem.CreateRoot(_a.AccountId, _a.WorkspaceId, board1.Id, group1.Id, "Task one", FractionalIndex.Create("a0"), owner, Now);
        var item2 = BoardItem.CreateRoot(_a.AccountId, _a.WorkspaceId, board2.Id, group2.Id, "Task two", FractionalIndex.Create("a0"), owner, Now);
        Comment On(string kind, Guid id) => Comment.Create(
            _a.AccountId, _a.WorkspaceId, ResourceRef.Create(ResourceKind.Create(kind), id, _a.WorkspaceId), "Hello", _author.Id, Now);
        var c1 = On(ItemKind, item1.Id);
        var c2 = On(ItemKind, item2.Id);
        var c3 = On(PageKind, _a.PageId);

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        ctx.Boards.AddRange(board1, board2);
        ctx.BoardGroups.AddRange(group1, group2);
        ctx.BoardItems.AddRange(item1, item2);
        ctx.Comments.AddRange(c1, c2, c3);
        ResourcePermission Grant(string kind, Guid id, User who, PermissionLevel level) => ResourcePermission.Grant(
            _a.AccountId, _a.WorkspaceId, ResourceKind.Create(kind), id, PermissionSubjectType.User, who.Id, level, owner, Now);
        ctx.ResourcePermissions.AddRange(
            Grant(BoardKind, board1.Id, _boardManager, PermissionLevel.Manager),
            Grant(PageKind, _a.PageId, _pageManager, PermissionLevel.Manager),
            Grant(BoardKind, board1.Id, _guest, PermissionLevel.Commenter),
            Grant(PageKind, _a.PageId, _guest, PermissionLevel.Commenter));
        await ctx.SaveChangesAsync();

        (_item1, _item2) = (item1.Id, item2.Id);
        (_commentOnBoard1, _commentOnBoard2, _commentOnPage) = (c1.Id, c2.Id, c3.Id);
    }

    public Task DisposeAsync()
    {
        _factory?.Dispose();
        return Task.CompletedTask;
    }

    private WebApplicationFactory<Program> Factory => _factory ??= AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);

    private async Task<(HttpStatusCode Status, string Body)> SendAsync(User who, HttpMethod method, string url)
    {
        var factory = Factory;
        string token;
        using (var scope = factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        using var request = new HttpRequestMessage(method, url);
        if (method == HttpMethod.Post) request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var response = await client.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private Task<(HttpStatusCode Status, string Body)> DeleteAsync(User who, Guid commentId) =>
        SendAsync(who, HttpMethod.Delete, $"/api/v1/comments/{commentId}?expectedVersion=1");

    private Task<(HttpStatusCode Status, string Body)> RestoreAsync(User who, Guid commentId) =>
        SendAsync(who, HttpMethod.Post, $"/api/v1/comments/{commentId}/restore");

    private async Task<object?> ScalarAsync(string sql, params (string, object)[] parameters)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        return await command.ExecuteScalarAsync();
    }

    private async Task<bool> IsLiveAsync(Guid commentId) =>
        await ScalarAsync("SELECT deleted_at FROM collab.comments WHERE id = @c", ("c", commentId)) is DBNull;

    private async Task<long> FactsAsync(string action, Guid? actor = null) => (long)(await ScalarAsync(
        "SELECT count(*) FROM audit.audit_logs WHERE action = @a AND (@u::uuid IS NULL OR actor_user_id = @u)",
        ("a", action), ("u", (object?)actor ?? DBNull.Value)))!;

    // ---------------------------------------------------------------- who may not

    [Fact]
    public async Task AMember_IsRefused_AndNothingIsDeletedOrAudited()
    {
        foreach (var comment in new[] { _commentOnBoard1, _commentOnBoard2, _commentOnPage })
        {
            var (status, _) = await DeleteAsync(_member, comment);
            status.Should().Be(HttpStatusCode.Forbidden);
            (await IsLiveAsync(comment)).Should().BeTrue();
        }

        (await FactsAsync("ModerateDeleteComment")).Should().Be(0);
    }

    [Fact]
    public async Task AGuest_IsRefused_AndSoIsSomeoneOfAnotherTenant()
    {
        foreach (var comment in new[] { _commentOnBoard1, _commentOnPage })
        {
            (await DeleteAsync(_guest, comment)).Status.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
            (await IsLiveAsync(comment)).Should().BeTrue();
        }

        var (status, _) = await DeleteAsync(_b.User, _commentOnBoard1);
        status.Should().Be(HttpStatusCode.NotFound, "a stranger learns nothing about the comment");
        (await IsLiveAsync(_commentOnBoard1)).Should().BeTrue();
        (await FactsAsync("ModerateDeleteComment")).Should().Be(0);
    }

    [Fact]
    public async Task ABoardManager_DeletesOnTheirOwnBoardOnly_NotOnAnotherBoardOrAPage()
    {
        (await DeleteAsync(_boardManager, _commentOnBoard2)).Status.Should().Be(HttpStatusCode.Forbidden);
        (await DeleteAsync(_boardManager, _commentOnPage)).Status.Should().Be(HttpStatusCode.Forbidden);
        (await IsLiveAsync(_commentOnBoard2)).Should().BeTrue();
        (await IsLiveAsync(_commentOnPage)).Should().BeTrue();

        (await DeleteAsync(_boardManager, _commentOnBoard1)).Status.Should().Be(HttpStatusCode.NoContent);
        (await IsLiveAsync(_commentOnBoard1)).Should().BeFalse();
    }

    [Fact]
    public async Task APageManager_DeletesOnTheirOwnPageOnly()
    {
        (await DeleteAsync(_pageManager, _commentOnBoard1)).Status.Should().Be(HttpStatusCode.Forbidden);
        (await IsLiveAsync(_commentOnBoard1)).Should().BeTrue();

        (await DeleteAsync(_pageManager, _commentOnPage)).Status.Should().Be(HttpStatusCode.NoContent);
        (await IsLiveAsync(_commentOnPage)).Should().BeFalse();
    }

    // ---------------------------------------------------------------- who may, and the audit fact

    [Fact]
    public async Task TheWorkspaceOwnerAndAdmin_DeleteAnyComment_AndEachDeleteIsAuditedWithActorAndAuthor()
    {
        (await DeleteAsync(_a.User, _commentOnBoard2)).Status.Should().Be(HttpStatusCode.NoContent);
        (await DeleteAsync(_admin, _commentOnPage)).Status.Should().Be(HttpStatusCode.NoContent);

        (await IsLiveAsync(_commentOnBoard2)).Should().BeFalse();
        (await IsLiveAsync(_commentOnPage)).Should().BeFalse();
        (await FactsAsync("ModerateDeleteComment", _a.User.Id)).Should().Be(1);
        (await FactsAsync("ModerateDeleteComment", _admin.Id)).Should().Be(1);
        (await ScalarAsync("SELECT count(*) FROM audit.audit_logs WHERE action = 'ModerateDeleteComment' AND subject_id = @a AND resource_id IN (@c1, @c2)",
            ("a", _author.Id), ("c1", _commentOnBoard2), ("c2", _commentOnPage))).Should().Be(2L, "the original author is named on each fact");
        (await ScalarAsync("SELECT count(*) FROM audit.audit_logs WHERE action = 'ModerateDeleteComment' AND (after_json::text LIKE '%Hello%' OR metadata_json::text LIKE '%Hello%')"))
            .Should().Be(0L, "the comment text is never part of the fact");
    }

    [Fact]
    public async Task TheAuthorsOwnDelete_IsNotAModerationFact()
    {
        (await DeleteAsync(_author, _commentOnBoard1)).Status.Should().Be(HttpStatusCode.NoContent);

        (await IsLiveAsync(_commentOnBoard1)).Should().BeFalse();
        (await FactsAsync("ModerateDeleteComment")).Should().Be(0);
    }

    // ---------------------------------------------------------------- the list tells the reader whether Delete is theirs

    [Fact]
    public async Task TheCommentList_ShowsDeleteToModeratorsAndAuthorsOnly()
    {
        async Task<bool> CanDeleteAsync(User who, string url, Guid comment)
        {
            var (status, body) = await SendAsync(who, HttpMethod.Get, url);
            status.Should().Be(HttpStatusCode.OK);
            return JsonNode.Parse(body)!.AsArray().Single(c => c!["id"]!.GetValue<Guid>() == comment)!["canDelete"]!.GetValue<bool>();
        }

        var board1 = $"/api/v1/board-items/{_item1}/comments";
        (await CanDeleteAsync(_member, board1, _commentOnBoard1)).Should().BeFalse();
        (await CanDeleteAsync(_boardManager, board1, _commentOnBoard1)).Should().BeTrue();
        (await CanDeleteAsync(_a.User, board1, _commentOnBoard1)).Should().BeTrue();
        (await CanDeleteAsync(_admin, board1, _commentOnBoard1)).Should().BeTrue();
        (await CanDeleteAsync(_author, board1, _commentOnBoard1)).Should().BeTrue("an author deletes their own");
        (await CanDeleteAsync(_boardManager, $"/api/v1/board-items/{_item2}/comments", _commentOnBoard2)).Should().BeFalse("not their board");
        (await CanDeleteAsync(_pageManager, $"/api/v1/pages/{_a.PageId}/comments", _commentOnPage)).Should().BeTrue();
        (await CanDeleteAsync(_member, $"/api/v1/pages/{_a.PageId}/comments", _commentOnPage)).Should().BeFalse();
    }

    // ---------------------------------------------------------------- UC-COL-F07: bringing a comment back

    [Fact]
    public async Task TheAuthor_UndoesTheirOwnDelete_ButNotOneAModeratorMade()
    {
        (await DeleteAsync(_author, _commentOnBoard1)).Status.Should().Be(HttpStatusCode.NoContent);
        (await RestoreAsync(_author, _commentOnBoard1)).Status.Should().Be(HttpStatusCode.NoContent);
        (await IsLiveAsync(_commentOnBoard1)).Should().BeTrue();

        (await DeleteAsync(_a.User, _commentOnBoard2)).Status.Should().Be(HttpStatusCode.NoContent);
        (await RestoreAsync(_author, _commentOnBoard2)).Status.Should().Be(HttpStatusCode.Forbidden);
        (await IsLiveAsync(_commentOnBoard2)).Should().BeFalse("a moderator's delete is not the author's to undo");
    }

    [Fact]
    public async Task AModerator_BringsBackAnyComment_AMemberCannot_AndTheRestoreIsAudited()
    {
        (await DeleteAsync(_author, _commentOnBoard1)).Status.Should().Be(HttpStatusCode.NoContent);

        (await RestoreAsync(_member, _commentOnBoard1)).Status.Should().Be(HttpStatusCode.Forbidden);
        (await RestoreAsync(_pageManager, _commentOnBoard1)).Status.Should().Be(HttpStatusCode.Forbidden);
        (await IsLiveAsync(_commentOnBoard1)).Should().BeFalse();

        (await RestoreAsync(_boardManager, _commentOnBoard1)).Status.Should().Be(HttpStatusCode.NoContent);
        (await IsLiveAsync(_commentOnBoard1)).Should().BeTrue();
        (await FactsAsync("ModerateRestoreComment", _boardManager.Id)).Should().Be(1);
    }

    [Fact]
    public async Task ALiveComment_AStranger_AndAMissingComment_AreNotFound()
    {
        (await RestoreAsync(_a.User, _commentOnBoard1)).Status.Should().Be(HttpStatusCode.NotFound);
        (await DeleteAsync(_author, _commentOnBoard1)).Status.Should().Be(HttpStatusCode.NoContent);
        (await RestoreAsync(_b.User, _commentOnBoard1)).Status.Should().Be(HttpStatusCode.NotFound);
        (await RestoreAsync(_a.User, Guid.NewGuid())).Status.Should().Be(HttpStatusCode.NotFound);
    }
}
