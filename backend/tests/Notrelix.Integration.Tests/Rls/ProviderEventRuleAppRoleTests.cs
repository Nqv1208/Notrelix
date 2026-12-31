using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.Identity.Users;
using Notrelix.Integration.Tests.Containers;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>UC-AUT-B08 end to end on the real application and worker logins, against a local fake GitHub.</summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class ProviderEventRuleAppRoleTests(AppRoleTestContainer fixture) : IAsyncLifetime
{
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private readonly FakeGitHub _github = new();

    public async Task InitializeAsync()
    {
        await fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(fixture, "gh-a@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(fixture, "gh-b@example.com", "Bbb", "hash");
    }

    public async Task DisposeAsync() => await _github.DisposeAsync();

    [Fact]
    public async Task ASignedDelivery_StartsTheRuleOnce_AndNothingElseDoes()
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

        // Another tenant sees nothing and cannot unlink it.
        var foreign = await stranger.GetAsync($"{workspace}/integrations/repositories");
        foreign.StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
        var own = await stranger.GetFromJsonAsync<JsonElement>($"/api/v1/workspaces/{_b.WorkspaceId}/integrations/repositories");
        own.GetArrayLength().Should().Be(0);

        var created = await owner.PostAsync($"{workspace}/automations", Keyed(new
        {
            name = "Tell n8n",
            triggerEvent = "ProviderEvent",
            triggerConfiguration = JsonSerializer.Serialize(new { repositoryId, @event = "issue.opened" }),
            actions = new[] { new { type = "Webhook", configuration = """{"webhookPath":"issues"}""" } },
        }));
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var ruleId = await created.Content.ReadFromJsonAsync<Guid>();
        await EnableAsync(owner, workspace, ruleId);

        var path = new Uri(_github.HookUrl!).AbsolutePath;
        const string Body = """{"action":"opened","issue":{"number":1,"title":"Broken"}}""";

        (await DeliverAsync(provider, path, "issues", Body, "not-the-secret")).Should().Be(HttpStatusCode.Unauthorized);
        (await DeliverAsync(provider, path, "issues", Body, _github.HookSecret!)).Should().Be(HttpStatusCode.Accepted);
        (await DeliverAsync(provider, path, "issues", Body, _github.HookSecret!)).Should().Be(HttpStatusCode.Accepted);
        (await DeliverAsync(provider, path, "issues", """{"action":"closed","issue":{"number":1}}""", _github.HookSecret!))
            .Should().Be(HttpStatusCode.Accepted);

        await WaitForAsync(async () => await CountAsync("SELECT count(*) FROM integration.inbound_webhook_receipts WHERE status = 'Processed'") == 2);
        await WaitForAsync(async () => await CountAsync("SELECT count(*) FROM automation.automation_executions") >= 1);
        await Task.Delay(TimeSpan.FromSeconds(3));
        (await CountAsync("SELECT count(*) FROM automation.automation_executions"))
            .Should().Be(1, "one opened delivery, its replay ignored, and the closed event is not this rule's");
    }

    [Fact]
    public async Task AfterADisconnect_TheRepositoryIsLinkedAgain_UnderTheSameId_AndOnlyItsNewAddressAnswers()
    {
        using var factory = AppRoleHost.CreateFactory(fixture, fixture.AppConnectionString, _github.Settings);
        using var owner = ClientFor(_a.User, factory);
        using var provider = factory.CreateClient();
        var workspace = $"/api/v1/workspaces/{_a.WorkspaceId}";
        async Task<HttpResponseMessage> LinkAsync(Guid connectionId) => await owner.PostAsync(
            $"{workspace}/integrations/repositories", Keyed(new { connectionId, repository = "octo/app" }));

        var first = await ConnectGitHubAsync(owner, workspace);
        var link = await LinkAsync(first);
        link.StatusCode.Should().Be(HttpStatusCode.OK, await link.Content.ReadAsStringAsync());
        var id = (await link.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var (oldPath, oldSecret) = (new Uri(_github.HookUrl!).AbsolutePath, _github.HookSecret!);
        (await LinkAsync(first)).IsSuccessStatusCode.Should().BeFalse("a live connection already listens to it");

        using var disconnect = new HttpRequestMessage(HttpMethod.Delete, $"{workspace}/integrations/{first}");
        disconnect.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var disconnected = await owner.SendAsync(disconnect);
        disconnected.IsSuccessStatusCode.Should().BeTrue(await disconnected.Content.ReadAsStringAsync());

        var second = await ConnectGitHubAsync(owner, workspace);
        second.Should().NotBe(first);
        var again = await LinkAsync(second);
        again.StatusCode.Should().Be(HttpStatusCode.OK, await again.Content.ReadAsStringAsync());
        (await again.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid().Should().Be(id, "the rules name this id");

        const string Body = """{"action":"opened","issue":{"number":2}}""";
        (await DeliverAsync(provider, oldPath, "issues", Body, oldSecret)).Should().Be(HttpStatusCode.Unauthorized);
        (await DeliverAsync(provider, new Uri(_github.HookUrl!).AbsolutePath, "issues", Body, _github.HookSecret!))
            .Should().Be(HttpStatusCode.Accepted);
    }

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
        return list.GetProperty("connections").EnumerateArray()
            .Single(c => c.GetProperty("status").GetString() != "Revoked").GetProperty("id").GetGuid();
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

    private static async Task<HttpStatusCode> DeliverAsync(
        HttpClient provider, string path, string eventName, string body, string secret)
    {
        var content = new StringContent(body, Encoding.UTF8, "application/json");
        content.Headers.Add("X-GitHub-Event", eventName);
        content.Headers.Add("X-Hub-Signature-256",
            "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(body))));
        return (await provider.PostAsync(path, content)).StatusCode;
    }

    private async Task<long> CountAsync(string sql)
    {
        await using var connection = new Npgsql.NpgsqlConnection(fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private static async Task WaitForAsync(Func<Task<bool>> condition)
    {
        for (var i = 0; i < 300 && !await condition(); i++) await Task.Delay(100);
        (await condition()).Should().BeTrue();
    }
}
