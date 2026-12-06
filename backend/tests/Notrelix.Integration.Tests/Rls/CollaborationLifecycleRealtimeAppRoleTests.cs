using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.Collaboration.Comments;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.SharedKernel.Ordering;
using Notrelix.Domain.WorkManagement.BoardGroups;
using Notrelix.Domain.WorkManagement.Items;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Infrastructure.Data.Messaging;
using Notrelix.Infrastructure.Data.Notifications;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// UC-COL-F01 and UC-COL-F02 over the production graph on the application role: while its target is in the trash the
/// comments of an item or a page are unreachable (read and write answer NotFound) yet stay stored, and a restore brings
/// them back, so the retention window can purge them only at its end. UC-COL-F04: comments keep only the author's id and read the name live, so a member who left keeps their name, an
/// anonymized person shows the anonymized name with no avatar, and neither loses a comment. UC-COL-H01: a comment sent twice under one Idempotency-Key is one comment with one id, and the key reused with another
/// body is refused. UC-COL-E02: reading, finishing, snoozing and
/// reopening an Inbox entry (written with ExecuteUpdate, which no interceptor sees) stage one per-user realtime fact each,
/// in the request's transaction, and a repeated no-change write stages none.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class CollaborationLifecycleRealtimeAppRoleTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private const string ItemKind = "work-management.board-item";
    private const string PageKind = "documents.page";

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private Guid _itemId;
    private Guid _notificationId;
    private WebApplicationFactory<Program>? _factory;

    public CollaborationLifecycleRealtimeAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "owner-collab-f01@example.com", "Own", "hash");

        var owner = _a.User.Id;
        var group = BoardGroup.Create(_a.AccountId, _a.WorkspaceId, _a.BoardId, "Todo", Color.Create("#808080"), FractionalIndex.Create("a0"), owner, Now);
        var item = BoardItem.CreateRoot(_a.AccountId, _a.WorkspaceId, _a.BoardId, group.Id, "Task", FractionalIndex.Create("a0"), owner, Now);
        _itemId = item.Id;
        await using var ctx = Owner();
        ctx.BoardGroups.Add(group);
        ctx.BoardItems.Add(item);
        foreach (var (kind, id) in new[] { (ItemKind, item.Id), (PageKind, _a.PageId) })
            ctx.Comments.Add(Comment.Create(_a.AccountId, _a.WorkspaceId, ResourceRef.Create(ResourceKind.Create(kind), id, _a.WorkspaceId), "Stays with its target", owner, Now));
        var notification = NotificationItemRecord.Create(
            _a.AccountId, _a.WorkspaceId, "collaboration", "mention.created", NotificationSeverity.Info, "Mentioned", Now,
            resourceType: ItemKind, resourceId: item.Id, body: "You were mentioned");
        ctx.NotificationItems.Add(notification);
        ctx.NotificationRecipients.Add(NotificationRecipientRecord.Create(_a.AccountId, notification.Id, _a.WorkspaceId, owner, Now));
        _notificationId = notification.Id;
        await ctx.SaveChangesAsync();
    }

    public Task DisposeAsync()
    {
        _factory?.Dispose();
        return Task.CompletedTask;
    }

    private WebApplicationFactory<Program> Factory => _factory ??= AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);

    private Notrelix.Infrastructure.Data.ApplicationDbContext Owner()
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        return _fixture.CreateOwnerContext(system);
    }

    private async Task<HttpStatusCode> SendAsync(HttpMethod method, string url, string? json = null)
    {
        string token;
        using (var scope = Factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<Notrelix.Application.Features.Identity.Auth.Sessions.IJwtService>().GenerateAccessToken(_a.User);
        using var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        using var request = new HttpRequestMessage(method, url);
        if (method != HttpMethod.Get) request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        if (json is not null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }

    private async Task<(HttpStatusCode Status, string Body)> PostKeyed(string url, string key, string json)
    {
        string token;
        using (var scope = Factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<Notrelix.Application.Features.Identity.Auth.Sessions.IJwtService>().GenerateAccessToken(_a.User);
        using var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        request.Headers.Add("Idempotency-Key", key);
        using var response = await client.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private Task<HttpStatusCode> Read(string root, Guid id) => SendAsync(HttpMethod.Get, $"/api/v1/{root}/{id}/comments");

    private Task<HttpStatusCode> Write(string root, Guid id) =>
        SendAsync(HttpMethod.Post, $"/api/v1/{root}/{id}/comments", "{\"contentMd\":\"A new comment\"}");

    private async Task<int> StoredComments(Guid target)
    {
        await using var ctx = Owner();
        return await ctx.Comments.IgnoreQueryFilters().CountAsync(c => c.Target.ResourceId == target);
    }

    [Fact]
    public async Task ATrashedItem_HidesItsComments_KeepsThemStored_AndARestoreBringsThemBack()
    {
        (await Read("board-items", _itemId)).Should().Be(HttpStatusCode.OK, "an active item shows its comments");

        await using (var ctx = Owner())
        {
            (await ctx.BoardItems.SingleAsync(i => i.Id == _itemId)).Delete(_a.User.Id, Now.AddMinutes(1));
            await ctx.SaveChangesAsync();
        }

        (await Read("board-items", _itemId)).Should().Be(HttpStatusCode.NotFound, "the comments are unreachable with the item");
        (await Write("board-items", _itemId)).Should().Be(HttpStatusCode.NotFound, "no comment is written on an unavailable target");
        (await SendAsync(HttpMethod.Get, $"/api/v1/board-items/{_itemId}/attachments")).Should().Be(HttpStatusCode.NotFound, "its attachments go with it");
        (await SendAsync(HttpMethod.Get, $"/api/v1/board-items/{_itemId}/following")).Should().Be(HttpStatusCode.NotFound, "and so do its followers");
        (await StoredComments(_itemId)).Should().Be(1, "trash hides, it does not purge");

        await using (var ctx = Owner())
        {
            (await ctx.BoardItems.IgnoreQueryFilters().SingleAsync(i => i.Id == _itemId)).Restore(_a.User.Id, Now.AddMinutes(2));
            await ctx.SaveChangesAsync();
        }

        (await Read("board-items", _itemId)).Should().Be(HttpStatusCode.OK, "a restore brings the comments back");
        (await Write("board-items", _itemId)).Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Created);
    }

    [Fact]
    public async Task AnArchivedItem_KeepsItsCommentsReadable_TakesNoNewOne_AndAnUnarchiveReopensIt()
    {
        await using (var ctx = Owner())
        {
            (await ctx.BoardItems.SingleAsync(i => i.Id == _itemId)).Archive(_a.User.Id, Now.AddMinutes(1));
            await ctx.SaveChangesAsync();
        }

        (await Read("board-items", _itemId)).Should().Be(HttpStatusCode.OK, "the archived card still shows its comments, read-only");
        (await SendAsync(HttpMethod.Get, $"/api/v1/board-items/{_itemId}/attachments")).Should().Be(HttpStatusCode.OK);
        ((int)await Write("board-items", _itemId)).Should().BeInRange(400, 499, "an archived item takes no new comment");
        (await StoredComments(_itemId)).Should().Be(1);

        await using (var ctx = Owner())
        {
            (await ctx.BoardItems.SingleAsync(i => i.Id == _itemId)).Unarchive(_a.User.Id, Now.AddMinutes(2));
            await ctx.SaveChangesAsync();
        }

        (await Write("board-items", _itemId)).Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Created);
    }

    [Fact]
    public async Task ATrashedPage_HidesItsComments_KeepsThemStored_AndARestoreBringsThemBack()
    {
        (await Read("pages", _a.PageId)).Should().Be(HttpStatusCode.OK, "an active page shows its comments");

        await using (var ctx = Owner())
        {
            (await ctx.Pages.SingleAsync(p => p.Id == _a.PageId)).Archive(_a.User.Id, Now.AddMinutes(1));
            await ctx.SaveChangesAsync();
        }

        (await Read("pages", _a.PageId)).Should().NotBe(HttpStatusCode.OK, "the comments of a trashed page are hidden");
        ((int)await Write("pages", _a.PageId)).Should().BeGreaterThanOrEqualTo(400, "no new comment on a trashed page");
        (await StoredComments(_a.PageId)).Should().Be(1, "trash hides, it does not purge");

        await using (var ctx = Owner())
        {
            (await ctx.Pages.SingleAsync(p => p.Id == _a.PageId)).Unarchive(_a.User.Id, Now.AddMinutes(2));
            await ctx.SaveChangesAsync();
        }

        (await Read("pages", _a.PageId)).Should().Be(HttpStatusCode.OK, "a restore brings the comments back");
        (await Write("pages", _a.PageId)).Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Created);
    }

    private async Task<int> InboxFrames()
    {
        await using var ctx = Owner();
        return await ctx.Set<MessagingOutboxMessage>().IgnoreQueryFilters()
            .CountAsync(m => m.StreamKey == $"user:notifications:{_a.User.Id:N}");
    }

    private Task<HttpStatusCode> Inbox(string action, string? json = null) =>
        SendAsync(HttpMethod.Post, $"/api/v1/workspaces/{_a.WorkspaceId}/inbox/{_notificationId}/{action}", json);

    [Fact]
    public async Task InboxReadDoneSnoozeAndReopen_EachStageOneFrameOnTheCallersStream_AndARepeatStagesNone()
    {
        // Starting the host and the seeded entry may stage frames of their own: let the host start, then count from here.
        (await SendAsync(HttpMethod.Get, $"/api/v1/workspaces/{_a.WorkspaceId}/inbox")).Should().Be(HttpStatusCode.OK);
        var seeded = await InboxFrames();

        (await Inbox("read")).Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.NoContent);
        (await InboxFrames()).Should().Be(seeded + 1, "reading a new entry announces to the person's other tabs");

        (await Inbox("read")).Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.NoContent);
        (await InboxFrames()).Should().Be(seeded + 1, "reading it again changes nothing, so announces nothing");

        (await Inbox("done")).Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.NoContent);
        (await InboxFrames()).Should().Be(seeded + 2);

        (await Inbox("reopen")).Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.NoContent);
        (await InboxFrames()).Should().Be(seeded + 3);

        (await Inbox("snooze", $"{{\"until\":\"{DateTimeOffset.UtcNow.AddHours(3):O}\"}}")).Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.NoContent);
        (await InboxFrames()).Should().Be(seeded + 4);
    }

    [Theory]
    [InlineData("board-items")]
    [InlineData("pages")]
    public async Task ADoubleSubmitUnderOneKey_IsOneComment_AndTheKeyWithAnotherBodyIsRefused(string root)
    {
        var target = root == "pages" ? _a.PageId : _itemId;
        var url = $"/api/v1/{root}/{target}/comments";
        var key = Guid.NewGuid().ToString("D");

        var first = await PostKeyed(url, key, "{\"contentMd\":\"Sent twice\"}");
        var second = await PostKeyed(url, key, "{\"contentMd\":\"Sent twice\"}");

        first.Status.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Created);
        second.Status.Should().Be(first.Status, "a replay answers what the first call answered");
        second.Body.Should().Be(first.Body, "the same key returns the first comment id");
        (await StoredComments(target)).Should().Be(2, "the seeded comment and one new comment, not two");

        var reused = await PostKeyed(url, key, "{\"contentMd\":\"Another text\"}");
        reused.Status.Should().Be(HttpStatusCode.Conflict, "a key reused with a different body is refused (the platform rule: 409)");
        (await StoredComments(target)).Should().Be(2);
    }

    private async Task<Dictionary<Guid, (string Name, string? Avatar)>> AuthorsOnTheItem()
    {
        string token;
        using (var scope = Factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<Notrelix.Application.Features.Identity.Auth.Sessions.IJwtService>().GenerateAccessToken(_a.User);
        using var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        using var response = await client.GetAsync($"/api/v1/board-items/{_itemId}/comments");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.EnumerateArray().ToDictionary(
            c => c.GetProperty("userId").GetGuid(),
            c => (c.GetProperty("userName").GetString()!,
                  c.GetProperty("userAvatar").ValueKind == JsonValueKind.Null ? null : c.GetProperty("userAvatar").GetString()));
    }

    [Fact]
    public async Task AMemberWhoLeft_KeepsTheirName_AnAnonymizedPersonShowsTheNewName_AndNoCommentIsLost()
    {
        var left = await AppRoleMembers.AddAsync(_fixture, _a, "Lena", WorkspaceRole.Member, WorkspaceMemberStatus.Removed, "hash");
        var erased = await AppRoleMembers.AddAsync(_fixture, _a, "Eddie", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        await using (var ctx = Owner())
        {
            // One ResourceRef per comment: an owned value shared by two entities is written for only one.
            ResourceRef Target() => ResourceRef.Create(ResourceKind.Create(ItemKind), _itemId, _a.WorkspaceId);
            ctx.Comments.Add(Comment.Create(_a.AccountId, _a.WorkspaceId, Target(), "Written before leaving", left.Id, Now));
            ctx.Comments.Add(Comment.Create(_a.AccountId, _a.WorkspaceId, Target(), "Written by someone later erased", erased.Id, Now));
            await ctx.SaveChangesAsync();
        }

        var before = await AuthorsOnTheItem();
        before[left.Id].Name.Should().Be("Lena", "a member who only left keeps their name on history");
        before[erased.Id].Name.Should().Be("Eddie");
        before[erased.Id].Avatar.Should().NotBeNull();

        // Identity's anonymization (owner decision 3): the name becomes "Deleted user" and the profile data goes; the id stays.
        await using (var connection = new Npgsql.NpgsqlConnection(_fixture.OwnerConnectionString))
        {
            await connection.OpenAsync();
            await using var anonymize = new Npgsql.NpgsqlCommand(
                "UPDATE identity.users SET name = 'Deleted user', avatar = NULL WHERE id = @u", connection);
            anonymize.Parameters.AddWithValue("u", erased.Id);
            await anonymize.ExecuteNonQueryAsync();
        }

        var after = await AuthorsOnTheItem();
        after.Should().ContainKey(erased.Id, "the comment stays with its author id");
        after[erased.Id].Should().Be(("Deleted user", null), "a placeholder author and no profile data");
        after[left.Id].Name.Should().Be("Lena");
        (await StoredComments(_itemId)).Should().Be(3);
    }
}
