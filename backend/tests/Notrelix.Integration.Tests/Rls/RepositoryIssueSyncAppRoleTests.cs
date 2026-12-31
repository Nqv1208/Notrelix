using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.SharedKernel.Ordering;
using Notrelix.Domain.WorkManagement.BoardGroups;
using Notrelix.Domain.WorkManagement.Boards;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>UC-WM-Q03 on the real application and worker logins, against a local fake GitHub.</summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class RepositoryIssueSyncAppRoleTests(AppRoleTestContainer fixture) : IAsyncLifetime
{
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private readonly FakeGitHub _github = new();

    public async Task InitializeAsync()
    {
        await fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(fixture, "sync-a@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(fixture, "sync-b@example.com", "Bbb", "hash");
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        await using var context = fixture.CreateOwnerContext(tenant);
        context.BoardGroups.Add(BoardGroup.Create(
            _a.AccountId, _a.WorkspaceId, _a.BoardId, "Todo", Color.Create("#888888"),
            FractionalIndexGenerator.GenerateNKeysBetween(null, null, 1)[0], _a.User.Id, DateTimeOffset.UtcNow));
        await context.SaveChangesAsync();
    }

    public async Task DisposeAsync() => await _github.DisposeAsync();

    [Fact]
    public async Task IssuesAndItemsFollowEachOther_Once_AndStopWithTheLinkersRights()
    {
        using var factory = AppRoleHost.CreateFactory(fixture, fixture.AppConnectionString, _github.Settings);
        using var owner = ClientFor(_a.User, factory);
        using var stranger = ClientFor(_b.User, factory);
        using var provider = factory.CreateClient();
        var workspace = $"/api/v1/workspaces/{_a.WorkspaceId}";

        var connectionId = await ConnectGitHubAsync(owner, workspace);
        var linked = await owner.PostAsync($"{workspace}/integrations/repositories",
            Keyed(new { connectionId, repository = "octo/app" }));
        linked.StatusCode.Should().Be(HttpStatusCode.OK, await linked.Content.ReadAsStringAsync());
        var repositoryId = (await linked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var sync = $"{workspace}/integrations/repositories/{repositoryId}/sync";

        (await stranger.SendAsync(Put(sync, new { boardId = _a.BoardId }))).StatusCode
            .Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
        var foreignBoard = await owner.SendAsync(Put(sync, new { boardId = _b.BoardId }));
        foreignBoard.IsSuccessStatusCode.Should().BeFalse("another workspace's board is never a target");
        var on = await owner.SendAsync(Put(sync, new { boardId = _a.BoardId }));
        on.StatusCode.Should().Be(HttpStatusCode.OK, await on.Content.ReadAsStringAsync());

        var path = new Uri(_github.HookUrl!).AbsolutePath;
        const string Body = "Steps <!-- template --> <script>alert(1)</script>to reproduce List<string>";
        await DeliverIssueAsync(provider, path, "opened", "Broken", Body, "open", "2026-01-01T10:00:00Z");
        await DeliverIssueAsync(provider, path, "opened", "Broken", Body, "open", "2026-01-01T10:00:00Z");
        await WaitForAsync(async () => await CountAsync("SELECT count(*) FROM integration.repository_issue_links") == 1);
        var itemId = (Guid)(await ScalarAsync("SELECT item_id FROM integration.repository_issue_links WHERE issue_number = 1"))!;
        var item = await ItemAsync(owner, itemId);
        item.GetProperty("name").GetString().Should().Be("Broken");
        item.GetProperty("descriptionMd").GetString().Should().Be("Steps  to reproduce List<string>");

        // "edited" can overtake "opened": the item holds the newer text and there is only one.
        var created = DateTimeOffset.UtcNow.AddSeconds(1).ToString("O");
        await DeliverIssueAsync(provider, path, "edited", "Newer text", Body, "open", "2030-01-01T11:00:00Z", 5, created);
        await ProcessedAsync();
        await DeliverIssueAsync(provider, path, "opened", "Older text", Body, "open", "2030-01-01T10:00:00Z", 5, created);
        await ProcessedAsync();
        (await CountAsync("SELECT count(*) FROM work.board_items WHERE name = 'Newer text'")).Should().Be(1);
        (await CountAsync("SELECT count(*) FROM work.board_items WHERE name = 'Older text'")).Should().Be(0);
        // An issue from before sync stays out.
        await DeliverIssueAsync(provider, path, "edited", "From before", Body, "open", "2030-01-01T11:00:00Z", 6, "2020-01-01T00:00:00Z");
        await ProcessedAsync();
        (await CountAsync("SELECT count(*) FROM integration.repository_issue_links")).Should().Be(2);

        // A change at GitHub applies to the item and is not sent back.
        await DeliverIssueAsync(provider, path, "edited", "Broken on save", Body, "open", "2026-01-01T11:00:00Z");
        await WaitForAsync(async () => (await ItemAsync(owner, itemId)).GetProperty("name").GetString() == "Broken on save");
        // An older delivery arriving late changes nothing.
        await DeliverIssueAsync(provider, path, "edited", "Stale", Body, "open", "2026-01-01T10:30:00Z");
        await ProcessedAsync();
        (await ItemAsync(owner, itemId)).GetProperty("name").GetString().Should().Be("Broken on save");
        _github.IssueWrites.Should().BeEmpty();

        // An edit in Notrelix is sent once; the description GitHub holds more of is never overwritten.
        item = await ItemAsync(owner, itemId);
        using var rename = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/board-items/{itemId}")
        {
            Content = Keyed(new { title = "Fixed on save", expectedVersion = item.GetProperty("version").GetInt64() }),
        };
        var renamed = await owner.SendAsync(rename);
        renamed.IsSuccessStatusCode.Should().BeTrue(await renamed.Content.ReadAsStringAsync());
        await WaitForAsync(() => Task.FromResult(!_github.IssueWrites.IsEmpty));
        await DeliverIssueAsync(provider, path, "edited", "Fixed on save", Body, "open", DateTimeOffset.UtcNow.AddMinutes(1).ToString("O"));
        await DeliverIssueAsync(provider, path, "closed", "Fixed on save", Body, "closed", DateTimeOffset.UtcNow.AddMinutes(2).ToString("O"));
        await ProcessedAsync();
        await Task.Delay(TimeSpan.FromSeconds(12));
        _github.IssueWrites.Should().Equal("1 {\"title\":\"Fixed on save\"}");
        (await ItemAsync(owner, itemId)).GetProperty("completedAt").ValueKind.Should().Be(JsonValueKind.String);

        // Another workspace sees none of it, under the application login.
        (await AsTenantAsync(_b, "SELECT count(*) FROM integration.repository_issue_links")).Should().Be(0);
        (await AsTenantAsync(_a, "SELECT count(*) FROM integration.repository_issue_links")).Should().Be(2);

        // Import makes items for the issues without one, skips pull requests, and a second run makes nothing.
        _github.ListedIssues = """
            [{"number":1,"title":"Fixed on save","state":"closed"},
             {"number":2,"title":"Old bug","body":"<img src=x>seen","state":"closed","updated_at":"2025-01-01T00:00:00Z"},
             {"number":3,"title":"A pull request","state":"open","pull_request":{}}]
            """;
        // A rule on new items runs for an item someone makes, never for an imported one.
        var rule = await owner.PostAsync($"{workspace}/automations", Keyed(new
        {
            name = "Tell n8n",
            triggerEvent = "ItemCreated",
            actions = new[] { new { type = "Webhook", configuration = """{"webhookPath":"items"}""" } },
        }));
        rule.StatusCode.Should().Be(HttpStatusCode.Created, await rule.Content.ReadAsStringAsync());
        await EnableAsync(owner, workspace, await rule.Content.ReadFromJsonAsync<Guid>());
        var import = $"{workspace}/integrations/repositories/{repositoryId}/import";
        (await stranger.PostAsync(import, Keyed(new { }))).StatusCode
            .Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
        for (var run = 0; run < 2; run++)
        {
            var started = await owner.PostAsync(import, Keyed(new { }));
            started.StatusCode.Should().Be(HttpStatusCode.OK, await started.Content.ReadAsStringAsync());
            await WaitForAsync(async () => await CountAsync(
                "SELECT count(*) FROM integration.repository_links WHERE import_page IS NULL AND import_finished_at IS NOT NULL") == 1);
            (await CountAsync("SELECT imported_count::bigint FROM integration.repository_links")).Should().Be(run == 0 ? 1 : 0);
        }

        (await CountAsync("SELECT count(*) FROM integration.repository_issue_links")).Should().Be(3);
        (await CountAsync(
            "SELECT count(*) FROM work.board_items WHERE name = 'Old bug' AND description_md = 'seen' AND completed_at IS NOT NULL"))
            .Should().Be(1);
        _github.IssueWrites.Should().HaveCount(1, "an imported item is not sent back");
        await DeliverIssueAsync(provider, path, "opened", "Made while the rule is on", Body, "open", "2030-01-01T11:00:00Z", 9,
            DateTimeOffset.UtcNow.AddSeconds(1).ToString("O"));
        await WaitForAsync(async () => await CountAsync("SELECT count(*) FROM automation.automation_executions") >= 1);
        await Task.Delay(TimeSpan.FromSeconds(3));
        (await CountAsync("SELECT count(*) FROM automation.automation_executions"))
            .Should().Be(1, "the new issue starts the rule, the imported ones did not");

        // An item moved off the chosen board is paused: nothing is sent from it and nothing is applied to it.
        var elsewhere = Board.Create(_a.AccountId, _a.WorkspaceId, _a.User.Id, "Private", null, DateTimeOffset.UtcNow);
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using (var seed = fixture.CreateOwnerContext(system))
        {
            seed.Boards.Add(elsewhere);
            await seed.SaveChangesAsync();
        }

        await ScalarAsync($"UPDATE work.board_items SET board_id = '{elsewhere.Id}', name = 'Secret plan', version = version + 1 WHERE id = '{itemId}' RETURNING 1");
        await DeliverIssueAsync(provider, path, "edited", "From GitHub while away", Body, "closed", DateTimeOffset.UtcNow.AddMinutes(3).ToString("O"));
        await ProcessedAsync();
        await Task.Delay(TimeSpan.FromSeconds(12));
        _github.IssueWrites.Should().HaveCount(1, "the text of an item on another board stays in Notrelix");
        (await CountAsync("SELECT count(*) FROM work.board_items WHERE name = 'Secret plan'")).Should().Be(1);
        await ScalarAsync($"UPDATE work.board_items SET board_id = '{_a.BoardId}', version = version + 1 WHERE id = '{itemId}' RETURNING 1");
        await WaitForAsync(() => Task.FromResult(_github.IssueWrites.Count == 2));

        // The linker loses access: nothing is written any more, and the repository says why.
        await ScalarAsync($"UPDATE workspace.workspace_members SET status = 'Suspended' WHERE user_id = '{_a.User.Id}' RETURNING 1");
        await DeliverIssueAsync(provider, path, "edited", "Written without rights", Body, "open", DateTimeOffset.UtcNow.AddMinutes(4).ToString("O"));
        await WaitForAsync(async () => await CountAsync(
            "SELECT count(*) FROM integration.repository_links WHERE sync_stopped_reason IS NOT NULL") == 1);
        (await CountAsync("SELECT count(*) FROM work.board_items WHERE name = 'Written without rights'")).Should().Be(0);
    }

    private async Task DeliverIssueAsync(
        HttpClient provider, string path, string action, string title, string body, string state, string updatedAt,
        int number = 1, string? createdAt = null)
    {
        var payload = JsonSerializer.Serialize(new
        {
            action,
            issue = new { number, title, body, state, updated_at = updatedAt, created_at = createdAt },
        });
        var content = new StringContent(payload, Encoding.UTF8, "application/json");
        content.Headers.Add("X-GitHub-Event", "issues");
        content.Headers.Add("X-Hub-Signature-256", "sha256=" + Convert.ToHexStringLower(
            HMACSHA256.HashData(Encoding.UTF8.GetBytes(_github.HookSecret!), Encoding.UTF8.GetBytes(payload))));
        (await provider.PostAsync(path, content)).StatusCode.Should().Be(HttpStatusCode.Accepted);
    }

    private Task ProcessedAsync() => WaitForAsync(async () => await CountAsync(
        "SELECT count(*) FROM integration.inbound_webhook_receipts WHERE status <> 'Processed'") == 0);

    private static async Task<JsonElement> ItemAsync(HttpClient owner, Guid itemId)
        => await owner.GetFromJsonAsync<JsonElement>($"/api/v1/board-items/{itemId}");

    private async Task<long> AsTenantAsync(AppRoleTenant tenant, string sql)
    {
        await using var connection = new Npgsql.NpgsqlConnection(fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var scope = new Npgsql.NpgsqlCommand(
            "SELECT set_config('app.current_account_id', @a, true), set_config('app.current_workspace_id', @w, true), " +
            "set_config('app.current_user_id', @u, true)", connection, transaction))
        {
            scope.Parameters.AddWithValue("a", tenant.AccountId.ToString());
            scope.Parameters.AddWithValue("w", tenant.WorkspaceId.ToString());
            scope.Parameters.AddWithValue("u", tenant.User.Id.ToString());
            await scope.ExecuteNonQueryAsync();
        }

        await using var command = new Npgsql.NpgsqlCommand(sql, connection, transaction);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private static async Task EnableAsync(HttpClient owner, string workspace, Guid ruleId)
    {
        var rules = await owner.GetFromJsonAsync<JsonElement>($"{workspace}/automations");
        var version = rules.EnumerateArray().Single(r => r.GetProperty("id").GetGuid() == ruleId).GetProperty("version").GetInt64();
        using var request = new HttpRequestMessage(HttpMethod.Patch, $"{workspace}/automations/{ruleId}/enabled")
        {
            Content = Keyed(new { isEnabled = true, expectedVersion = version }),
        };
        var enabled = await owner.SendAsync(request);
        enabled.IsSuccessStatusCode.Should().BeTrue(await enabled.Content.ReadAsStringAsync());
    }

    private static HttpRequestMessage Put(string url, object body)
        => new(HttpMethod.Put, url) { Content = Keyed(body) };

    private static HttpClient ClientFor(User who, WebApplicationFactory<Program> factory)
    {
        using var scope = factory.Services.CreateScope();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Authorization =
            new("Bearer", scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who));
        return client;
    }

    private static JsonContent Keyed(object body)
    {
        var content = JsonContent.Create(body);
        content.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return content;
    }

    private static async Task<Guid> ConnectGitHubAsync(HttpClient owner, string workspace)
    {
        var authorize = await owner.GetFromJsonAsync<JsonElement>($"{workspace}/integrations/github/authorize");
        var url = new Uri(authorize.GetProperty("authorizeUrl").GetString()!);
        var state = System.Web.HttpUtility.ParseQueryString(url.Query)["state"]!;
        var back = await owner.GetAsync($"/api/v1/integrations/github/callback?code=fake&state={Uri.EscapeDataString(state)}");
        back.Headers.Location!.ToString().Should().Contain("connected=github");
        var list = await owner.GetFromJsonAsync<JsonElement>($"{workspace}/integrations");
        return list.GetProperty("connections")[0].GetProperty("id").GetGuid();
    }

    private async Task<object?> ScalarAsync(string sql)
    {
        await using var connection = new Npgsql.NpgsqlConnection(fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync();
    }

    private async Task<long> CountAsync(string sql) => (long)(await ScalarAsync(sql))!;

    private static async Task WaitForAsync(Func<Task<bool>> condition)
    {
        for (var i = 0; i < 300 && !await condition(); i++) await Task.Delay(100);
        (await condition()).Should().BeTrue();
    }
}
