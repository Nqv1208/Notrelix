using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Notrelix.API;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Infrastructure.Data.Audit;
using Notrelix.Infrastructure.Data.Rls;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The workspace audit log read on the application role with row-level security enforced. Owner and Admin read the rows of
/// their workspace newest first in stable pages; a Member is refused and leaves a Denied row; a non-member gets the
/// unknown-id answer; another workspace's rows never come back, not even for an id that names them; and the first read
/// of an actor in five minutes leaves one read row carrying the filters.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class AuditLogReadAppRoleTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Base = new(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private User _mia = null!;
    private User _ana = null!;
    private List<AuditLog> _seeded = [];
    private AuditLog _otherWorkspaceRow = null!;

    public AuditLogReadAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "audit-owner@example.com", "Audit", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "audit-other@example.com", "Other", "hash");
        _mia = await AppRoleMembers.AddAsync(_fixture, _a, "Mia", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        _ana = await AppRoleMembers.AddAsync(_fixture, _a, "Ana", WorkspaceRole.Admin, WorkspaceMemberStatus.Active, "hash");
        await MarkWorkspaceAdminAsync(_ana.Id);

        // Rows of this workspace. Three share one timestamp, so the id is the tie-break that keeps paging exact.
        _seeded =
        [
            Row(_a.WorkspaceId, "MemberRoleChanged", "Succeeded", "Info", Base.AddDays(-3), _a.User.Id, "workspaces.member", _mia.Id, after: "{\"role\":\"Admin\"}"),
            Row(_a.WorkspaceId, "MemberRoleChanged", "Succeeded", "Warning", Base.AddDays(-2), _ana.Id, "workspaces.member", _mia.Id, after: "{\"role\":\"Member\"}"),
            Row(_a.WorkspaceId, "AccessDenied", "Denied", "Warning", Base.AddDays(-1), _mia.Id, "workspaces.workspace", _a.WorkspaceId),
            Row(_a.WorkspaceId, "SystemSweep", "Succeeded", "Info", Base.AddDays(-1), null),
            Row(_a.WorkspaceId, "SystemSweep", "Succeeded", "Info", Base.AddDays(-1), null),
        ];
        _otherWorkspaceRow = Row(_b.WorkspaceId, "MemberRoleChanged", "Succeeded", "Info", Base.AddDays(-2), _b.User.Id, "workspaces.member", _b.User.Id);
        await SaveRowsAsync([.. _seeded, _otherWorkspaceRow]);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Owner_PagesEveryRowNewestFirst_WithoutGapsOrRepeats()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var owner = await ClientFor(_a.User, factory);

        var ids = new List<string>();
        var cursor = (string?)null;
        var pages = 0;
        do
        {
            var path = $"/api/v1/workspaces/{_a.WorkspaceId}/audit-logs?limit=2&occurredTo={Uri.EscapeDataString(Base.ToString("O"))}"
                + (cursor is null ? string.Empty : $"&cursor={Uri.EscapeDataString(cursor)}");
            var (status, body) = await GetAsync(owner, path);
            status.Should().Be(HttpStatusCode.OK);
            foreach (var item in body.GetProperty("items").EnumerateArray())
            {
                ids.Add(item.GetProperty("id").GetString()!);
            }

            cursor = body.GetProperty("nextCursor").ValueKind == JsonValueKind.String ? body.GetProperty("nextCursor").GetString() : null;
            pages++;
        }
        while (cursor is not null && pages < 10);

        var expected = _seeded
            .OrderByDescending(r => r.OccurredAt)
            .ThenByDescending(r => r.Id.ToString(), StringComparer.Ordinal)
            .Select(r => r.Id.ToString())
            .ToList();
        ids.Should().Equal(expected, "the pages carry each row once, in occurred-at then id order");
        pages.Should().Be(3, "five rows in pages of two");
    }

    [Fact]
    public async Task Admin_ReadsOnlyTheRowsThatMatchEachFilter()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var ana = await ClientFor(_ana, factory);
        var until = Uri.EscapeDataString(Base.ToString("O"));

        var (_, denied) = await GetAsync(ana, $"/api/v1/workspaces/{_a.WorkspaceId}/audit-logs?action=AccessDenied&outcome=Denied&occurredTo={until}");
        denied.GetProperty("items").GetArrayLength().Should().Be(1);

        var (_, byActor) = await GetAsync(ana, $"/api/v1/workspaces/{_a.WorkspaceId}/audit-logs?actorUserId={_mia.Id}&occurredTo={until}");
        byActor.GetProperty("items").GetArrayLength().Should().Be(1, "Mia is the actor of the seeded denied row only");

        var (_, warnings) = await GetAsync(ana, $"/api/v1/workspaces/{_a.WorkspaceId}/audit-logs?severity=Warning&occurredTo={until}");
        warnings.GetProperty("items").GetArrayLength().Should().Be(2);

        var (_, byResource) = await GetAsync(ana, $"/api/v1/workspaces/{_a.WorkspaceId}/audit-logs?resourceType=workspaces.member&resourceId={_mia.Id}&occurredTo={until}");
        byResource.GetProperty("items").GetArrayLength().Should().Be(2);

        var (_, ranged) = await GetAsync(ana, $"/api/v1/workspaces/{_a.WorkspaceId}/audit-logs?occurredFrom={Uri.EscapeDataString(Base.AddDays(-2).ToString("O"))}&occurredTo={until}");
        ranged.GetProperty("items").GetArrayLength().Should().Be(4, "the range starts inclusive and ends exclusive");

        var row = denied.GetProperty("items")[0];
        row.GetProperty("actorUserId").GetString().Should().Be(_mia.Id.ToString());
        row.GetProperty("actorType").GetString().Should().Be("User");
        row.GetProperty("outcome").GetString().Should().Be("Denied");
        row.TryGetProperty("ipAddress", out _).Should().BeFalse("client address is not part of the read model");
        row.TryGetProperty("userAgent", out _).Should().BeFalse("user agent is not part of the read model");
        row.GetProperty("metadata").ValueKind.Should().Be(JsonValueKind.Object);

        var (_, system) = await GetAsync(ana, $"/api/v1/workspaces/{_a.WorkspaceId}/audit-logs?action=SystemSweep&occurredTo={until}");
        system.GetProperty("items")[0].GetProperty("actorType").GetString().Should().Be("System");
        system.GetProperty("items")[0].GetProperty("actorUserId").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task Member_IsRefused_AndTheRefusalWritesOneDeniedRow()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var mia = await ClientFor(_mia, factory);

        var before = (await WorkspaceRowsAsync()).Select(r => r.Id).ToHashSet();

        var (status, _) = await GetAsync(mia, $"/api/v1/workspaces/{_a.WorkspaceId}/audit-logs", expectOk: false);

        status.Should().Be(HttpStatusCode.Forbidden);
        var added = (await WorkspaceRowsAsync()).Where(r => !before.Contains(r.Id)).ToList();
        added.Should().ContainSingle("the refusal leaves exactly one row");
        added[0].Action.Should().Be("AccessDenied");
        added[0].Outcome.Should().Be("Denied");
        added[0].ActorUserId.Should().Be(_mia.Id);
        added[0].MetadataJson.RootElement.GetProperty("permission").GetString().Should().Be("ReadAudit");
    }

    [Fact]
    public async Task PersonOutsideTheWorkspace_GetsTheUnknownIdAnswer_AndWritesNoRowHere()
    {
        var outsider = await AppRoleTenants.SeedAsync(_fixture, "audit-stranger@example.com", "Stranger", "hash");
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var stranger = await ClientFor(outsider.User, factory);

        var (status, _) = await GetAsync(stranger, $"/api/v1/workspaces/{_a.WorkspaceId}/audit-logs", expectOk: false);

        status.Should().Be(HttpStatusCode.NotFound);
        (await WorkspaceRowsAsync()).Should().NotContain(r => r.Outcome == "Denied" && r.ActorUserId == outsider.User.Id);
    }

    [Fact]
    public async Task AnotherWorkspacesRows_NeverComeBack_NotEvenForTheirIdOrWorkspaceId()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var owner = await ClientFor(_a.User, factory);

        var (_, mine) = await GetAsync(owner, $"/api/v1/workspaces/{_a.WorkspaceId}/audit-logs?action=MemberRoleChanged&limit=200");
        mine.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetString())
            .Should().NotContain(_otherWorkspaceRow.Id.ToString());

        var (status, _) = await GetAsync(owner, $"/api/v1/workspaces/{_b.WorkspaceId}/audit-logs", expectOk: false);
        status.Should().Be(HttpStatusCode.NotFound, "the owner of one workspace is a non-member of the other");

        // The policy itself, on the application role: a workspace Admin of A reads nothing of B, even when asked for it by id.
        (await ReadRowsAsync(_a.AccountId, _a.WorkspaceId, _ana.Id, r => r.WorkspaceId == _b.WorkspaceId))
            .Should().BeEmpty("row-level security answers only for workspaces the reader administers");
        (await ReadRowsAsync(_a.AccountId, _a.WorkspaceId, _a.User.Id, r => r.WorkspaceId == _a.WorkspaceId && r.Action != "AuditLogRead"))
            .Should().HaveCount(_seeded.Count, "the workspace Owner reads every seeded row of the workspace");
    }

    [Fact]
    public async Task OnlyOwnerAndAdmin_ReadTheRows_AndAMemberReadsNone()
    {
        (await ReadRowsAsync(_a.AccountId, _a.WorkspaceId, _ana.Id, r => r.WorkspaceId == _a.WorkspaceId)).Should().HaveCount(_seeded.Count);
        (await ReadRowsAsync(_a.AccountId, _a.WorkspaceId, _mia.Id, r => r.WorkspaceId == _a.WorkspaceId)).Should().BeEmpty("a plain Member reads none");
    }

    [Fact]
    public async Task AdminRead_WritesOneReadRow_InsideFiveMinutes_AndNamesTheFiltersOnly()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var ana = await ClientFor(_ana, factory);

        (await GetAsync(ana, $"/api/v1/workspaces/{_a.WorkspaceId}/audit-logs?action=MemberRoleChanged")).Item1.Should().Be(HttpStatusCode.OK);
        (await GetAsync(ana, $"/api/v1/workspaces/{_a.WorkspaceId}/audit-logs?action=AccessDenied")).Item1.Should().Be(HttpStatusCode.OK);

        var reads = (await WorkspaceRowsAsync()).Where(r => r.Action == "AuditLogRead" && r.ActorUserId == _ana.Id).ToList();
        reads.Should().ContainSingle("two reads inside one five-minute window write one row");
        var summary = reads.Single().AfterJson!.RootElement;
        summary.GetProperty("action").GetString().Should().Be("MemberRoleChanged", "the first read's filter is recorded");
        summary.ToString().Should().NotContain(_seeded[0].Id.ToString(), "the rows themselves are never recorded");
        reads.Single().MetadataJson.RootElement.ToString().Should().Be("{}");
    }

    [Fact]
    public async Task AdminRead_WritesAgain_AfterTheWindowHasPassed()
    {
        await SaveRowsAsync([Row(_a.WorkspaceId, "AuditLogRead", "Succeeded", "Info", DateTimeOffset.UtcNow.AddMinutes(-6), _ana.Id, null, null)]);
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var ana = await ClientFor(_ana, factory);

        (await GetAsync(ana, $"/api/v1/workspaces/{_a.WorkspaceId}/audit-logs?action=AccessDenied")).Item1.Should().Be(HttpStatusCode.OK);

        (await WorkspaceRowsAsync()).Count(r => r.Action == "AuditLogRead" && r.ActorUserId == _ana.Id).Should().Be(2);
    }

    [Fact]
    public async Task Owner_ExportsTheMatchingRowsAsCsv_AndOneExportRowNamesTheFiltersAndTheCount()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var owner = await ClientFor(_a.User, factory);

        var response = await owner.GetAsync($"/api/v1/workspaces/{_a.WorkspaceId}/audit-logs/export?action=MemberRoleChanged&occurredFrom={Uri.EscapeDataString(Base.AddDays(-10).ToString("O"))}");

        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, text);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/csv");
        text.TrimStart('\uFEFF').Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Should().HaveCount(3, "a header and the two seeded role changes of this workspace, never the other workspace's row");
        var exports = (await WorkspaceRowsAsync()).Where(r => r.Action == "AuditLogExport").ToList();
        exports.Should().ContainSingle();
        exports[0].ActorUserId.Should().Be(_a.User.Id);
        exports[0].AfterJson!.RootElement.GetProperty("rowCount").GetInt32().Should().Be(2);
        exports[0].AfterJson!.RootElement.GetProperty("action").GetString().Should().Be("MemberRoleChanged");
    }

    [Fact]
    public async Task Admin_CannotExport_AndNoRowIsServed()
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var ana = await ClientFor(_ana, factory);

        var (status, _) = await GetAsync(ana, $"/api/v1/workspaces/{_a.WorkspaceId}/audit-logs/export", expectOk: false);

        status.Should().Be(HttpStatusCode.Forbidden, "only the workspace Owner exports");
        (await WorkspaceRowsAsync()).Should().NotContain(r => r.Action == "AuditLogExport");
    }

    [Fact]
    public async Task Export_OfMoreThanTenThousandRows_IsRefusedAndWritesNoExportRow()
    {
        await SaveRowsAsync(Enumerable.Range(0, 10_001).Select(i =>
            Row(_a.WorkspaceId, "BulkNoise", "Succeeded", "Info", DateTimeOffset.UtcNow.AddMinutes(-1).AddMilliseconds(-i), null)));
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var owner = await ClientFor(_a.User, factory);

        var response = await owner.GetAsync($"/api/v1/workspaces/{_a.WorkspaceId}/audit-logs/export?action=BulkNoise");
        var body = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, body);
        body.Should().Contain("governance.audit-log.export-too-large");
        (await WorkspaceRowsAsync()).Should().NotContain(r => r.Action == "AuditLogExport");
    }

    [Theory]
    [InlineData("limit=0")]
    [InlineData("limit=201")]
    [InlineData("severity=Loud")]
    [InlineData("cursor=not-a-cursor")]
    [InlineData("resourceType=Board")]
    public async Task InvalidFilters_AreRefused_WithoutRows(string query)
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var owner = await ClientFor(_a.User, factory);

        var (status, _) = await GetAsync(owner, $"/api/v1/workspaces/{_a.WorkspaceId}/audit-logs?{query}", expectOk: false);

        status.Should().Be(HttpStatusCode.BadRequest);
    }

    private async Task MarkWorkspaceAdminAsync(Guid userId)
    {
        await using var connection = new Npgsql.NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var update = new Npgsql.NpgsqlCommand(
            "UPDATE authz.access_grants SET is_workspace_admin = true WHERE workspace_id = @w AND user_id = @u",
            connection);
        update.Parameters.AddWithValue("w", _a.WorkspaceId);
        update.Parameters.AddWithValue("u", userId);
        await update.ExecuteNonQueryAsync();
    }

    private static AuditLog Row(
        Guid workspaceId, string action, string outcome, string severity, DateTimeOffset occurredAt,
        Guid? actorUserId, string? resourceType = null, Guid? resourceId = null, string? after = null)
    {
        return new AuditLog(
            workspaceId: workspaceId,
            actorUserId: actorUserId,
            actorType: actorUserId is null ? "System" : "User",
            action: action,
            resourceType: resourceType,
            resourceId: resourceId,
            subjectType: null,
            subjectId: null,
            severity: severity,
            outcome: outcome,
            ipAddress: null,
            userAgent: null,
            requestId: null,
            correlationId: null,
            causationId: null,
            beforeJson: null,
            afterJson: after is null ? null : JsonDocument.Parse(after),
            metadataJson: null,
            occurredAt: occurredAt);
    }

    private async Task SaveRowsAsync(IEnumerable<AuditLog> rows)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        ctx.EnterpriseAuditLogs.AddRange(rows);
        await ctx.SaveChangesAsync();
    }

    private async Task<List<AuditLog>> WorkspaceRowsAsync()
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        return await ctx.EnterpriseAuditLogs.AsNoTracking()
            .Where(a => a.WorkspaceId == _a.WorkspaceId)
            .ToListAsync();
    }

    private async Task<List<AuditLog>> ReadRowsAsync(Guid accountId, Guid workspaceId, Guid userId, Func<AuditLog, bool> where)
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetWorkspace(accountId, workspaceId, userId);
        await using var db = _fixture.CreateAppContext(tenant);
        var rls = new RlsSessionContext(db, Options.Create(new RlsOptions { SetSessionContext = true }), tenant);
        await using var tx = await db.Database.BeginTransactionAsync();
        await rls.ApplyAsync(default);
        var rows = await db.EnterpriseAuditLogs.AsNoTracking()
            .Where(a => a.WorkspaceId == _a.WorkspaceId || a.WorkspaceId == _b.WorkspaceId)
            .ToListAsync();
        return rows.Where(where).ToList();
    }

    private static async Task<(HttpStatusCode, JsonElement)> GetAsync(HttpClient client, string path, bool expectOk = true)
    {
        var response = await client.GetAsync(path);
        var text = await response.Content.ReadAsStringAsync();
        if (expectOk)
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK, text);
        }

        var body = response.IsSuccessStatusCode ? JsonDocument.Parse(text).RootElement.Clone() : default;
        return (response.StatusCode, body);
    }

    private static async Task<HttpClient> ClientFor(User who, WebApplicationFactory<Program> factory)
    {
        string token;
        using (var scope = factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return client;
    }
}
