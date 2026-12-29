using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.WorkManagement.Boards;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The placement projection follows the boards on the production graph: a person works over HTTP on the application
/// role, the outbox delivers each fact to the worker, and after every step the projection holds exactly the items the
/// boards hold, each in its own board and group with its own archive state.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class AnalyticsPlacementLiveFactsAppRoleTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private Guid _otherBoard;
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    public AnalyticsPlacementLiveFactsAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "a-live-placement@example.com", "Aaa", "hash");
        var other = Board.Create(_a.AccountId, _a.WorkspaceId, _a.User.Id, "Other board", null, DateTimeOffset.UtcNow);
        _otherBoard = other.Id;
        await using (var owner = OwnerContext())
        {
            owner.Boards.Add(other);
            await owner.SaveChangesAsync();
        }

        _factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        _client = _factory.CreateClient();
        using var scope = _factory.Services.CreateScope();
        _client.DefaultRequestHeaders.Authorization =
            new("Bearer", scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(_a.User));
    }

    public Task DisposeAsync()
    {
        _client.Dispose();
        _factory.Dispose();
        return Task.CompletedTask;
    }

    private Notrelix.Infrastructure.Data.ApplicationDbContext OwnerContext()
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        return _fixture.CreateOwnerContext(system);
    }

    private async Task<JsonNode?> SendAsync(HttpMethod method, string path, object? body = null)
    {
        using var request = new HttpRequestMessage(method, $"/api/v1{path}");
        if (method != HttpMethod.Get) request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await _client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        response.IsSuccessStatusCode.Should().BeTrue($"{method} {path} answered {(int)response.StatusCode}: {text}");
        return string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text);
    }

    /// <summary>A create answers with the id itself or with the created resource.</summary>
    private async Task<Guid> IdOfAsync(HttpMethod method, string path, object body)
    {
        var answer = (await SendAsync(method, path, body))!;
        return (answer is JsonObject created ? created["id"]! : answer).GetValue<Guid>();
    }

    private async Task<long> VersionAsync(Guid itemId)
    {
        await using var owner = OwnerContext();
        return await owner.BoardItems.IgnoreQueryFilters().Where(i => i.Id == itemId).Select(i => i.Version).SingleAsync();
    }

    private sealed record Placed(Guid ItemId, Guid BoardId, Guid GroupId, bool Archived);

    /// <summary>Waits until the projection equals the boards, then returns it; a projection that never does fails with both sides.</summary>
    private async Task<List<Placed>> SettledAsync(string step)
    {
        List<Placed> boards = [], projected = [];
        for (var deadline = DateTime.UtcNow.AddSeconds(20); DateTime.UtcNow < deadline; await Task.Delay(100))
        {
            await using var owner = OwnerContext();
            boards = await owner.BoardItems.AsNoTracking().Where(i => i.WorkspaceId == _a.WorkspaceId)
                .Select(i => new Placed(i.Id, i.BoardId, i.GroupId, i.IsArchived)).ToListAsync();
            projected = await owner.WorkspaceWorkItemPlacements.AsNoTracking().Where(p => p.WorkspaceId == _a.WorkspaceId)
                .Select(p => new Placed(p.ItemId, p.BoardId, p.GroupId, p.IsArchived)).ToListAsync();
            if (boards.ToHashSet().SetEquals(projected))
                return projected;
        }

        projected.Should().BeEquivalentTo(boards, $"after '{step}' the projection must hold what the boards hold");
        return projected;
    }

    [Fact]
    public async Task ArchiveUnarchiveDeleteAndRestore_AreAllCounted()
    {
        var group = await IdOfAsync(HttpMethod.Post, $"/boards/{_a.BoardId}/groups", new { title = "Todo" });
        var kept = await IdOfAsync(HttpMethod.Post, $"/boards/{_a.BoardId}/items", new { groupId = group, title = "Kept" });
        var item = await IdOfAsync(HttpMethod.Post, $"/boards/{_a.BoardId}/items", new { groupId = group, title = "Worked on" });
        (await SettledAsync("create")).Should().HaveCount(2);

        await SendAsync(HttpMethod.Post, $"/board-items/{item}/archive", new { expectedVersion = await VersionAsync(item) });
        (await SettledAsync("archive")).Single(p => p.ItemId == item).Archived.Should().BeTrue();

        await SendAsync(HttpMethod.Post, $"/board-items/{item}/unarchive?expectedVersion={await VersionAsync(item)}");
        (await SettledAsync("unarchive")).Single(p => p.ItemId == item).Archived.Should().BeFalse();

        await SendAsync(HttpMethod.Delete, $"/board-items/{item}?expectedVersion={await VersionAsync(item)}");
        (await SettledAsync("delete")).Should().ContainSingle("an item in the trash is not counted").Which.ItemId.Should().Be(kept);

        await SendAsync(HttpMethod.Post, $"/board-items/{item}/restore");
        (await SettledAsync("restore")).Should().HaveCount(2);

        var count = await SendAsync(HttpMethod.Get, $"/workspaces/{_a.WorkspaceId}/metrics/work-item-count");
        count!["active"]!.GetValue<int>().Should().Be(2);
        count["archived"]!.GetValue<int>().Should().Be(0);
    }

    [Fact]
    public async Task AMoveToAnotherBoard_TakesTheSubItemsAlong()
    {
        var group = await IdOfAsync(HttpMethod.Post, $"/boards/{_a.BoardId}/groups", new { title = "Todo" });
        var target = await IdOfAsync(HttpMethod.Post, $"/boards/{_otherBoard}/groups", new { title = "Todo" });
        var parent = await IdOfAsync(HttpMethod.Post, $"/boards/{_a.BoardId}/items", new { groupId = group, title = "Parent" });
        var child = await IdOfAsync(HttpMethod.Post, $"/board-items/{parent}/child-items", new { title = "Child" });
        (await SettledAsync("create")).Should().HaveCount(2);

        await SendAsync(HttpMethod.Post, $"/board-items/{parent}/move-to-board", new { boardId = _otherBoard, expectedVersion = await VersionAsync(parent) });

        (await SettledAsync("move to another board")).Should().BeEquivalentTo(
            new[] { new Placed(parent, _otherBoard, target, false), new Placed(child, _otherBoard, target, false) });
    }

    [Fact]
    public async Task DeletingAGroup_KeepsItsArchivedItemsArchived()
    {
        var leaving = await IdOfAsync(HttpMethod.Post, $"/boards/{_a.BoardId}/groups", new { title = "Leaving" });
        var staying = await IdOfAsync(HttpMethod.Post, $"/boards/{_a.BoardId}/groups", new { title = "Staying" });
        var item = await IdOfAsync(HttpMethod.Post, $"/boards/{_a.BoardId}/items", new { groupId = leaving, title = "Old work" });
        await SendAsync(HttpMethod.Post, $"/board-items/{item}/archive", new { expectedVersion = await VersionAsync(item) });
        await SettledAsync("archive");

        long groupVersion;
        await using (var owner = OwnerContext())
            groupVersion = await owner.BoardGroups.Where(g => g.Id == leaving).Select(g => g.Version).SingleAsync();
        await SendAsync(HttpMethod.Delete, $"/board-groups/{leaving}?expectedVersion={groupVersion}&targetGroupId={staying}");

        (await SettledAsync("delete group")).Should().Equal(new Placed(item, _a.BoardId, staying, true));
    }
}
