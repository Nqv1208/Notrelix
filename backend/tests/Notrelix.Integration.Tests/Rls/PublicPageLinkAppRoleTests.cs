using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Notrelix.API;
using Notrelix.Domain.Documents.Blocks;
using Notrelix.Domain.Governance.Permissions;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.SharedKernel;
using DomainJson = Notrelix.Domain.SharedKernel.JsonValue;
using Microsoft.AspNetCore.Hosting;
using Notrelix.Domain.SharedKernel.Ordering;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The public page link on the application-role login through the production host (real PostgreSQL, row-level security on,
/// real pipeline). A page manager makes a read-only link; a visitor with no sign-in reads the page by the token and gets
/// text-like blocks only, marked noindex and not cacheable. A wrong, revoked, expired, switched-off or trashed link is the
/// same 404; turning the workspace switch back on revives only links that were not revoked; no write route answers the token;
/// another workspace's page is never reached; only a person who may share the page can make or revoke a link; the token
/// and its digest appear in no log line. The per-page principal is then proven directly against the database. Needs Docker.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class PublicPageLinkAppRoleTests : IAsyncLifetime
{
    private const string PageKind = "documents.page";
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private User _viewer = null!;
    private Guid _privatePageId;
    private Guid _mentionedUser;
    private readonly CapturingLogs _logs = new();
    private WebApplicationFactory<Program>? _factory;

    public PublicPageLinkAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "a-public-page@example.com", "Apl", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "b-public-page@example.com", "Bpl", "hash");
        _viewer = await AppRoleMembers.AddAsync(_fixture, _a, "PlViewer", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        _mentionedUser = Guid.NewGuid();

        var owner = _a.User.Id;
        var runs = $$"""{"v":1,"runs":[{"text":"Hello ","marks":[{"type":"bold"}]},{"text":"Ada","marks":[{"type":"mention","userId":"{{_mentionedUser}}"}]}]}""";
        var privatePage = Notrelix.Domain.Documents.Pages.Page.Create(_a.AccountId, _a.WorkspaceId, "Private plan", owner, Now);
        _privatePageId = privatePage.Id;

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        ctx.Pages.Add(privatePage);
        ctx.Blocks.AddRange(
            Block.CreateRoot(_a.AccountId, _a.WorkspaceId, _a.PageId, BlockType.Heading1, BlockContent.Create(DomainJson.Create("""{"v":1,"runs":[{"text":"Public heading","marks":[]}]}""")), FractionalIndex.Create("a0"), owner, Now),
            Block.CreateRoot(_a.AccountId, _a.WorkspaceId, _a.PageId, BlockType.Text, BlockContent.Create(DomainJson.Create(runs)), FractionalIndex.Create("a1"), owner, Now),
            Block.CreateRoot(_a.AccountId, _a.WorkspaceId, _a.PageId, BlockType.Image, BlockContent.Create(DomainJson.Create("{}")), FractionalIndex.Create("a2"), owner, Now,
                BlockProperties.Create(DomainJson.Create("""{"attachmentId":"11111111-1111-1111-1111-111111111111","alt":"SECRET-ALT"}"""))),
            Block.CreateRoot(_b.AccountId, _b.WorkspaceId, _b.PageId, BlockType.Text, BlockContent.Create(DomainJson.Create("""{"v":1,"runs":[{"text":"TENANT-B-ONLY","marks":[]}]}""")), FractionalIndex.Create("a0"), _b.User.Id, Now));
        await ctx.SaveChangesAsync();
        await ctx.Database.ExecuteSqlRawAsync("UPDATE docs.pages SET visibility = 'Private' WHERE id = {0}", _privatePageId);
        ctx.ResourcePermissions.Add(ResourcePermission.Grant(
            _a.AccountId, _a.WorkspaceId, ResourceKind.Create(PageKind), _privatePageId, PermissionSubjectType.User, _viewer.Id, PermissionLevel.Viewer, owner, Now));
        await ctx.SaveChangesAsync();
        await SqlAsync("UPDATE workspace.workspaces SET settings_allow_public_sharing = true WHERE id IN (@a, @b)", ("a", _a.WorkspaceId), ("b", _b.WorkspaceId));
    }

    public Task DisposeAsync()
    {
        _factory?.Dispose();
        return Task.CompletedTask;
    }

    private WebApplicationFactory<Program> Factory => _factory ??= AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString)
        .WithWebHostBuilder(b => b.ConfigureLogging(l =>
        {
            l.AddProvider(_logs);
            l.SetMinimumLevel(LogLevel.Trace);
            l.AddFilter((string? _, LogLevel _) => true);
        }));

    // ---------------------------------------------------------------- plumbing

    private HttpClient Client(User? who)
    {
        var client = Factory.CreateClient();
        if (who is null) return client;
        using var scope = Factory.Services.CreateScope();
        client.DefaultRequestHeaders.Authorization = new("Bearer", scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who));
        return client;
    }

    private async Task<HttpResponseMessage> SendAsync(User? who, HttpMethod method, string url, object? body = null)
    {
        using var client = Client(who);
        using var request = new HttpRequestMessage(method, url);
        if (method != HttpMethod.Get && method != HttpMethod.Delete) request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        if (body is not null) request.Content = JsonContent.Create(body);
        return await client.SendAsync(request);
    }

    private static string Links(Guid pageId) => $"/api/v1/resources/{PageKind}/{pageId}/share-links";

    private async Task<(Guid LinkId, string Token)> MakeLinkAsync(User who, Guid pageId, int days = 7)
    {
        using var response = await SendAsync(who, HttpMethod.Post, Links(pageId),
            new { level = "Viewer", expiresAt = DateTime.UtcNow.AddDays(days), accessMode = "Public" });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var json = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        return (json["shareLink"]!["id"]!.GetValue<Guid>(), json["rawToken"]!.GetValue<string>());
    }

    private Task<HttpResponseMessage> ReadAsync(string token) => SendAsync(null, HttpMethod.Get, $"/api/v1/public/pages/{token}");

    private async Task<object?> SqlAsync(string sql, params (string, object)[] parameters)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        return await command.ExecuteScalarAsync();
    }

    private Task SetSwitchAsync(bool on) =>
        SqlAsync("UPDATE workspace.workspaces SET settings_allow_public_sharing = @on WHERE id = @w", ("on", on), ("w", _a.WorkspaceId));

    // ---------------------------------------------------------------- what a visitor reads

    [Fact]
    public async Task AVisitorWithNoSignIn_ReadsTheTextBlocks_NoindexAndNotCacheable_AndNothingElse()
    {
        var (_, token) = await MakeLinkAsync(_a.User, _a.PageId);

        using var response = await ReadAsync(token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.GetValues("X-Robots-Tag").Should().ContainSingle().Which.Should().Be("noindex, nofollow");
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        var body = await response.Content.ReadAsStringAsync();
        body.Should().Contain("Apl Notes").And.Contain("Public heading").And.Contain("Hello ").And.Contain("bold");
        body.Should().NotContain(_mentionedUser.ToString(), "a person mention never reaches a visitor")
            .And.NotContain("mention").And.NotContain("SECRET-ALT").And.NotContain("11111111-1111", "an image block is not shown")
            .And.NotContain(_a.PageId.ToString()).And.NotContain(_a.WorkspaceId.ToString()).And.NotContain(_a.AccountId.ToString())
            .And.NotContain("Apl WS", "the workspace name is not shown").And.NotContain("TENANT-B-ONLY");
    }

    [Fact]
    public async Task AWrongToken_Is404()
    {
        await MakeLinkAsync(_a.User, _a.PageId);

        (await ReadAsync(Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant())).StatusCode
            .Should().Be(HttpStatusCode.NotFound);
        (await ReadAsync("short")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ARevokedToken_Is404_EvenAfterTheSwitchIsTurnedOffAndOnAgain()
    {
        var (linkId, token) = await MakeLinkAsync(_a.User, _a.PageId);
        (await ReadAsync(token)).StatusCode.Should().Be(HttpStatusCode.OK);

        using var revoke = await SendAsync(_a.User, HttpMethod.Delete, $"{Links(_a.PageId)}/{linkId}");
        revoke.StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await ReadAsync(token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        await SetSwitchAsync(false);
        await SetSwitchAsync(true);
        (await ReadAsync(token)).StatusCode.Should().Be(HttpStatusCode.NotFound, "turning the switch on never revives a revoked link");
    }

    [Fact]
    public async Task WithTheWorkspaceSwitchOff_AValidToken_Is404_AndTurningItOnRevivesOnlyTheLiveLink()
    {
        var (revokedId, revoked) = await MakeLinkAsync(_a.User, _a.PageId);
        var (_, live) = await MakeLinkAsync(_a.User, _a.PageId);
        (await SendAsync(_a.User, HttpMethod.Delete, $"{Links(_a.PageId)}/{revokedId}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        await SetSwitchAsync(false);
        (await ReadAsync(live)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        await SetSwitchAsync(true);
        (await ReadAsync(live)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadAsync(revoked)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AnExpiredLink_AndATrashedPage_AreTheSame404_AndRestoringThePageBringsTheLinkBack()
    {
        var (linkId, token) = await MakeLinkAsync(_a.User, _a.PageId);

        await SqlAsync("UPDATE governance.share_links SET expires_at = now() - interval '1 minute' WHERE id = @l", ("l", linkId));
        (await ReadAsync(token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        await SqlAsync("UPDATE governance.share_links SET expires_at = now() + interval '1 day' WHERE id = @l", ("l", linkId));
        (await ReadAsync(token)).StatusCode.Should().Be(HttpStatusCode.OK);

        await SqlAsync("UPDATE docs.pages SET status = 'Archived' WHERE id = @p", ("p", _a.PageId));
        (await ReadAsync(token)).StatusCode.Should().Be(HttpStatusCode.NotFound, "a page in the trash is not served");
        await SqlAsync("UPDATE docs.pages SET status = 'Active' WHERE id = @p", ("p", _a.PageId));
        await SqlAsync("UPDATE docs.pages SET deleted_at = now() WHERE id = @p", ("p", _a.PageId));
        (await ReadAsync(token)).StatusCode.Should().Be(HttpStatusCode.NotFound, "a deleted page is not served");
    }

    [Fact]
    public async Task ASuspendedAccount_ServesNothingToThePublic()
    {
        var (_, token) = await MakeLinkAsync(_a.User, _a.PageId);
        await SqlAsync("UPDATE account.accounts SET status = 'Suspended' WHERE id = @a", ("a", _a.AccountId));

        (await ReadAsync(token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ---------------------------------------------------------------- what the token can never do

    [Fact]
    public async Task NoWriteRoute_IsReachable_WithTheToken()
    {
        var (_, token) = await MakeLinkAsync(_a.User, _a.PageId);
        var titleBefore = await SqlAsync("SELECT title FROM docs.pages WHERE id = @p", ("p", _a.PageId));
        var blocksBefore = await SqlAsync("SELECT count(*) FROM docs.blocks WHERE page_id = @p", ("p", _a.PageId));
        var comments = await SqlAsync("SELECT count(*) FROM collab.comments");

        // The public route itself answers only a read.
        foreach (var method in new[] { HttpMethod.Post, HttpMethod.Put, HttpMethod.Patch, HttpMethod.Delete })
        {
            using var response = await SendAsync(null, method, $"/api/v1/public/pages/{token}", new { title = "pwned" });
            ((int)response.StatusCode).Should().BeInRange(400, 499, $"{method} on the public route");
        }

        // The token is not a credential: presented as a bearer, or with no sign-in, every write route refuses it.
        var writes = new (HttpMethod Method, string Url, object? Body)[]
        {
            (HttpMethod.Patch, $"/api/v1/pages/{_a.PageId}", new { title = "pwned", expectedVersion = 1 }),
            (HttpMethod.Post, $"/api/v1/pages/{_a.PageId}/archive", null),
            (HttpMethod.Delete, $"/api/v1/pages/{_a.PageId}", null),
            (HttpMethod.Post, $"/api/v1/pages/{_a.PageId}/comments", new { contentMd = "hi" }),
            (HttpMethod.Post, Links(_a.PageId), new { level = "Viewer", expiresAt = DateTime.UtcNow.AddDays(1), accessMode = "Public" }),
        };
        foreach (var (method, url, body) in writes)
        {
            using var client = Factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new("Bearer", token);
            using var viaBearer = new HttpRequestMessage(method, url) { Content = body is null ? null : JsonContent.Create(body) };
            (await client.SendAsync(viaBearer)).StatusCode.Should().Be(HttpStatusCode.Unauthorized, $"{method} {url} with the token as a bearer");
            using var anonymous = await SendAsync(null, method, url, body);
            anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized, $"{method} {url} with no sign-in");
        }

        (await SqlAsync("SELECT title FROM docs.pages WHERE id = @p", ("p", _a.PageId))).Should().Be(titleBefore);
        (await SqlAsync("SELECT count(*) FROM docs.blocks WHERE page_id = @p", ("p", _a.PageId))).Should().Be(blocksBefore);
        (await SqlAsync("SELECT count(*) FROM collab.comments")).Should().Be(comments);
        (await SqlAsync("SELECT count(*) FROM governance.share_links")).Should().Be(1L);
    }

    [Fact]
    public async Task AnotherWorkspacesPage_CannotBeReached_ByALinkOrByForgingOne()
    {
        // A's owner cannot make a link for B's page: the answer is the one for an unknown page, and nothing is stored.
        using var cross = await SendAsync(_a.User, HttpMethod.Post, Links(_b.PageId),
            new { level = "Viewer", expiresAt = DateTime.UtcNow.AddDays(1), accessMode = "Public" });
        cross.StatusCode.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.Forbidden);
        (await SqlAsync("SELECT count(*) FROM governance.share_links")).Should().Be(0L);

        // A link of A reads A's page only, never B's content.
        var (_, token) = await MakeLinkAsync(_a.User, _a.PageId);
        (await (await ReadAsync(token)).Content.ReadAsStringAsync()).Should().NotContain("TENANT-B-ONLY").And.NotContain("Bpl Notes");

        // A forged row that names B's page under A's workspace opens nothing: the database binds link and page to one tenant.
        var forged = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        var hash = Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(forged)));
        await SqlAsync(
            "INSERT INTO governance.share_links (id, account_id, workspace_id, resource_type, resource_id, access_mode, level, status, token_hash, expires_at, created_at, created_by, version) " +
            "VALUES (gen_random_uuid(), @acc, @ws, 'documents.page', @page, 'Public', 'Viewer', 'Active', @h, now() + interval '1 day', now(), @u, 1)",
            ("acc", _a.AccountId), ("ws", _a.WorkspaceId), ("page", _b.PageId), ("h", hash), ("u", _a.User.Id));
        (await ReadAsync(forged)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ---------------------------------------------------------------- who may make and revoke a link

    [Fact]
    public async Task OnlyAPersonWhoMayShareThePage_MakesOrRevokesItsLink()
    {
        // A Viewer of a private page cannot share it: refused, nothing stored.
        using var denied = await SendAsync(_viewer, HttpMethod.Post, Links(_privatePageId),
            new { level = "Viewer", expiresAt = DateTime.UtcNow.AddDays(1), accessMode = "Public" });
        denied.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await SqlAsync("SELECT count(*) FROM governance.share_links")).Should().Be(0L);

        // The owner makes one; the Viewer can neither list nor revoke it, and it keeps working.
        var (linkId, token) = await MakeLinkAsync(_a.User, _privatePageId);
        (await SendAsync(_viewer, HttpMethod.Get, Links(_privatePageId))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await SendAsync(_viewer, HttpMethod.Delete, $"{Links(_privatePageId)}/{linkId}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ReadAsync(token)).StatusCode.Should().Be(HttpStatusCode.OK);

        // Someone of another tenant gets NotFound for the page, not a hint that it exists.
        using var other = await SendAsync(_b.User, HttpMethod.Post, Links(_privatePageId),
            new { level = "Viewer", expiresAt = DateTime.UtcNow.AddDays(1), accessMode = "Public" });
        other.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task WithTheSwitchOff_NoPublicLinkCanBeMade_AndTheListHoldsNoToken()
    {
        var (_, token) = await MakeLinkAsync(_a.User, _a.PageId);

        using var list = await SendAsync(_a.User, HttpMethod.Get, Links(_a.PageId));
        var text = await list.Content.ReadAsStringAsync();
        list.StatusCode.Should().Be(HttpStatusCode.OK);
        text.Should().Contain("Public").And.NotContain(token).And.NotContain("tokenHash").And.NotContain("rawToken");

        await SetSwitchAsync(false);
        using var refused = await SendAsync(_a.User, HttpMethod.Post, Links(_a.PageId),
            new { level = "Viewer", expiresAt = DateTime.UtcNow.AddDays(1), accessMode = "Public" });
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await refused.Content.ReadAsStringAsync()).Should().Contain("ShareLinksTurnedOff");
    }

    [Fact]
    public async Task APublicLink_IsForAPageOnly_ReadOnly_AndNeedsAnExpiry()
    {
        using var board = await SendAsync(_a.User, HttpMethod.Post, $"/api/v1/resources/work-management.board/{_a.BoardId}/share-links",
            new { level = "Viewer", expiresAt = DateTime.UtcNow.AddDays(1), accessMode = "Public" });
        board.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        using var commenter = await SendAsync(_a.User, HttpMethod.Post, Links(_a.PageId),
            new { level = "Commenter", expiresAt = DateTime.UtcNow.AddDays(1), accessMode = "Public" });
        commenter.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        using var noExpiry = await SendAsync(_a.User, HttpMethod.Post, Links(_a.PageId), new { level = "Viewer", accessMode = "Public" });
        noExpiry.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await SqlAsync("SELECT count(*) FROM governance.share_links")).Should().Be(0L);
    }

    // ---------------------------------------------------------------- rotating a link

    private static string Digest(string token) =>
        Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    [Fact]
    public async Task ARotatedLink_KillsTheOldToken_AtOnce_AndTheNewOneOpensTheSamePage()
    {
        var (linkId, oldToken) = await MakeLinkAsync(_a.User, _a.PageId, days: 7);
        (await ReadAsync(oldToken)).StatusCode.Should().Be(HttpStatusCode.OK);
        var expiresBefore = await SqlAsync("SELECT expires_at FROM governance.share_links WHERE id = @i", ("i", linkId));

        using var rotate = await SendAsync(_a.User, HttpMethod.Post, $"{Links(_a.PageId)}/{linkId}/rotate");
        rotate.StatusCode.Should().Be(HttpStatusCode.OK, await rotate.Content.ReadAsStringAsync());
        var json = JsonNode.Parse(await rotate.Content.ReadAsStringAsync())!;
        var newToken = json["rawToken"]!.GetValue<string>();
        json["shareLink"]!["id"]!.GetValue<Guid>().Should().Be(linkId);
        newToken.Should().NotBe(oldToken);

        // The old address answers the same 404 as an unknown one; the new one is the same page for the same visitor scope.
        var oldAnswer = await ReadAsync(oldToken);
        oldAnswer.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var unknownAnswer = await ReadAsync(Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant());
        // Same problem, apart from the per-request trace id.
        var oldProblem = JsonNode.Parse(await oldAnswer.Content.ReadAsStringAsync())!;
        var unknownProblem = JsonNode.Parse(await unknownAnswer.Content.ReadAsStringAsync())!;
        foreach (var field in new[] { "status", "title", "detail", "errorCode" })
            oldProblem[field]?.ToJsonString().Should().Be(unknownProblem[field]?.ToJsonString(), field);
        using var fresh = await ReadAsync(newToken);
        fresh.StatusCode.Should().Be(HttpStatusCode.OK);
        (await fresh.Content.ReadAsStringAsync()).Should().Contain("Public heading");

        // One row: the digest was replaced, the link and its expiry did not move, and only the digest is stored.
        (await SqlAsync("SELECT count(*) FROM governance.share_links")).Should().Be(1L);
        (await SqlAsync("SELECT count(*) FROM governance.share_links WHERE token_hash = @d", ("d", Digest(oldToken)))).Should().Be(0L);
        (await SqlAsync("SELECT count(*) FROM governance.share_links WHERE token_hash = @d", ("d", Digest(newToken)))).Should().Be(1L);
        (await SqlAsync("SELECT expires_at FROM governance.share_links WHERE id = @i", ("i", linkId))).Should().Be(expiresBefore);

        // Rotating again kills the token of the first rotation too.
        using var again = await SendAsync(_a.User, HttpMethod.Post, $"{Links(_a.PageId)}/{linkId}/rotate");
        again.StatusCode.Should().Be(HttpStatusCode.OK);
        var thirdToken = JsonNode.Parse(await again.Content.ReadAsStringAsync())!["rawToken"]!.GetValue<string>();
        (await ReadAsync(newToken)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ReadAsync(thirdToken)).StatusCode.Should().Be(HttpStatusCode.OK);

        // The list still shows the one link, without any token; two audit rows say who rotated it and carry no token or digest.
        var listed = await (await SendAsync(_a.User, HttpMethod.Get, Links(_a.PageId))).Content.ReadAsStringAsync();
        JsonNode.Parse(listed)!.AsArray().Should().ContainSingle();
        listed.Should().NotContain(thirdToken).And.NotContain(Digest(thirdToken));
        (await SqlAsync("SELECT count(*) FROM audit.audit_logs WHERE action = 'RotateShareLink' AND workspace_id = @w AND actor_user_id = @u",
            ("w", _a.WorkspaceId), ("u", _a.User.Id))).Should().Be(2L);
        foreach (var secret in new[] { oldToken, newToken, thirdToken })
        {
            (await SqlAsync("SELECT count(*) FROM audit.audit_logs WHERE after_json::text LIKE '%' || @t || '%' OR after_json::text LIKE '%' || @d || '%' OR before_json::text LIKE '%' || @t || '%' OR metadata_json::text LIKE '%' || @t || '%' OR metadata_json::text LIKE '%' || @d || '%'",
                ("t", secret), ("d", Digest(secret)))).Should().Be(0L);
        }
        _logs.Lines.Should().NotContain(l => l.Contains(oldToken) || l.Contains(newToken) || l.Contains(thirdToken) || l.Contains(Digest(newToken)));
    }

    [Fact]
    public async Task OnlyAPersonWhoMayShareThePage_RotatesItsLink_AndNothingElseIsRotatable()
    {
        var (linkId, token) = await MakeLinkAsync(_a.User, _privatePageId);

        // A Viewer of the private page, a visitor with no sign-in and another tenant's owner cannot rotate it; the link keeps working.
        (await SendAsync(_viewer, HttpMethod.Post, $"{Links(_privatePageId)}/{linkId}/rotate")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await SendAsync(null, HttpMethod.Post, $"{Links(_privatePageId)}/{linkId}/rotate")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await SendAsync(_b.User, HttpMethod.Post, $"{Links(_privatePageId)}/{linkId}/rotate")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ReadAsync(token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await SqlAsync("SELECT count(*) FROM audit.audit_logs WHERE action = 'RotateShareLink'")).Should().Be(0L);

        // A link named under another page, an unknown link, a revoked link and an expired link answer NotFound and change nothing.
        (await SendAsync(_a.User, HttpMethod.Post, $"{Links(_a.PageId)}/{linkId}/rotate")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(_a.User, HttpMethod.Post, $"{Links(_privatePageId)}/{Guid.NewGuid()}/rotate")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var (revokedId, revokedToken) = await MakeLinkAsync(_a.User, _a.PageId);
        (await SendAsync(_a.User, HttpMethod.Delete, $"{Links(_a.PageId)}/{revokedId}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await SendAsync(_a.User, HttpMethod.Post, $"{Links(_a.PageId)}/{revokedId}/rotate")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var (expiredId, _) = await MakeLinkAsync(_a.User, _a.PageId);
        await SqlAsync("UPDATE governance.share_links SET expires_at = now() - interval '1 hour' WHERE id = @i", ("i", expiredId));
        (await SendAsync(_a.User, HttpMethod.Post, $"{Links(_a.PageId)}/{expiredId}/rotate")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ReadAsync(revokedToken)).StatusCode.Should().Be(HttpStatusCode.NotFound, "a rotation never revives a revoked link");
        (await SqlAsync("SELECT count(*) FROM audit.audit_logs WHERE action = 'RotateShareLink'")).Should().Be(0L);
    }

    // ---------------------------------------------------------------- secrets

    [Fact]
    public async Task TheToken_AndItsDigest_AppearInNoLogLine_AndTheTokenIsNotStored()
    {
        var (_, token) = await MakeLinkAsync(_a.User, _a.PageId);
        var digest = Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(token)));

        await ReadAsync(token);
        await ReadAsync(token + "x");
        await ReadAsync(Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant());

        _logs.Lines.Should().NotBeEmpty("the capture is wired to the host");
        _logs.Lines.Should().NotContain(l => l.Contains(token) || l.Contains(digest) || l.Contains(Uri.EscapeDataString(digest)));
        (await SqlAsync("SELECT count(*) FROM governance.share_links WHERE token_hash = @t", ("t", token))).Should().Be(0L, "only the digest is stored");
        (await SqlAsync("SELECT count(*) FROM governance.share_links WHERE token_hash = @t", ("t", digest))).Should().Be(1L);
        (await SqlAsync("SELECT count(*) FROM audit.audit_logs WHERE after_json::text LIKE '%' || @t || '%' OR after_json::text LIKE '%' || @d || '%' OR metadata_json::text LIKE '%' || @t || '%' OR metadata_json::text LIKE '%' || @d || '%'", ("t", token), ("d", digest)))
            .Should().Be(0L, "the audit row of creating the link carries neither");
    }

    // ---------------------------------------------------------------- the per-page principal, directly

    [Fact]
    public async Task ThePrincipal_ReadsOnePageAndItsBlocks_AndCannotReadOrWriteAnythingElse()
    {
        var (_, token) = await MakeLinkAsync(_a.User, _a.PageId);
        var digest = Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(token)));

        await using var connection = new NpgsqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var tx = await connection.BeginTransactionAsync();
        async Task<long> CountAsync(string sql)
        {
            await using var c = new NpgsqlCommand(sql, connection, tx);
            return (long)(await c.ExecuteScalarAsync())!;
        }

        await using (var enter = new NpgsqlCommand("SELECT page_id FROM ops.enter_public_page_scope(@h)", connection, tx))
        {
            enter.Parameters.AddWithValue("h", digest);
            ((Guid)(await enter.ExecuteScalarAsync())!).Should().Be(_a.PageId);
        }

        (await CountAsync("SELECT count(*) FROM docs.pages")).Should().Be(1);
        (await CountAsync("SELECT count(*) FROM docs.blocks")).Should().Be(3);
        (await CountAsync($"SELECT count(*) FROM docs.blocks WHERE page_id <> '{_a.PageId}'")).Should().Be(0);
        (await CountAsync("SELECT count(*) FROM collab.comments")).Should().Be(0);
        (await CountAsync("SELECT count(*) FROM governance.share_links")).Should().Be(0, "the principal cannot even see the link table");
        (await CountAsync("SELECT count(*) FROM workspace.workspace_members")).Should().Be(0);
        (await CountAsync("SELECT count(*) FROM work.boards")).Should().Be(0);

        await using var update = new NpgsqlCommand("UPDATE docs.pages SET title = 'x'", connection, tx);
        (await update.ExecuteNonQueryAsync()).Should().Be(0);
        await using var insert = new NpgsqlCommand(
            "INSERT INTO docs.blocks (id, account_id, workspace_id, page_id, type, content, properties, position, search_text, version, created_at) " +
            "VALUES (gen_random_uuid(), @acc, @ws, @page, 'Text', '{}', '{}', 'a9', '', 1, now())", connection, tx);
        insert.Parameters.AddWithValue("acc", _a.AccountId);
        insert.Parameters.AddWithValue("ws", _a.WorkspaceId);
        insert.Parameters.AddWithValue("page", _a.PageId);
        var write = async () => await insert.ExecuteNonQueryAsync();
        await write.Should().ThrowAsync<PostgresException>();
    }

    [Fact]
    public async Task APrincipalIsNeverEntered_ForAnUnknownDigest_AndSeesNothing()
    {
        await using var connection = new NpgsqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var tx = await connection.BeginTransactionAsync();
        await using (var enter = new NpgsqlCommand("SELECT count(*) FROM ops.enter_public_page_scope(@h)", connection, tx))
        {
            enter.Parameters.AddWithValue("h", Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData([1, 2, 3])));
            ((long)(await enter.ExecuteScalarAsync())!).Should().Be(0);
        }

        await using var read = new NpgsqlCommand("SELECT count(*) FROM docs.pages", connection, tx);
        ((long)(await read.ExecuteScalarAsync())!).Should().Be(0);
    }

    private sealed class CapturingLogs : ILoggerProvider
    {
        public System.Collections.Concurrent.ConcurrentBag<string> Lines { get; } = [];

        public ILogger CreateLogger(string categoryName) => new Capture(this);

        public void Dispose() { }

        private sealed class Capture(CapturingLogs owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                owner.Lines.Add(formatter(state, exception));
                if (exception is not null) owner.Lines.Add(exception.ToString());
                if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
                    foreach (var pair in pairs) owner.Lines.Add($"{pair.Key}={pair.Value}");
            }
        }
    }
}
