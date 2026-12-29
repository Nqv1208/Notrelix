using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Domain.Accounts.Members;
using Notrelix.Domain.Billing.Entitlements;
using Notrelix.Domain.Billing.Plans;
using Notrelix.Domain.Billing.Subscriptions;
using Notrelix.Domain.Governance.Roles;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Infrastructure.Billing;
using Notrelix.Infrastructure.Data.Authz;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// Every way a person can take a seat, over HTTP on the application role with the real gate: at the plan's limit each one is
/// refused with the same reason and changes nothing, with one seat free each one takes it, and two different ways asked at
/// once never take the same last seat. The Free plan holds ten member seats and five guest seats.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class BillingSeatPathsRealRoleTests : IAsyncLifetime
{
    private const int MemberSeats = 10;
    private const int GuestSeats = 5;

    public const string ByToken = "an invitation by its link";
    public const string ById = "an invitation from the list";
    public const string Registering = "an invitation while registering";
    public const string Added = "added directly";
    public const string Reactivated = "reactivated";
    public const string Raised = "a guest made a member";
    public const string CustomRoleGiven = "a guest given a member-based custom role";
    public const string OwnWorkspace = "creating a workspace";

    private readonly AppRoleTestContainer _fixture;
    private WebApplicationFactory<Program> _host = null!;
    private AppRoleTenant _a = null!;

    public BillingSeatPathsRealRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "seat-paths@example.com", "SeatPaths", "hash");
        // As after registering: the person also owns the account, which giving or taking a billing role asks for.
        await SeedAsync((db, now) =>
        {
            db.AccountMembers.Add(AccountMember.Create(_a.AccountId, _a.User.Id, AccountRole.Owner, _a.User.Id, now));
            return Task.CompletedTask;
        });
        _host = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
    }

    public Task DisposeAsync()
    {
        _host.Dispose();
        return Task.CompletedTask;
    }

    // ───────────────────────── Seeds ─────────────────────────

    private async Task SeedAsync(Func<Notrelix.Infrastructure.Data.ApplicationDbContext, DateTimeOffset, Task> seed)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        await seed(owner, DateTimeOffset.UtcNow);
        await owner.SaveChangesAsync();
    }

    /// <summary>Fills the account up to <paramref name="taken"/> active seats of one kind. The owner already takes one member seat.</summary>
    private Task FillAsync(WorkspaceRole role, int taken) => SeedAsync((db, now) =>
    {
        for (var i = role == WorkspaceRole.Guest ? 0 : 1; i < taken; i++)
        {
            var user = User.Create($"fill-{Guid.NewGuid():N}@example.com", $"Fill {i}", "hash", now, true);
            db.Users.Add(user);
            db.WorkspaceMembers.Add(WorkspaceMember.Create(_a.AccountId, _a.WorkspaceId, user.Id, role, _a.User.Id, now));
        }

        return Task.CompletedTask;
    });

    private async Task<User> AccountMemberAsync()
    {
        var user = await AppRoleUsers.AddAsync(_fixture, $"colleague-{Guid.NewGuid():N}@example.com", "Colleague", "hash");
        await SeedAsync((db, now) =>
        {
            db.AccountMembers.Add(AccountMember.Create(_a.AccountId, user.Id, AccountRole.Admin, _a.User.Id, now));
            db.AccessGrants.Add(new AccessGrant(
                accountId: _a.AccountId, workspaceId: null, userId: user.Id, sourceContext: "Account",
                membershipStatus: "Active", roleCodes: ["Admin"], permissionCodes: [], isAccountAdmin: true, isWorkspaceAdmin: false, grantedAt: now));
            return Task.CompletedTask;
        });
        return user;
    }

    /// <summary>Custom roles exist on Enterprise only, whose seats are unlimited: a granted limit brings the ten seats back.</summary>
    private Task EnterpriseWithTenMemberSeatsAsync() => SeedAsync((db, now) =>
    {
        db.Subscriptions.Add(Subscription.Create(
            _a.AccountId, PlanCatalogSeed.EnterpriseId, SubscriptionTier.Enterprise, now.AddDays(-1), now.AddDays(30), null, now));
        db.Entitlements.Add(Entitlement.Create(
            _a.AccountId, FeatureCode.Create(BillingCapabilityCode.MemberSeat), MemberSeats, EntitlementSource.Manual, now));
        return Task.CompletedTask;
    });

    /// <summary>Prepares the person of one path and returns the request that takes the seat.</summary>
    private async Task<Func<Task<Answer>>> PrepareAsync(string path)
    {
        var members = $"/api/v1/workspaces/{_a.WorkspaceId}/members";
        switch (path)
        {
            case ByToken:
                var byToken = await AppRoleUsers.AddAsync(_fixture, _a.InvitationEmail, "Invitee", "hash");
                return () => SendAsync(byToken, HttpMethod.Post, "/api/v1/invitations/accept", new { token = _a.InvitationToken });
            case ById:
                var byId = await AppRoleUsers.AddAsync(_fixture, _a.InvitationEmail, "Invitee", "hash");
                var invitation = await ScalarAsync<Guid>("SELECT id FROM workspace.workspace_invitations WHERE token_hash = @h", ("h", _a.InvitationTokenHash));
                return () => SendAsync(byId, HttpMethod.Post, $"/api/v1/invitations/{invitation}/accept", new { });
            case Registering:
                return () => SendAsync(null, HttpMethod.Post, "/api/v1/invitations/accept-with-registration",
                    new { token = _a.InvitationToken, name = "New person", password = "Correct-Horse-9!" });
            case Added:
                var added = await AccountMemberAsync();
                return () => SendAsync(_a.User, HttpMethod.Post, $"{members}/add", new { userId = added.Id, role = "Member" });
            case Reactivated:
                var suspended = await AppRoleMembers.AddAsync(_fixture, _a, "Suspended", WorkspaceRole.Member, WorkspaceMemberStatus.Suspended, "hash");
                return async () => await SendAsync(_a.User, HttpMethod.Post, $"{members}/{suspended.Id}/activate", new { expectedVersion = await VersionAsync(suspended.Id) });
            case Raised:
                var raised = await AppRoleMembers.AddAsync(_fixture, _a, "Raised", WorkspaceRole.Guest, WorkspaceMemberStatus.Active, "hash");
                return async () => await SendAsync(_a.User, HttpMethod.Patch, $"{members}/{raised.Id}", new { role = "Member", expectedVersion = await VersionAsync(raised.Id) });
            case CustomRoleGiven:
                await EnterpriseWithTenMemberSeatsAsync();
                var guest = await AppRoleMembers.AddAsync(_fixture, _a, "Custom", WorkspaceRole.Guest, WorkspaceMemberStatus.Active, "hash");
                var role = await SeedRoleAsync(CustomRoleBase.Member);
                return () => SendAsync(_a.User, HttpMethod.Put, $"{members}/{guest.Id}/custom-role", new { roleId = role });
            default:
                // Workspaces are counted too, so this account gets room for them: only the seat decides here.
                await SeedAsync((db, now) =>
                {
                    db.Entitlements.Add(Entitlement.Create(
                        _a.AccountId, FeatureCode.Create(BillingCapabilityCode.WorkspaceCount), 20, EntitlementSource.Manual, now));
                    return Task.CompletedTask;
                });
                var creator = await AccountMemberAsync();
                return () => SendAsync(creator, HttpMethod.Post, $"/api/v1/accounts/{_a.AccountId}/workspaces", new { name = "Own", isPersonal = false });
        }
    }

    private async Task<Guid> SeedRoleAsync(CustomRoleBase basedOn)
    {
        var id = Guid.Empty;
        await SeedAsync((db, now) =>
        {
            var role = CustomRole.Create(_a.AccountId, $"Role {Guid.NewGuid():N}"[..20], null, basedOn, ["ViewBilling"], [], _a.User.Id, now);
            id = role.Id;
            db.CustomRoles.Add(role);
            return Task.CompletedTask;
        });
        return id;
    }

    // ───────────────────────── Requests and reads ─────────────────────────

    private sealed record Answer(HttpStatusCode Status, JsonElement Body, string Text)
    {
        public bool Succeeded => (int)Status is >= 200 and < 300;
        public string? Member(string name) => Body.TryGetProperty(name, out var value) ? value.GetString() : null;
    }

    private async Task<Answer> SendAsync(User? who, HttpMethod method, string url, object? body = null)
    {
        using var client = _host.CreateClient();
        if (who is not null)
        {
            using var scope = _host.Services.CreateScope();
            client.DefaultRequestHeaders.Authorization = new("Bearer", scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who));
        }

        using var request = new HttpRequestMessage(method, url);
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        var json = string.IsNullOrWhiteSpace(text) ? "{}" : text;
        return new Answer(response.StatusCode, JsonDocument.Parse(json).RootElement is { ValueKind: JsonValueKind.Object } o ? o : default(JsonElement), text);
    }

    private async Task<T> ScalarAsync<T>(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    private Task<long> VersionAsync(Guid userId) => ScalarAsync<long>("SELECT version FROM workspace.workspace_members WHERE user_id = @u", ("u", userId));

    /// <summary>What Billing itself counts: the number a refusal and the billing page rest on.</summary>
    private async Task<(int Members, int Guests)> CountedAsync()
    {
        await using var connection = new NpgsqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var command = new NpgsqlCommand(
            "SELECT set_config('app.current_user_id', @u, true), set_config('app.current_account_id', @a, true), " +
            "set_config('app.current_workspace_id', @w, true), set_config('app.request_scope', 'app', true)", connection, transaction);
        command.Parameters.AddWithValue("u", _a.User.Id.ToString());
        command.Parameters.AddWithValue("a", _a.AccountId.ToString());
        command.Parameters.AddWithValue("w", _a.WorkspaceId.ToString());
        await command.ExecuteNonQueryAsync();
        await using var usage = new NpgsqlCommand("SELECT member_seats, guest_seats FROM ops.billing_account_usage(@a, @w)", connection, transaction);
        usage.Parameters.AddWithValue("a", _a.AccountId);
        usage.Parameters.AddWithValue("w", _a.WorkspaceId);
        await using var reader = await usage.ExecuteReaderAsync();
        (await reader.ReadAsync()).Should().BeTrue();
        return (reader.GetInt32(0), reader.GetInt32(1));
    }

    private static readonly string[] MemberPaths = [ByToken, ById, Registering, Added, Reactivated, Raised, CustomRoleGiven, OwnWorkspace];

    public static TheoryData<string> Paths()
    {
        var data = new TheoryData<string>();
        foreach (var path in MemberPaths) data.Add(path);
        return data;
    }

    // ───────────────────────── The limit, on every way ─────────────────────────

    [Theory]
    [MemberData(nameof(Paths))]
    public async Task WithNoMemberSeatFree_ItIsRefusedWithTheReason_AndChangesNothing(string path)
    {
        var take = await PrepareAsync(path);
        await FillAsync(WorkspaceRole.Member, MemberSeats);
        var before = await CountedAsync();
        before.Members.Should().Be(MemberSeats);

        var answer = await take();

        answer.Status.Should().Be(HttpStatusCode.BadRequest, answer.Text);
        answer.Member("ruleCode").Should().Be(path == CustomRoleGiven ? "Governance_Role_NoSeat" : "Workspaces_Member_SeatUnavailable", answer.Text);
        answer.Member("planReason").Should().Be("limit_reached", answer.Text);
        (await CountedAsync()).Should().Be(before);
        (await ScalarAsync<string>("SELECT status FROM workspace.workspace_invitations WHERE token_hash = @h", ("h", _a.InvitationTokenHash)))
            .Should().Be("Pending", "a refused person can use the invitation once a seat is free");
        (await ScalarAsync<long>("SELECT count(*) FROM workspace.workspaces WHERE account_id = @a", ("a", _a.AccountId))).Should().Be(1);
    }

    [Theory]
    [MemberData(nameof(Paths))]
    public async Task WithOneMemberSeatFree_ItTakesThatSeat(string path)
    {
        var take = await PrepareAsync(path);
        await FillAsync(WorkspaceRole.Member, MemberSeats - 1);

        var answer = await take();

        answer.Succeeded.Should().BeTrue(answer.Text);
        (await CountedAsync()).Members.Should().Be(MemberSeats, "the seat it took is counted");
    }

    [Fact]
    public async Task TheGuestSeats_AreCountedApart_AndRefusedTheSameWay()
    {
        await FillAsync(WorkspaceRole.Guest, GuestSeats);
        var member = await AppRoleMembers.AddAsync(_fixture, _a, "Lowered", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        var guest = await AppRoleMembers.AddAsync(_fixture, _a, "Returning", WorkspaceRole.Guest, WorkspaceMemberStatus.Suspended, "hash");
        var members = $"/api/v1/workspaces/{_a.WorkspaceId}/members";

        var lowered = await SendAsync(_a.User, HttpMethod.Patch, $"{members}/{member.Id}", new { role = "Guest", expectedVersion = await VersionAsync(member.Id) });
        var returned = await SendAsync(_a.User, HttpMethod.Post, $"{members}/{guest.Id}/activate", new { expectedVersion = await VersionAsync(guest.Id) });

        foreach (var answer in new[] { lowered, returned })
        {
            answer.Status.Should().Be(HttpStatusCode.BadRequest, answer.Text);
            answer.Member("ruleCode").Should().Be("Workspaces_Member_SeatUnavailable");
            answer.Member("planReason").Should().Be("limit_reached");
        }

        (await CountedAsync()).Should().Be((2, GuestSeats));
    }

    // ───────────────────────── The last seat, asked twice at once ─────────────────────────

    [Theory]
    [InlineData(ByToken, Added)]
    [InlineData(Reactivated, Raised)]
    [InlineData(OwnWorkspace, Reactivated)]
    [InlineData(CustomRoleGiven, Added)]
    [InlineData(Registering, Raised)]
    public async Task TwoWaysAtOnce_NeverTakeTheSameLastSeat(string first, string second)
    {
        var one = await PrepareAsync(first);
        var two = await PrepareAsync(second);
        await FillAsync(WorkspaceRole.Member, MemberSeats - 1);
        // Two first requests at once would each start a host, and the one that is not kept would run on, with its workers.
        _ = _host.Server;

        var answers = await Task.WhenAll(one(), two());

        answers.Count(a => a.Succeeded).Should().Be(1, string.Join(" | ", answers.Select(a => a.Text)));
        answers.Single(a => !a.Succeeded).Member("planReason").Should().Be("limit_reached", answers.Single(a => !a.Succeeded).Text);
        (await CountedAsync()).Members.Should().Be(MemberSeats);
    }

    [Fact]
    public async Task TwoWorkspacesCreatedAtOnce_NeverPassTheWorkspaceLimit()
    {
        var creator = await AccountMemberAsync();
        await SeedAsync((db, now) =>
        {
            db.Entitlements.Add(Entitlement.Create(
                _a.AccountId, FeatureCode.Create(BillingCapabilityCode.WorkspaceCount), 2, EntitlementSource.Manual, now));
            return Task.CompletedTask;
        });

        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(i =>
            SendAsync(creator, HttpMethod.Post, $"/api/v1/accounts/{_a.AccountId}/workspaces", new { name = $"Race {i}", isPersonal = false })));

        answers.Count(a => a.Succeeded).Should().Be(1, string.Join(" | ", answers.Select(a => a.Text)));
        answers.Where(a => !a.Succeeded).Should().OnlyContain(a =>
            a.Status == HttpStatusCode.UnprocessableEntity && a.Member("errorCode") == "workspaces.workspace.plan-limit" && a.Member("planReason") == "limit_reached");
        (await ScalarAsync<long>("SELECT count(*) FROM workspace.workspaces WHERE account_id = @a", ("a", _a.AccountId))).Should().Be(2);
    }

    // ───────────────────────── What a limit never does ─────────────────────────

    [Fact]
    public async Task AnAccountOverItsLimit_KeepsEverybodyWorking_AndMayLowerItself()
    {
        var member = await AppRoleMembers.AddAsync(_fixture, _a, "Working", WorkspaceRole.Member, WorkspaceMemberStatus.Active, "hash");
        await FillAsync(WorkspaceRole.Member, MemberSeats + 3);
        (await CountedAsync()).Members.Should().BeGreaterThan(MemberSeats);

        (await SendAsync(member, HttpMethod.Get, $"/api/v1/boards/{_a.BoardId}")).Status.Should().Be(HttpStatusCode.OK);
        var edited = await SendAsync(_a.User, HttpMethod.Patch, $"/api/v1/boards/{_a.BoardId}", new
        {
            title = "Still editable",
            expectedVersion = await ScalarAsync<long>("SELECT version FROM work.boards WHERE id = @b", ("b", _a.BoardId)),
        });
        edited.Status.Should().Be(HttpStatusCode.OK, edited.Text);
        var raised = await SendAsync(_a.User, HttpMethod.Patch, $"/api/v1/workspaces/{_a.WorkspaceId}/members/{member.Id}",
            new { role = "Admin", expectedVersion = await VersionAsync(member.Id) });
        raised.Succeeded.Should().BeTrue("a member who becomes an admin takes no new seat: " + raised.Text);
        var suspended = await SendAsync(_a.User, HttpMethod.Post, $"/api/v1/workspaces/{_a.WorkspaceId}/members/{member.Id}/suspend",
            new { expectedVersion = await VersionAsync(member.Id) });
        suspended.Succeeded.Should().BeTrue(suspended.Text);
    }

    [Fact]
    public async Task RestoringADeletedWorkspace_IsNeverRefused_AndItsPeopleCountAgain()
    {
        await FillAsync(WorkspaceRole.Member, MemberSeats + 1);
        Task<long> WorkspaceVersionAsync() => ScalarAsync<long>("SELECT version FROM workspace.workspaces WHERE id = @w", ("w", _a.WorkspaceId));
        var deleted = await SendAsync(
            _a.User, HttpMethod.Delete, $"/api/v1/workspaces/{_a.WorkspaceId}?expectedVersion={await WorkspaceVersionAsync()}");
        deleted.Succeeded.Should().BeTrue(deleted.Text);

        var restored = await SendAsync(_a.User, HttpMethod.Post, $"/api/v1/workspaces/{_a.WorkspaceId}/restore",
            new { expectedVersion = await WorkspaceVersionAsync() });

        restored.Succeeded.Should().BeTrue("a limit never keeps an account from its own data: " + restored.Text);
        (await CountedAsync()).Members.Should().Be(MemberSeats + 1);
        var nobodyNew = await (await PrepareAsync(ByToken))();
        nobodyNew.Member("planReason").Should().Be("limit_reached", nobodyNew.Text);
    }

    [Fact]
    public async Task AMemberBasedCustomRole_MakesAGuestAMemberSeat_UntilTheRoleIsArchivedOrTakenAway()
    {
        var guest = await AppRoleMembers.AddAsync(_fixture, _a, "Custom", WorkspaceRole.Guest, WorkspaceMemberStatus.Active, "hash");
        (await CountedAsync()).Should().Be((1, 1));
        var member = await SeedRoleAsync(CustomRoleBase.Member);
        var stillGuest = await SeedRoleAsync(CustomRoleBase.Guest);

        Task AssignAsync(Guid role) => ScalarAsync<long>(
            "WITH gone AS (DELETE FROM governance.member_role_assignments WHERE member_id = @u) SELECT 1::bigint", ("u", guest.Id))
            .ContinueWith(_ => SeedAsync((db, now) =>
            {
                db.MemberRoleAssignments.Add(MemberRoleAssignment.Create(_a.AccountId, _a.WorkspaceId, guest.Id, role, now));
                return Task.CompletedTask;
            }), TaskScheduler.Default).Unwrap();

        await AssignAsync(stillGuest);
        (await CountedAsync()).Should().Be((1, 1));
        await AssignAsync(member);
        (await CountedAsync()).Should().Be((2, 0));
        await ScalarAsync<Guid>("UPDATE governance.custom_roles SET status = 'Archived' WHERE id = @r RETURNING id", ("r", member));
        (await CountedAsync()).Should().Be((1, 1), "an archived role gives nobody anything");
    }

    /// <summary>
    /// A person with a custom role is given the Member role while every member seat is taken. A role based on Guest leaves them on
    /// a guest seat, so the plan refuses and the custom role stays. A role based on Member has them on a member seat already, so
    /// nothing is asked for again.
    /// </summary>
    [Theory]
    [InlineData(CustomRoleBase.Guest, false)]
    [InlineData(CustomRoleBase.Member, true)]
    public async Task AGuestWithACustomRole_GivenTheMemberRoleOnAFullPlan_NeedsASeatOnlyWhenTheRoleDidNotTakeOne(CustomRoleBase basedOn, bool admitted)
    {
        var guest = await AppRoleMembers.AddAsync(_fixture, _a, "Custom", WorkspaceRole.Guest, WorkspaceMemberStatus.Active, "hash");
        var role = await SeedRoleAsync(basedOn);
        await SeedAsync((db, now) =>
        {
            db.MemberRoleAssignments.Add(MemberRoleAssignment.Create(_a.AccountId, _a.WorkspaceId, guest.Id, role, now));
            return Task.CompletedTask;
        });
        await FillAsync(WorkspaceRole.Member, MemberSeats);
        var before = await CountedAsync();
        before.Should().Be(admitted ? (MemberSeats + 1, 0) : (MemberSeats, 1));
        var member = $"/api/v1/workspaces/{_a.WorkspaceId}/members/{guest.Id}";
        async Task<Answer> RaiseAsync() =>
            await SendAsync(_a.User, HttpMethod.Patch, member, new { role = "Member", expectedVersion = await VersionAsync(guest.Id) });

        var version = await VersionAsync(guest.Id);
        var raised = await RaiseAsync();

        raised.Succeeded.Should().Be(admitted, raised.Text);
        (await CountedAsync()).Should().Be(before);
        (await HeldRolesAsync(guest.Id)).Should().Be(1, "the custom role is taken off by its own request");
        if (!admitted)
        {
            raised.Member("ruleCode").Should().Be("Workspaces_Member_SeatUnavailable", raised.Text);
            raised.Member("planReason").Should().Be("limit_reached", raised.Text);
            (await VersionAsync(guest.Id)).Should().Be(version);
            return;
        }

        // Sent again, as the app does when taking the custom role off failed: nothing changes and nothing is refused.
        version = await VersionAsync(guest.Id);
        var again = await RaiseAsync();
        again.Succeeded.Should().BeTrue(again.Text);
        (await VersionAsync(guest.Id)).Should().Be(version);
        var removed = await SendAsync(_a.User, HttpMethod.Delete, $"{member}/custom-role");
        removed.Succeeded.Should().BeTrue(removed.Text);
        (await HeldRolesAsync(guest.Id)).Should().Be(0);
        (await CountedAsync()).Should().Be(before);
    }

    private Task<long> HeldRolesAsync(Guid userId) =>
        ScalarAsync<long>("SELECT count(*) FROM governance.member_role_assignments WHERE member_id = @u", ("u", userId));
}
