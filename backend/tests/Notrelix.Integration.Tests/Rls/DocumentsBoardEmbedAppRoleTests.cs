using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.Documents.Blocks;
using Notrelix.Domain.Documents.Pages;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.SharedKernel.Ordering;
using Notrelix.Domain.WorkManagement.Boards;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using JsonValue = Notrelix.Domain.SharedKernel.JsonValue;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// UC-DCT-I05 (LD27): a page that holds a Board block never opens the board for its reader. On real Postgres, through
/// the production host on the application role: a member who may view and edit the page but holds no right on the
/// private board gets the board read refused exactly as a made-up board id is, and the page's own block read returns
/// only the stored reference (<c>boardId</c>), never a board title, group or item. Sharing the page (a Governance page
/// permission) writes no board permission and opens no board read.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class DocumentsBoardEmbedAppRoleTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private const string BoardTitle = "Quarterly layoffs plan";
    private const string Text = "{\"v\":1,\"runs\":[{\"text\":\"hi\",\"marks\":[]}]}";

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private User _member = null!;
    private User _guest = null!;
    private Guid _boardId;
    private Guid _pageId;
    private WebApplicationFactory<Program>? _factory;

    public DocumentsBoardEmbedAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "a-docs-i05@example.com", "Aaa", "hash");
        _member = await AppRoleMembers.AddAsync(_fixture, _a, "EmbedMember", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        _guest = await AppRoleMembers.AddAsync(_fixture, _a, "EmbedGuest", WorkspaceRole.Guest, WorkspaceMemberStatus.Active, "hash");

        var owner = _a.User.Id;
        var board = Board.Create(_a.AccountId, _a.WorkspaceId, owner, BoardTitle, null, Now, BoardVisibility.Private);
        var page = Page.Create(_a.AccountId, _a.WorkspaceId, "Planning", owner, Now);
        var embed = Block.CreateRoot(_a.AccountId, _a.WorkspaceId, page.Id, BlockType.Board,
            BlockContent.Create(JsonValue.Create("{}")), FractionalIndex.Create("a0"), owner, Now,
            BlockProperties.Create(JsonValue.Create($"{{\"boardId\":\"{board.Id}\"}}")));
        var text = Block.CreateRoot(_a.AccountId, _a.WorkspaceId, page.Id, BlockType.Text,
            BlockContent.Create(JsonValue.Create(Text)), FractionalIndex.Create("a1"), owner, Now);

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        ctx.Boards.Add(board);
        ctx.Pages.Add(page);
        ctx.Blocks.AddRange(embed, text);
        await ctx.SaveChangesAsync();

        _boardId = board.Id;
        _pageId = page.Id;
    }

    public Task DisposeAsync()
    {
        _factory?.Dispose();
        return Task.CompletedTask;
    }

    private WebApplicationFactory<Program> Factory => _factory ??= AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);

    private async Task<(HttpStatusCode Status, string Body)> SendAsync(
        User who, HttpMethod method, string url, object? json = null)
    {
        var factory = Factory;
        string token;
        using (var scope = factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        using var request = new HttpRequestMessage(method, url);
        if (method != HttpMethod.Get) request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        if (json is not null) request.Content = JsonContent.Create(json);
        using var response = await client.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private Task<(HttpStatusCode Status, string Body)> ReadBoardAsync(User who, Guid? boardId = null) =>
        SendAsync(who, HttpMethod.Get, $"/api/v1/boards/{boardId ?? _boardId}");

    private Task<(HttpStatusCode Status, string Body)> ReadBlocksAsync(User who) =>
        SendAsync(who, HttpMethod.Get, $"/api/v1/pages/{_pageId}/blocks");

    private async Task SharePageAsync(User with, string level)
    {
        var (status, body) = await SendAsync(_a.User, HttpMethod.Post,
            $"/api/v1/resources/documents.page/{_pageId}/permissions",
            new { subjectType = "User", subjectId = with.Id, level });
        status.Should().Be(HttpStatusCode.Created, body);
    }

    private async Task<long> BoardPermissionCountAsync()
    {
        await using var connection = new Npgsql.NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(
            "SELECT (SELECT count(*) FROM governance.resource_permissions WHERE resource_id = @b) " +
            "+ (SELECT count(*) FROM work.board_members WHERE board_id = @b AND user_id <> @o)", connection);
        command.Parameters.AddWithValue("b", _boardId);
        command.Parameters.AddWithValue("o", _a.User.Id);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private async Task AssertBoardStaysClosedAsync(User who, string because)
    {
        var real = await ReadBoardAsync(who);
        var madeUp = await ReadBoardAsync(who, Guid.NewGuid());
        real.Status.Should().BeOneOf([HttpStatusCode.Forbidden, HttpStatusCode.NotFound], because);
        real.Status.Should().Be(madeUp.Status, "a board the person cannot read answers as one that does not exist");
        real.Body.Should().NotContain(BoardTitle);
    }

    private async Task AssertBlockReadHoldsOnlyTheReferenceAsync(User who)
    {
        var (status, body) = await ReadBlocksAsync(who);
        status.Should().Be(HttpStatusCode.OK, body);
        body.Should().Contain(_boardId.ToString(), "the page keeps the stored reference");
        body.Should().NotContain(BoardTitle, "the page read never carries board content");
        using var document = JsonDocument.Parse(body);
        var embeds = Walk(document.RootElement)
            .Where(o => o.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String
                && string.Equals(t.GetString(), "board", StringComparison.OrdinalIgnoreCase))
            .ToList();
        embeds.Should().ContainSingle("the page holds one Board block");
        var properties = embeds[0].GetProperty("properties");
        properties.EnumerateObject().Select(p => p.Name).Should().BeSubsetOf(["boardId", "viewId"]);
        properties.GetProperty("boardId").GetGuid().Should().Be(_boardId);
        embeds[0].GetProperty("content").EnumerateObject().Should().BeEmpty("a Board block carries no board data in its content");
    }

    private static IEnumerable<JsonElement> Walk(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            yield return element;
            foreach (var property in element.EnumerateObject())
                foreach (var inner in Walk(property.Value)) yield return inner;
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
                foreach (var inner in Walk(item)) yield return inner;
        }
    }

    [Fact]
    public async Task Control_ThePageOwner_ReadsTheBoard_SoTheRefusalsBelowAreRealRefusals()
    {
        (await ReadBoardAsync(_a.User)).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task AMemberWhoCanViewAndEditThePage_ButHasNoRightOnTheBoard_GetsTheBoardRefused_AndOnlyTheReferenceInTheBlocks()
    {
        await SharePageAsync(_member, "Editor");

        await AssertBlockReadHoldsOnlyTheReferenceAsync(_member);
        var (edit, body) = await SendAsync(_member, HttpMethod.Post, $"/api/v1/pages/{_pageId}/blocks",
            new { type = "paragraph" });
        edit.Should().BeOneOf([HttpStatusCode.OK, HttpStatusCode.Created], "the member may edit the page: " + body);
        await AssertBoardStaysClosedAsync(_member, "page rights never reach the embedded board");
        (await BoardPermissionCountAsync()).Should().Be(0, "embedding and editing wrote no board grant");
    }

    [Fact]
    public async Task SharingThePageWithAGuest_ShowsThePageButAddsNoBoardGrant_AndTheBoardStaysClosed()
    {
        await SharePageAsync(_guest, "Viewer");

        await AssertBlockReadHoldsOnlyTheReferenceAsync(_guest);
        await AssertBoardStaysClosedAsync(_guest, "a page share is not a board share");
        (await BoardPermissionCountAsync()).Should().Be(0, "the page permission added no board permission or membership");
    }
}
