using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Notrelix.API;
using Notrelix.Application.Features.Documents.Collab.Services;
using Notrelix.Domain.Documents.Blocks;
using Notrelix.Domain.Documents.Collab;
using Notrelix.Domain.Documents.Pages;
using Notrelix.Domain.Governance.Permissions;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.SharedKernel.Ordering;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// Live co-editing on the application login over HTTP: tickets, the server-to-server contract of the collab
/// server, tenant isolation and the row level security of both new tables. Another Workspace's person never learns
/// that a live page exists, a viewer never writes, a ticket opens one socket once, and every refusal is the same
/// 404 or 403 the REST reads give. Needs Docker locally.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class PageCollabAppRoleTests : IAsyncLifetime
{
    private const string ServiceToken = "ncs_test-collab-service-token-0123456789abcdef";
    private const string TicketKey = "test-collab-ticket-key-0123456789abcdefghij";
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private User _viewer = null!;
    private User _stranger = null!;
    private Guid _livePage;
    private Guid _classicPage;
    private Guid _liveBlockId;
    private Guid _otherTenantLivePage;
    private WebApplicationFactory<Program>? _factory;

    public PageCollabAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "collab-a@example.com", "CollabA", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "collab-b@example.com", "CollabB", "hash");
        _viewer = await AppRoleMembers.AddAsync(_fixture, _a, "CollabViewer", WorkspaceRole.Guest, WorkspaceMemberStatus.Active, "hash");
        _stranger = await AppRoleMembers.AddAsync(_fixture, _a, "CollabStranger", WorkspaceRole.Guest, WorkspaceMemberStatus.Active, "hash");

        var owner = _a.User.Id;
        var live = Page.Create(_a.AccountId, _a.WorkspaceId, "Live plan", owner, Now);
        var classic = Page.Create(_a.AccountId, _a.WorkspaceId, "Classic plan", owner, Now);
        var otherLive = Page.Create(_b.AccountId, _b.WorkspaceId, "Other live plan", _b.User.Id, Now);
        live.EnableLiveEditing(owner, Now);
        otherLive.EnableLiveEditing(_b.User.Id, Now);
        var block = Block.CreateRoot(
            _a.AccountId, _a.WorkspaceId, live.Id, BlockType.Text,
            BlockContent.Create(Notrelix.Domain.SharedKernel.JsonValue.Create("{\"v\":1,\"runs\":[{\"text\":\"Seed me\"}]}")),
            FractionalIndex.Create("a0"), owner, Now);

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        ctx.Pages.AddRange(live, classic, otherLive);
        ctx.Blocks.Add(block);
        ctx.PageCollabStates.Add(PageCollabState.Start(_a.AccountId, _a.WorkspaceId, live.Id, 1, 1, Now));
        ctx.PageCollabStates.Add(PageCollabState.Start(_b.AccountId, _b.WorkspaceId, otherLive.Id, 1, 1, Now));
        // The viewer holds a Viewer grant on the live page; the stranger holds nothing.
        ctx.ResourcePermissions.Add(ResourcePermission.Grant(
            _a.AccountId, _a.WorkspaceId, ResourceKind.Create("documents.page"), live.Id,
            PermissionSubjectType.User, _viewer.Id, PermissionLevel.Viewer, owner, Now));
        await ctx.SaveChangesAsync();

        _livePage = live.Id;
        _classicPage = classic.Id;
        _liveBlockId = block.Id;
        _otherTenantLivePage = otherLive.Id;
    }

    public Task DisposeAsync()
    {
        _factory?.Dispose();
        return Task.CompletedTask;
    }

    private WebApplicationFactory<Program> Factory => _factory ??= AppRoleHost.CreateFactory(
        _fixture, _fixture.AppConnectionString,
        new Dictionary<string, string?>
        {
            ["Collab:Enabled"] = "true",
            ["Collab:TicketKey"] = TicketKey,
            ["Collab:ServiceToken"] = ServiceToken,
        });

    private HttpClient UserClient(User who)
    {
        string token;
        using (var scope = Factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return client;
    }

    private HttpClient ServiceClient(User? actingAs = null, string token = ServiceToken)
    {
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        if (actingAs is not null) client.DefaultRequestHeaders.Add("X-Collab-User", actingAs.Id.ToString());
        return client;
    }

    private async Task<string> TicketAsync(User who, Guid page)
    {
        using var client = UserClient(who);
        using var response = await client.PostAsync($"/api/v1/pages/{page}/collab-ticket", null);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<JsonNode>())!["ticket"]!.GetValue<string>();
    }

    private async Task<HttpResponseMessage> AuthorizeAsync(string ticket)
    {
        using var client = ServiceClient();
        return await client.PostAsJsonAsync("/internal/collab/authorize", new { ticket });
    }

    private string ForgedTicket(User who, Guid page, AppRoleTenant tenant, string mode = "edit", int epoch = 1, int schema = 1)
    {
        using var scope = Factory.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<ICollabTicketService>().Issue(new CollabTicket(
            Guid.NewGuid().ToString("N"), page, who.Id, tenant.AccountId, tenant.WorkspaceId, mode, epoch, schema,
            "Someone", DateTimeOffset.UtcNow.AddSeconds(60)));
    }

    // ── Tickets ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheOwnerGetsAnEditTicket_AndAViewerGetsAViewTicket_ForALivePage()
    {
        using var owner = UserClient(_a.User);
        using var asOwner = await owner.PostAsync($"/api/v1/pages/{_livePage}/collab-ticket", null);
        asOwner.StatusCode.Should().Be(HttpStatusCode.OK);
        var ownerBody = (await asOwner.Content.ReadFromJsonAsync<JsonNode>())!;
        ownerBody["mode"]!.GetValue<string>().Should().Be("edit");
        ownerBody["epoch"]!.GetValue<int>().Should().Be(1);

        using var viewer = UserClient(_viewer);
        using var asViewer = await viewer.PostAsync($"/api/v1/pages/{_livePage}/collab-ticket", null);
        asViewer.StatusCode.Should().Be(HttpStatusCode.OK);
        (await asViewer.Content.ReadFromJsonAsync<JsonNode>())!["mode"]!.GetValue<string>().Should().Be("view");
    }

    [Fact]
    public async Task APersonOfAnotherWorkspace_GetsNoTicket_AndCannotTellTheLivePageExists()
    {
        using var other = UserClient(_b.User);
        using var response = await other.PostAsync($"/api/v1/pages/{_livePage}/collab-ticket", null);
        using var unknown = await other.PostAsync($"/api/v1/pages/{Guid.NewGuid()}/collab-ticket", null);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync()).Should().NotContain("Live plan");
    }

    [Fact]
    public async Task AMemberWithNoAccessToThePage_GetsNoTicket()
    {
        using var stranger = UserClient(_stranger);
        using var response = await stranger.PostAsync($"/api/v1/pages/{_livePage}/collab-ticket", null);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AClassicPage_IssuesNoTicket_SoTheClientEditsClassic()
    {
        using var owner = UserClient(_a.User);
        using var response = await owner.PostAsync($"/api/v1/pages/{_classicPage}/collab-ticket", null);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task EnablingLiveEditing_NeedsEditAccess_AndIsRetrySafe()
    {
        using var viewer = UserClient(_viewer);
        using var denied = await viewer.PostAsync($"/api/v1/pages/{_livePage}/collab/enable", null);
        denied.StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);

        using var owner = UserClient(_a.User);
        using var first = await owner.PostAsync($"/api/v1/pages/{_classicPage}/collab/enable", null);
        using var again = await owner.PostAsync($"/api/v1/pages/{_classicPage}/collab/enable", null);

        first.StatusCode.Should().Be(HttpStatusCode.OK);
        again.StatusCode.Should().Be(HttpStatusCode.OK);
        (await again.Content.ReadFromJsonAsync<JsonNode>())!["editMode"]!.GetValue<string>().Should().Be("live");
        await TicketAsync(_a.User, _classicPage);
    }

    // ── Authorize ────────────────────────────────────────────────────────────

    [Fact]
    public async Task ATicket_OpensOneSocket_ThenIsRefusedAsAReplay()
    {
        var ticket = await TicketAsync(_a.User, _livePage);

        using var first = await AuthorizeAsync(ticket);
        using var replay = await AuthorizeAsync(ticket);

        first.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = (await first.Content.ReadFromJsonAsync<JsonNode>())!;
        body["pageId"]!.GetValue<Guid>().Should().Be(_livePage);
        body["userId"]!.GetValue<Guid>().Should().Be(_a.User.Id);
        body["mode"]!.GetValue<string>().Should().Be("edit");
        body["color"]!.GetValue<string>().Should().NotBeNullOrEmpty();
        replay.StatusCode.Should().Be(HttpStatusCode.NotFound, "the ticket id was consumed by the first call");
    }

    [Fact]
    public async Task ATamperedOrGarbageTicket_IsRefused_WithTheSameAnswerAsAnyOther()
    {
        var ticket = await TicketAsync(_a.User, _livePage);
        var tampered = ticket[..^3] + (ticket.EndsWith("AAA") ? "BBB" : "AAA");

        using var tamperedResponse = await AuthorizeAsync(tampered);
        using var garbage = await AuthorizeAsync("not-a-ticket");

        tamperedResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
        garbage.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ATicketForOnePage_NeverOpensAnother_AndATicketBoundToTheWrongTenantIsRefused()
    {
        // A ticket that names a page of workspace B for a person of workspace A: the decision runs as that person.
        using var crossTenant = await AuthorizeAsync(ForgedTicket(_a.User, _otherTenantLivePage, _b));
        using var wrongBinding = await AuthorizeAsync(ForgedTicket(_a.User, _livePage, _b));

        crossTenant.StatusCode.Should().Be(HttpStatusCode.NotFound);
        wrongBinding.StatusCode.Should().Be(HttpStatusCode.NotFound, "the tenant in the ticket must be the page's tenant");
    }

    [Fact]
    public async Task ATicketOfAnOlderEpochOrSchemaVersion_IsRefused_SoTheClientReloads()
    {
        using var oldEpoch = await AuthorizeAsync(ForgedTicket(_a.User, _livePage, _a, epoch: 2));
        using var oldSchema = await AuthorizeAsync(ForgedTicket(_a.User, _livePage, _a, schema: 2));

        oldEpoch.StatusCode.Should().Be(HttpStatusCode.NotFound);
        oldSchema.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AnEditTicketOfAPersonWhoOnlyHoldsViewNow_OpensAsView()
    {
        using var response = await AuthorizeAsync(ForgedTicket(_viewer, _livePage, _a, mode: "edit"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<JsonNode>())!["mode"]!.GetValue<string>().Should().Be("view");
    }

    [Fact]
    public async Task APersonWhoLostTheirMembership_IsRefused_EvenWithAFreshTicket()
    {
        var ticket = await TicketAsync(_viewer, _livePage);
        await EndMembershipAsync(_viewer);

        using var response = await AuthorizeAsync(ticket);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ── Recheck ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task Recheck_NamesTheRevokedAndTheDowngraded_InOneCallPerPage()
    {
        using var client = ServiceClient();
        using var response = await client.PostAsJsonAsync("/internal/collab/recheck", new
        {
            pageId = _livePage,
            userIds = new[] { _a.User.Id, _viewer.Id, _stranger.Id, _b.User.Id },
        });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = (await response.Content.ReadFromJsonAsync<JsonNode>())!;
        body["downgraded"]!.AsArray().Select(n => n!.GetValue<Guid>()).Should().BeEquivalentTo([_viewer.Id]);
        body["revoked"]!.AsArray().Select(n => n!.GetValue<Guid>()).Should().BeEquivalentTo([_stranger.Id, _b.User.Id]);
    }

    [Fact]
    public async Task Recheck_RefusesMoreThan200PeopleOrNoPage()
    {
        using var client = ServiceClient();
        using var tooMany = await client.PostAsJsonAsync("/internal/collab/recheck", new
        {
            pageId = _livePage,
            userIds = Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToArray(),
        });
        using var noPage = await client.PostAsJsonAsync("/internal/collab/recheck", new { pageId = Guid.Empty, userIds = new[] { _a.User.Id } });

        tooMany.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        noPage.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    // ── Service credential ───────────────────────────────────────────────────

    [Fact]
    public async Task TheInternalContract_NeedsTheServiceToken_NotAUserToken_NotAWrongOne()
    {
        using var anonymous = Factory.CreateClient();
        using var noToken = await anonymous.PostAsJsonAsync("/internal/collab/authorize", new { ticket = "x" });
        using var user = UserClient(_a.User);
        using var asUser = await user.PostAsJsonAsync("/internal/collab/authorize", new { ticket = "x" });
        using var wrong = ServiceClient(token: "ncs_wrong-token-0123456789abcdef0123456789");
        using var asWrong = await wrong.PostAsJsonAsync("/internal/collab/authorize", new { ticket = "x" });
        using var stateAsUser = await user.GetAsync($"/internal/collab/pages/{_livePage}/state");

        noToken.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        asUser.StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized);
        asWrong.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        stateAsUser.StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized);
    }

    // ── State, updates, snapshot ─────────────────────────────────────────────

    [Fact]
    public async Task APageWithNoSharedDocument_ReturnsItsBlocksAsTheSeed_AndTheSecondSeederIsToldToReload()
    {
        using var client = ServiceClient(_a.User);
        using var state = await client.GetAsync($"/internal/collab/pages/{_livePage}/state");
        state.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = (await state.Content.ReadFromJsonAsync<JsonNode>())!;
        body["epoch"]!.GetValue<int>().Should().Be(1);
        body["hasSnapshot"]!.GetValue<bool>().Should().BeFalse();
        body["seed"]!["blocks"]!.AsArray().Select(b => b!["id"]!.GetValue<Guid>()).Should().Equal(_liveBlockId);

        using var firstSeed = await client.PostAsync($"/internal/collab/pages/{_livePage}/snapshot?epoch=1&upToSeq=0", Bytes(1, 2, 3));
        using var secondSeed = await client.PostAsync($"/internal/collab/pages/{_livePage}/snapshot?epoch=1&upToSeq=0", Bytes(9, 9));

        firstSeed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        secondSeed.StatusCode.Should().Be(HttpStatusCode.Conflict, "the first seed wins, a page never gets two copies of its blocks");

        using var after = await client.GetAsync($"/internal/collab/pages/{_livePage}/state");
        var afterBody = (await after.Content.ReadFromJsonAsync<JsonNode>())!;
        afterBody["hasSnapshot"]!.GetValue<bool>().Should().BeTrue();
        afterBody["seed"].Should().BeNull();
        var snapshot = await client.GetByteArrayAsync($"/internal/collab/pages/{_livePage}/snapshot?epoch=1");
        snapshot.Should().Equal(1, 2, 3);
    }

    [Fact]
    public async Task UpdatesAreAppendedInOrder_ReadBackAsFrames_AndASnapshotCompactsThePrefix()
    {
        using var client = ServiceClient(_a.User);
        await client.PostAsync($"/internal/collab/pages/{_livePage}/snapshot?epoch=1&upToSeq=0", Bytes(1));

        var seq1 = await AppendAsync(client, 1, [10, 11]);
        var seq2 = await AppendAsync(client, 1, [20]);
        seq1.Should().Be(1);
        seq2.Should().Be(2);

        using var all = await client.GetAsync($"/internal/collab/pages/{_livePage}/updates?epoch=1&afterSeq=0");
        all.Headers.GetValues("X-Collab-Last-Seq").Single().Should().Be("2");
        Frames(await all.Content.ReadAsByteArrayAsync()).Should().BeEquivalentTo(new[] { new byte[] { 10, 11 }, new byte[] { 20 } }, o => o.WithStrictOrdering());

        using var compact = await client.PostAsync($"/internal/collab/pages/{_livePage}/snapshot?epoch=1&upToSeq=1", Bytes(5, 5));
        compact.StatusCode.Should().Be(HttpStatusCode.NoContent);
        using var rest = await client.GetAsync($"/internal/collab/pages/{_livePage}/updates?epoch=1&afterSeq=1");
        Frames(await rest.Content.ReadAsByteArrayAsync()).Should().BeEquivalentTo(new[] { new byte[] { 20 } });

        using var backwards = await client.PostAsync($"/internal/collab/pages/{_livePage}/snapshot?epoch=1&upToSeq=0", Bytes(7));
        using var beyond = await client.PostAsync($"/internal/collab/pages/{_livePage}/snapshot?epoch=1&upToSeq=99", Bytes(7));
        backwards.StatusCode.Should().Be(HttpStatusCode.Conflict);
        beyond.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task AnotherGenerationOfTheSharedDocument_IsAConflict_NotASilentWrite()
    {
        using var client = ServiceClient(_a.User);
        using var append = await client.PostAsync($"/internal/collab/pages/{_livePage}/updates?epoch=2", ActorBody(_a.User, 1));
        using var read = await client.GetAsync($"/internal/collab/pages/{_livePage}/updates?epoch=2&afterSeq=0");
        using var snapshot = await client.GetAsync($"/internal/collab/pages/{_livePage}/snapshot?epoch=2");

        append.StatusCode.Should().Be(HttpStatusCode.Conflict);
        read.StatusCode.Should().Be(HttpStatusCode.Conflict);
        snapshot.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task AViewer_CannotAppendAnUpdate_AndAPersonOfAnotherWorkspace_SeesNothing()
    {
        using var viewer = ServiceClient(_viewer);
        using var viewerAppend = await viewer.PostAsync($"/internal/collab/pages/{_livePage}/updates?epoch=1", ActorBody(_viewer, 1));
        using var viewerState = await viewer.GetAsync($"/internal/collab/pages/{_livePage}/state");

        viewerAppend.StatusCode.Should().Be(HttpStatusCode.Forbidden, "UpdatePage is the gate of an append");
        viewerState.StatusCode.Should().Be(HttpStatusCode.OK, "a viewer may read the shared document");

        using var other = ServiceClient(_b.User);
        using var otherState = await other.GetAsync($"/internal/collab/pages/{_livePage}/state");
        using var otherAppend = await other.PostAsync($"/internal/collab/pages/{_livePage}/updates?epoch=1", ActorBody(_b.User, 1));
        using var otherSnapshot = await other.PostAsync($"/internal/collab/pages/{_livePage}/snapshot?epoch=1&upToSeq=0", Bytes(1));

        otherState.StatusCode.Should().Be(HttpStatusCode.NotFound);
        otherAppend.StatusCode.Should().Be(HttpStatusCode.NotFound);
        otherSnapshot.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ReadCountAsync("docs.page_collab_update", _livePage)).Should().Be(0, "nothing was stored by the refused calls");
    }

    [Fact]
    public async Task AnUpdateOrSnapshotBeyondTheCap_IsRefused_AndNothingIsStored()
    {
        using var client = ServiceClient(_a.User);
        var huge = new ByteArrayContent(new byte[PageCollabState.MaxStateBytes + 1]);
        using var append = await Append(client, huge);

        append.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        (await ReadCountAsync("docs.page_collab_update", _livePage)).Should().Be(0);
    }

    // ── Audit ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task AnAcceptedSessionIsAudited_AndARefusedTicketLeavesASecurityEvent()
    {
        using var ok = await AuthorizeAsync(await TicketAsync(_a.User, _livePage));
        using var refused = await AuthorizeAsync(ForgedTicket(_stranger, _livePage, _a));

        ok.StatusCode.Should().Be(HttpStatusCode.OK);
        refused.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await OwnerScalarAsync("SELECT count(*) FROM audit.audit_logs WHERE action = 'collab.session.authorized'")).Should().Be("1");
        (await OwnerScalarAsync("SELECT count(*) FROM audit.audit_logs WHERE action = 'collab.ticket.issued'")).Should().Be("1");
        (await OwnerScalarAsync("SELECT count(*) FROM audit.security_events WHERE outcome = 'SessionRefused' AND resource_id IS NOT NULL")).Should().Be("1");
    }

    // ── Row level security ───────────────────────────────────────────────────

    [Fact]
    public async Task OnTheApplicationLogin_ABothTablesShowOnlyTheirOwnWorkspace_AndNoScopeShowsNothing()
    {
        using var client = ServiceClient(_a.User);
        await client.PostAsync($"/internal/collab/pages/{_livePage}/snapshot?epoch=1&upToSeq=0", Bytes(1));
        await AppendAsync(client, 1, [1]);

        (await AsAppAsync(_a, "SELECT count(*) FROM docs.page_collab_state")).Should().Be("1");
        (await AsAppAsync(_a, "SELECT count(*) FROM docs.page_collab_update")).Should().Be("1");
        (await AsAppAsync(_b, "SELECT count(*) FROM docs.page_collab_state WHERE page_id = '" + _livePage + "'")).Should().Be("0");
        (await AsAppAsync(_b, "SELECT count(*) FROM docs.page_collab_update WHERE page_id = '" + _livePage + "'")).Should().Be("0");
        (await AsAppAsync(null, "SELECT count(*) FROM docs.page_collab_state")).Should().Be("0");
        (await AsAppAsync(null, "SELECT count(*) FROM docs.page_collab_update")).Should().Be("0");
    }

    [Fact]
    public async Task OnTheApplicationLogin_AWorkspaceCannotWriteOrChangeAnotherWorkspacesRows()
    {
        var intoOther = () => AsAppAsync(_b,
            $"INSERT INTO docs.page_collab_update (page_id, epoch, seq, account_id, workspace_id, update, actor_user_ids, created_at) " +
            $"VALUES ('{_livePage}', 1, 1, '{_a.AccountId}', '{_a.WorkspaceId}', '\\x01', ARRAY['{_b.User.Id}']::uuid[], now())");
        await intoOther.Should().ThrowAsync<PostgresException>("the row names workspace A, which workspace B's scope does not admit");

        (await AsAppAsync(_b, $"WITH u AS (UPDATE docs.page_collab_state SET epoch = 9 WHERE page_id = '{_livePage}' RETURNING 1) SELECT count(*) FROM u")).Should().Be("0");
        (await AsAppAsync(_b, $"WITH d AS (DELETE FROM docs.page_collab_state WHERE page_id = '{_livePage}' RETURNING 1) SELECT count(*) FROM d")).Should().Be("0");
        (await OwnerScalarAsync($"SELECT epoch::text FROM docs.page_collab_state WHERE page_id = '{_livePage}'")).Should().Be("1");
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    // ── Block rows ───────────────────────────────────────────────────────────

    private static object Projected(Guid id, string text) => new
    {
        id,
        type = "Text",
        content = new { v = 1, runs = new[] { new { text, marks = Array.Empty<string>() } } },
        properties = new { },
    };

    [Fact]
    public async Task ABlockIdOfAnotherPage_IsAnsweredBack_NotDroppedSilently()
    {
        var elsewhere = Guid.CreateVersion7();
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using (var ctx = _fixture.CreateOwnerContext(system))
        {
            ctx.Blocks.Add(Block.CreateRoot(
                _a.AccountId, _a.WorkspaceId, _classicPage, BlockType.Text,
                BlockContent.Create(Notrelix.Domain.SharedKernel.JsonValue.Create("{\"v\":1,\"runs\":[{\"text\":\"There\"}]}")),
                FractionalIndex.Create("a0"), _a.User.Id, Now, id: elsewhere));
            await ctx.SaveChangesAsync();
        }

        using var editor = ServiceClient(_a.User);
        var seq = await SeedAndAppendAsync(editor);

        using var response = await ProjectAsync(editor, seq, Projected(_liveBlockId, "Seed me"), Projected(elsewhere, "Pasted"));

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var refused = (await response.Content.ReadFromJsonAsync<JsonNode>())!["refused"]!.AsArray();
        refused.Select(id => id!.GetValue<Guid>()).Should().Equal(elsewhere);
        (await OwnerScalarAsync($"select last_projected_seq::text from docs.page_collab_state where page_id = '{_livePage}'"))
            .Should().Be("0", "the rows do not show the whole document yet");
    }

    [Fact]
    public async Task GoingBackToClassicAndLiveAgain_KeepsWhatTheRowsNeverShowed()
    {
        using var editor = ServiceClient(_a.User);
        await SeedAndAppendAsync(editor);
        await OwnerScalarAsync($"update docs.page_collab_state set health = 'Oversize' where page_id = '{_livePage}' returning health");

        using var owner = UserClient(_a.User);
        using var classic = await owner.PostAsJsonAsync(
            $"/api/v1/pages/{_livePage}/blocks/batch",
            new { blocks = new[] { new { op = "delete", id = _liveBlockId, expectedVersion = 1 } } });
        classic.StatusCode.Should().Be(HttpStatusCode.OK, await classic.Content.ReadAsStringAsync());
        using var enabled = await owner.PostAsync($"/api/v1/pages/{_livePage}/collab/enable", null);
        enabled.StatusCode.Should().Be(HttpStatusCode.OK, await enabled.Content.ReadAsStringAsync());

        (await OwnerScalarAsync($"select count(*)::text from docs.page_collab_update where page_id = '{_livePage}' and epoch = 1"))
            .Should().Be("2", "the old snapshot and the updates after it stay recoverable");
    }

    [Fact]
    public async Task ARepeatedBlockId_IsAnsweredBack_AndTheRowsAreNotCalledComplete()
    {
        using var editor = ServiceClient(_a.User);
        var seq = await SeedAndAppendAsync(editor);

        using var response = await ProjectAsync(editor, seq, Projected(_liveBlockId, "Seed me"), Projected(_liveBlockId, "Twin"));

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await response.Content.ReadFromJsonAsync<JsonNode>())!["refused"]!.AsArray().Select(id => id!.GetValue<Guid>())
            .Should().Equal(_liveBlockId);
        (await OwnerScalarAsync($"select last_projected_seq::text from docs.page_collab_state where page_id = '{_livePage}'"))
            .Should().Be("0");
    }

    [Fact]
    public async Task OnlyTheNewestKeptGenerationStays_AndPurgingThePageRemovesIt()
    {
        using var editor = ServiceClient(_a.User);
        using var owner = UserClient(_a.User);
        await SeedAndAppendAsync(editor);
        for (var epoch = 1; epoch <= 2; epoch++)
        {
            await OwnerScalarAsync($"update docs.page_collab_state set health = 'Oversize' where page_id = '{_livePage}' returning health");
            using var classic = await owner.PostAsJsonAsync(
                $"/api/v1/pages/{_livePage}/blocks/batch",
                new { blocks = new[] { new { op = "upsert", id = Guid.CreateVersion7(), type = "Text", content = new { v = 1, runs = Array.Empty<object>() } } } });
            classic.StatusCode.Should().Be(HttpStatusCode.OK, await classic.Content.ReadAsStringAsync());
            using var enabled = await owner.PostAsync($"/api/v1/pages/{_livePage}/collab/enable", null);
            enabled.StatusCode.Should().Be(HttpStatusCode.OK);
            if (epoch == 1)
            {
                using var seeded = await editor.PostAsync($"/internal/collab/pages/{_livePage}/snapshot?epoch=2&upToSeq=0", Bytes(8));
                seeded.StatusCode.Should().Be(HttpStatusCode.NoContent);
                await AppendAsync(editor, 2, [4]);
            }
        }

        (await OwnerScalarAsync($"select string_agg(distinct epoch::text, ',') from docs.page_collab_update where page_id = '{_livePage}'"))
            .Should().Be("2");

        await OwnerScalarAsync($"delete from docs.pages where id = '{_livePage}' returning id");
        (await ReadCountAsync("docs.page_collab_update", _livePage)).Should().Be(0);
    }

    private async Task<long> SeedAndAppendAsync(HttpClient client)
    {
        using var seeded = await client.PostAsync($"/internal/collab/pages/{_livePage}/snapshot?epoch=1&upToSeq=0", Bytes(9));
        seeded.StatusCode.Should().Be(HttpStatusCode.NoContent);
        return await AppendAsync(client, 1, [1, 2, 3]);
    }

    private Task<HttpResponseMessage> ProjectAsync(HttpClient client, long seq, params object[] blocks) =>
        client.PostAsJsonAsync($"/internal/collab/pages/{_livePage}/projection?epoch=1&seq={seq}", new { blocks });

    private async Task<string?> BlockTextsAsync() => await OwnerScalarAsync(
        $"select string_agg(search_text, '|' order by position collate \"C\") from docs.blocks where page_id = '{_livePage}' and deleted_at is null");

    [Fact]
    public async Task TheRowsFollowTheSharedDocument_AndARepeatChangesNothing()
    {
        using var editor = ServiceClient(_a.User);
        var seq = await SeedAndAppendAsync(editor);
        var added = Guid.CreateVersion7();

        using var first = await ProjectAsync(editor, seq, Projected(added, "First"), Projected(_liveBlockId, "Seed me"));
        first.StatusCode.Should().Be(HttpStatusCode.OK, await first.Content.ReadAsStringAsync());
        (await first.Content.ReadFromJsonAsync<JsonNode>())!["refused"]!.AsArray().Should().BeEmpty();
        (await BlockTextsAsync()).Should().Be("First|Seed me");
        var versions = await OwnerScalarAsync($"select string_agg(version::text, ',' order by id) from docs.blocks where page_id = '{_livePage}'");

        using var again = await ProjectAsync(editor, seq, Projected(added, "First"), Projected(_liveBlockId, "Seed me"));
        again.StatusCode.Should().Be(HttpStatusCode.OK);
        (await OwnerScalarAsync($"select string_agg(version::text, ',' order by id) from docs.blocks where page_id = '{_livePage}'"))
            .Should().Be(versions);

        using var removed = await ProjectAsync(editor, seq, Projected(added, "First, edited"));
        removed.StatusCode.Should().Be(HttpStatusCode.OK);
        (await BlockTextsAsync()).Should().Be("First, edited");

        // Undo in the shared document brings the block back under its own id.
        using var undone = await ProjectAsync(editor, seq, Projected(added, "First, edited"), Projected(_liveBlockId, "Seed me"));
        undone.StatusCode.Should().Be(HttpStatusCode.OK, await undone.Content.ReadAsStringAsync());
        (await BlockTextsAsync()).Should().Be("First, edited|Seed me");
    }

    [Fact]
    public async Task AViewerOrAnotherAccount_CannotChangeTheRows()
    {
        using var editor = ServiceClient(_a.User);
        var seq = await SeedAndAppendAsync(editor);

        using var viewer = ServiceClient(_viewer);
        using var asViewer = await ProjectAsync(viewer, seq, Projected(_liveBlockId, "Viewer"));
        asViewer.StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);

        using var other = ServiceClient(_b.User);
        using var asOther = await ProjectAsync(other, seq, Projected(_liveBlockId, "Intruder"));
        asOther.StatusCode.Should().Be(HttpStatusCode.NotFound);

        (await BlockTextsAsync()).Should().Be("Seed me");
    }

    [Fact]
    public async Task AClassicSaveOnALivePage_IsRefused_SoItNeverOverwritesLiveText()
    {
        using var owner = UserClient(_a.User);
        using var response = await owner.PostAsJsonAsync(
            $"/api/v1/pages/{_livePage}/blocks/batch",
            new { blocks = new[] { new { op = "delete", id = _liveBlockId, expectedVersion = 1 } } });

        response.StatusCode.Should().Be(HttpStatusCode.Conflict, await response.Content.ReadAsStringAsync());
        (await response.Content.ReadAsStringAsync()).Should().Contain("documents.page.live-editing");
        (await BlockTextsAsync()).Should().Be("Seed me");
    }

    private static ByteArrayContent Bytes(params byte[] bytes)
    {
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new("application/octet-stream");
        return content;
    }

    private static ByteArrayContent ActorBody(User actor, params byte[] bytes)
    {
        var content = Bytes(bytes);
        content.Headers.Add("X-Collab-Actors", actor.Id.ToString());
        return content;
    }

    private Task<HttpResponseMessage> Append(HttpClient client, ByteArrayContent content)
    {
        content.Headers.ContentType = new("application/octet-stream");
        content.Headers.Add("X-Collab-Actors", _a.User.Id.ToString());
        return client.PostAsync($"/internal/collab/pages/{_livePage}/updates?epoch=1", content);
    }

    private async Task<long> AppendAsync(HttpClient client, int epoch, byte[] bytes)
    {
        using var response = await client.PostAsync(
            $"/internal/collab/pages/{_livePage}/updates?epoch={epoch}", ActorBody(_a.User, bytes));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<JsonNode>())!["seq"]!.GetValue<long>();
    }

    private static List<byte[]> Frames(byte[] body)
    {
        var frames = new List<byte[]>();
        var offset = 0;
        while (offset < body.Length)
        {
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(body.AsSpan(offset, 4));
            frames.Add(body[(offset + 4)..(offset + 4 + length)]);
            offset += 4 + length;
        }

        return frames;
    }

    private async Task EndMembershipAsync(User user)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "DELETE FROM workspace.workspace_members WHERE user_id = @u AND workspace_id = @w", connection);
        command.Parameters.AddWithValue("u", user.Id);
        command.Parameters.AddWithValue("w", _a.WorkspaceId);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<int> ReadCountAsync(string table, Guid pageId) =>
        int.Parse((await OwnerScalarAsync($"SELECT count(*) FROM {table} WHERE page_id = '{pageId}'"))!);

    private async Task<string?> OwnerScalarAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (await command.ExecuteScalarAsync())?.ToString();
    }

    private async Task<string?> AsAppAsync(AppRoleTenant? tenant, string sql)
    {
        await using var connection = new NpgsqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        if (tenant is not null)
        {
            await using var scope = new NpgsqlCommand(
                "SELECT set_config('app.current_user_id', @u, true), set_config('app.current_account_id', @a, true), " +
                "set_config('app.current_workspace_id', @w, true), set_config('app.request_scope', 'app', true)",
                connection, transaction);
            scope.Parameters.AddWithValue("u", tenant.User.Id.ToString());
            scope.Parameters.AddWithValue("a", tenant.AccountId.ToString());
            scope.Parameters.AddWithValue("w", tenant.WorkspaceId.ToString());
            await scope.ExecuteNonQueryAsync();
        }

        await using var command = new NpgsqlCommand(sql, connection, transaction);
        var result = await command.ExecuteScalarAsync();
        return result?.ToString();
    }
}
