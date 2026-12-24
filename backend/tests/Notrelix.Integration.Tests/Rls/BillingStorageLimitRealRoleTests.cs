using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.Chat.Messages;
using Notrelix.Domain.Chat.Spaces;
using Notrelix.Domain.Collaboration.Attachments;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.SharedKernel.Ordering;
using Notrelix.Domain.WorkManagement.BoardGroups;
using Notrelix.Domain.WorkManagement.Items;
using Notrelix.Domain.Workspaces.Workspaces;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The storage of a plan, over HTTP on the application role with the real gate, the real lock and files on disk. The Free plan
/// stores 2 GB for the whole account; the bytes that fill it belong to another workspace the uploader may not see.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class BillingStorageLimitRealRoleTests : IAsyncLifetime
{
    private const long FreePlanBytes = 2L * 1024 * 1024 * 1024;
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4, 5, 6, 7, 8];

    public const string OnItem = "a file on an item";
    public const string OnPage = "a file on a page";
    public const string OnMessage = "a file on a chat message";

    private readonly AppRoleTestContainer _fixture;
    private readonly string _files = Path.Combine(Path.GetTempPath(), $"notrelix-storage-limit-{Guid.NewGuid():N}");
    private WebApplicationFactory<Program> _host = null!;
    private AppRoleTenant _a = null!;
    private Guid _itemId;
    private Guid _messageId;
    private Guid _otherWorkspaceId;

    public BillingStorageLimitRealRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "storage-limit@example.com", "Storage", "hash");
        await SeedAsync((db, now) =>
        {
            var owner = _a.User.Id;
            var group = BoardGroup.Create(_a.AccountId, _a.WorkspaceId, _a.BoardId, "Todo", Color.Create("#808080"), FractionalIndex.Create("a0"), owner, now);
            var item = BoardItem.CreateRoot(_a.AccountId, _a.WorkspaceId, _a.BoardId, group.Id, "Task", FractionalIndex.Create("a0"), owner, now);
            var channel = Space.CreateChannel(_a.AccountId, _a.WorkspaceId, SpaceKind.ChannelPrivate, "files", null, null, 1, owner, now);
            var message = Message.CreateUserMessage(_a.AccountId, _a.WorkspaceId, channel.Id, 1, owner, "see the file", "storage-limit-message", null, now);
            var other = Workspace.Create(_a.AccountId, Guid.CreateVersion7(), "Elsewhere", $"ws-{Guid.NewGuid():N}"[..16], now);
            db.AddRange(group, item, channel, message, other);
            (_itemId, _messageId, _otherWorkspaceId) = (item.Id, message.Id, other.Id);
        });
        _host = AppRoleHost.CreateFactory(
            _fixture, _fixture.AppConnectionString, new Dictionary<string, string?> { ["Storage:BasePath"] = _files });
    }

    public Task DisposeAsync()
    {
        _host.Dispose();
        if (Directory.Exists(_files)) Directory.Delete(_files, recursive: true);
        return Task.CompletedTask;
    }

    // ───────────────────────── Seeds, requests and reads ─────────────────────────

    private async Task SeedAsync(Action<Notrelix.Infrastructure.Data.ApplicationDbContext, DateTimeOffset> seed)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        seed(owner, DateTimeOffset.UtcNow);
        await owner.SaveChangesAsync();
    }

    /// <summary>A stored file of <paramref name="bytes"/> in the account's other workspace. Only its row matters here.</summary>
    private Task StoreElsewhereAsync(long bytes) => SeedAsync((db, now) => db.Attachments.Add(Attachment.CreateStoredFile(
        _a.AccountId, _otherWorkspaceId, ResourceRef.Create(ResourceKind.Create("documents.page"), Guid.CreateVersion7(), _otherWorkspaceId),
        AttachmentType.Document, "archive.zip", bytes, "application/zip", $"{_a.AccountId:N}/{_otherWorkspaceId:N}/{Guid.NewGuid():N}",
        long.MaxValue, 0, 10, _a.User.Id, now)));

    private string RouteOf(string place) => place switch
    {
        OnItem => $"/api/v1/board-items/{_itemId}/attachments/files",
        OnPage => $"/api/v1/pages/{_a.PageId}/attachments/files",
        _ => $"/api/v1/workspaces/{_a.WorkspaceId}/chat/messages/{_messageId}/attachments",
    };

    private sealed record Answer(HttpStatusCode Status, string Text)
    {
        public bool Succeeded => (int)Status is >= 200 and < 300;
        public string? Member(string name) => JsonNode.Parse(Text)?[name]?.ToString();
    }

    private async Task<Answer> SendAsync(HttpMethod method, string url, HttpContent? content = null)
    {
        using var client = _host.CreateClient();
        using (var scope = _host.Services.CreateScope())
            client.DefaultRequestHeaders.Authorization = new("Bearer", scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(_a.User));
        using var request = new HttpRequestMessage(method, url) { Content = content };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        using var response = await client.SendAsync(request);
        return new Answer(response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private Task<Answer> UploadAsync(string place) =>
        SendAsync(HttpMethod.Post, RouteOf(place), new MultipartFormDataContent { { new ByteArrayContent(Png), "file", "photo.png" } });

    private async Task<long> StoredHereAsync()
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT count(*) FROM collab.attachments WHERE workspace_id = @w", connection);
        command.Parameters.AddWithValue("w", _a.WorkspaceId);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private int FilesOnDisk() => Directory.Exists(_files) ? Directory.GetFiles(_files, "*", SearchOption.AllDirectories).Length : 0;

    public static TheoryData<string> Places() => new() { OnItem, OnPage, OnMessage };

    // ───────────────────────── The limit ─────────────────────────

    [Theory]
    [MemberData(nameof(Places))]
    public async Task AFileThatFillsTheLastByte_IsStored_AndTheNextOneIsRefusedWithTheReason(string place)
    {
        await StoreElsewhereAsync(FreePlanBytes - Png.Length);

        var last = await UploadAsync(place);
        last.Status.Should().Be(HttpStatusCode.Created, last.Text);

        var refused = await UploadAsync(place);
        refused.Status.Should().Be(HttpStatusCode.UnprocessableEntity, refused.Text);
        refused.Member("errorCode").Should().Be("attachment.storage_limit_reached");
        refused.Member("planReason").Should().Be("limit_reached");
        (await StoredHereAsync()).Should().Be(1);
        FilesOnDisk().Should().Be(1);
    }

    [Theory]
    [MemberData(nameof(Places))]
    public async Task AFileOneByteTooBig_IsRefused_AndLeavesNeitherRowNorObject(string place)
    {
        await StoreElsewhereAsync(FreePlanBytes - Png.Length + 1);

        var refused = await UploadAsync(place);

        refused.Status.Should().Be(HttpStatusCode.UnprocessableEntity, refused.Text);
        refused.Member("planReason").Should().Be("limit_reached");
        (await StoredHereAsync()).Should().Be(0);
        FilesOnDisk().Should().Be(0);
    }

    [Fact]
    public async Task UploadsAtOnceInDifferentPlaces_NeverShareTheLastBytes()
    {
        await StoreElsewhereAsync(FreePlanBytes - (2 * Png.Length));

        var answers = await Task.WhenAll(new[] { OnItem, OnPage, OnMessage, OnItem, OnPage, OnMessage }.Select(UploadAsync));

        answers.Count(a => a.Status == HttpStatusCode.Created).Should().Be(2, string.Join(" | ", answers.Select(a => a.Text)));
        answers.Where(a => !a.Succeeded).Should().OnlyContain(a =>
            a.Status == HttpStatusCode.UnprocessableEntity && a.Member("planReason") == "limit_reached");
        (await StoredHereAsync()).Should().Be(2);
        FilesOnDisk().Should().Be(2);
    }

    [Fact]
    public async Task AnAccountOverItsLimit_KeepsItsFiles_AndMayOpenAndDeleteThem()
    {
        var made = await UploadAsync(OnItem);
        made.Status.Should().Be(HttpStatusCode.Created, made.Text);
        await StoreElsewhereAsync(FreePlanBytes * 5);
        var files = $"/api/v1/board-items/{_itemId}/attachments";
        var file = $"{files}/{made.Member("id")}";

        (await SendAsync(HttpMethod.Get, files)).Text.Should().Contain("photo.png");
        (await SendAsync(HttpMethod.Get, $"{file}/content")).Status.Should().Be(HttpStatusCode.OK);
        (await UploadAsync(OnItem)).Member("planReason").Should().Be("limit_reached");
        var deleted = await SendAsync(HttpMethod.Delete, file);
        deleted.Succeeded.Should().BeTrue(deleted.Text);
    }

    [Fact]
    public async Task ALink_StoresNoBytes_SoItIsNeverRefused()
    {
        await StoreElsewhereAsync(FreePlanBytes);

        var link = await SendAsync(HttpMethod.Post, $"/api/v1/board-items/{_itemId}/attachments", new StringContent(
            """{"filename":"Spec","url":"https://example.com/spec"}""", System.Text.Encoding.UTF8, "application/json"));

        link.Succeeded.Should().BeTrue(link.Text);
    }
}
