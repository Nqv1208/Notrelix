using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Notrelix.Domain.Accounts.Accounts;
using Notrelix.Domain.Accounts.Members;
using Notrelix.Infrastructure.Data.Authz;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// <c>GET /api/v1/accounts</c> over the real HTTP graph under the application role: a person lists exactly the
/// Accounts they hold an active membership in, with their own role, and never an Account of another tenant, one
/// they were removed from, or a person's membership row that is not their own.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class AccountListAppRoleTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private Guid _alphaOfA;
    private Guid _zetaOfA;
    private Guid _joinedByA;
    private Guid _removedFromA;
    private Guid _aardvarkOfB;

    public AccountListAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "a-acclist@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "b-acclist@example.com", "Bbb", "hash");

        _zetaOfA = await AddAccountAsync("Zeta Co", _a.User.Id, AccountRole.Owner);
        _alphaOfA = await AddAccountAsync("Alpha Co", _a.User.Id, AccountRole.Owner);
        _aardvarkOfB = await AddAccountAsync("Aardvark Co", _b.User.Id, AccountRole.Owner);
        // A joins B's other Account as a plain Member, and was removed from a third one.
        _joinedByA = await AddAccountAsync("Joined Co", _b.User.Id, AccountRole.Owner);
        await AddMemberAsync(_joinedByA, _a.User.Id, AccountRole.Member, "Active");
        _removedFromA = await AddAccountAsync("Removed Co", _b.User.Id, AccountRole.Owner);
        await AddMemberAsync(_removedFromA, _a.User.Id, AccountRole.Member, "Removed");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<Guid> AddAccountAsync(string name, Guid owner, AccountRole role)
    {
        var now = DateTimeOffset.UtcNow;
        var account = Account.Create(name, $"{name.ToLowerInvariant().Replace(' ', '-')}-{Guid.NewGuid():N}"[..24],
            AccountType.Team, owner, now);
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(tenant);
        ctx.Accounts.Add(account);
        ctx.AccountMembers.Add(AccountMember.Create(account.Id, owner, role, owner, now));
        ctx.AccessGrants.Add(Grant(account.Id, owner, role, "Active", now));
        await ctx.SaveChangesAsync();
        return account.Id;
    }

    private async Task AddMemberAsync(Guid accountId, Guid userId, AccountRole role, string status)
    {
        var now = DateTimeOffset.UtcNow;
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        await using (var ctx = _fixture.CreateOwnerContext(tenant))
        {
            ctx.AccountMembers.Add(AccountMember.Create(accountId, userId, role, userId, now));
            ctx.AccessGrants.Add(Grant(accountId, userId, role, status == "Removed" ? "Suspended" : status, now));
            await ctx.SaveChangesAsync();
        }

        if (status == "Active") return;
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var update = new NpgsqlCommand(
            "UPDATE account.account_members SET status = @s WHERE account_id = @a AND user_id = @u", connection);
        update.Parameters.AddWithValue("s", status);
        update.Parameters.AddWithValue("a", accountId);
        update.Parameters.AddWithValue("u", userId);
        await update.ExecuteNonQueryAsync();
    }

    private static AccessGrant Grant(Guid accountId, Guid userId, AccountRole role, string status, DateTimeOffset now) => new(
        accountId: accountId, workspaceId: null, userId: userId, sourceContext: "Account",
        membershipStatus: status, roleCodes: [role.ToString()], permissionCodes: [],
        isAccountAdmin: role is AccountRole.Owner or AccountRole.Admin, isWorkspaceAdmin: false, grantedAt: now);

    private async Task<HttpResponseMessage> GetAsync(AppRoleTenant? who, string url)
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var client = factory.CreateClient();
        if (who is not null)
        {
            using var scope = factory.Services.CreateScope();
            var token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who.User);
            client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        }

        var response = await client.GetAsync(url);
        await response.Content.LoadIntoBufferAsync();
        return response;
    }

    private async Task<JsonElement> ListAsync(AppRoleTenant who, string url = "/api/v1/accounts")
    {
        var response = await GetAsync(who, url);
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    [Fact]
    public async Task APersonListsOnlyTheirOwnActiveMemberships_WithTheirRole_InNameOrder()
    {
        var page = await ListAsync(_a);

        var items = page.GetProperty("items").EnumerateArray().ToList();
        items.Select(i => i.GetProperty("id").GetGuid()).Should().Equal(_alphaOfA, _joinedByA, _zetaOfA);
        items.Select(i => i.GetProperty("myRole").GetString()).Should().Equal("Owner", "Member", "Owner");
        items.Should().OnlyContain(i => i.GetProperty("status").GetString() == "Active" && i.GetProperty("type").GetString() == "Team");
        page.GetProperty("nextCursor").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task AnotherTenantsAccountsAndARemovedMembership_NeverAppear()
    {
        var body = await (await GetAsync(_a, "/api/v1/accounts")).Content.ReadAsStringAsync();
        body.Should().NotContain(_aardvarkOfB.ToString()).And.NotContain(_removedFromA.ToString());

        var theirs = await ListAsync(_b);
        var ids = theirs.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).ToList();
        ids.Should().BeEquivalentTo([_aardvarkOfB, _joinedByA, _removedFromA]);
        ids.Should().NotContain([_alphaOfA, _zetaOfA]);
    }

    [Fact]
    public async Task ASuspendedAccount_IsListedWithItsStatus_SoTheClientShowsItUnavailable()
    {
        await using (var connection = new NpgsqlConnection(_fixture.OwnerConnectionString))
        {
            await connection.OpenAsync();
            await using var update = new NpgsqlCommand("UPDATE account.accounts SET status = 'Suspended' WHERE id = @a", connection);
            update.Parameters.AddWithValue("a", _zetaOfA);
            await update.ExecuteNonQueryAsync();
        }

        var items = (await ListAsync(_a)).GetProperty("items").EnumerateArray().ToList();
        items.Single(i => i.GetProperty("id").GetGuid() == _zetaOfA).GetProperty("status").GetString().Should().Be("Suspended");
    }

    [Fact]
    public async Task TheListIsBoundedAndPagedByACursor()
    {
        var first = await ListAsync(_a, "/api/v1/accounts?limit=2");
        first.GetProperty("items").GetArrayLength().Should().Be(2);
        var cursor = first.GetProperty("nextCursor").GetString();
        cursor.Should().Be("2");

        var second = await ListAsync(_a, $"/api/v1/accounts?limit=2&cursor={cursor}");
        second.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).Should().Equal(_zetaOfA);
        second.GetProperty("nextCursor").ValueKind.Should().Be(JsonValueKind.Null);

        (await GetAsync(_a, "/api/v1/accounts?limit=101")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task WithoutASignIn_TheListIsRefused()
    {
        (await GetAsync(null, "/api/v1/accounts")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
