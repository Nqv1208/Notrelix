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
/// Switching the Account a person acts in, over the real HTTP graph under the application role. The server keeps
/// no "current Account": the client names it in <c>X-Account-Id</c> and every request is authorized by membership,
/// so a person acts only in an Account they hold an active membership in. An Account of another tenant, one they
/// were removed from and one that does not exist are refused alike, and the sign-in bootstrap never follows the header.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class AccountSwitchAppRoleTests : IAsyncLifetime
{
    private const string AccountHeader = "X-Account-Id";

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private Guid _alphaOfA;
    private Guid _zetaOfA;
    private Guid _joinedByA;
    private Guid _removedFromA;
    private Guid _aardvarkOfB;

    public AccountSwitchAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "a-accswitch@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "b-accswitch@example.com", "Bbb", "hash");

        _zetaOfA = await AddAccountAsync("Zeta Co", _a.User.Id, AccountRole.Owner);
        _alphaOfA = await AddAccountAsync("Alpha Co", _a.User.Id, AccountRole.Owner);
        _aardvarkOfB = await AddAccountAsync("Aardvark Co", _b.User.Id, AccountRole.Owner);
        // A joins one Account of B as a plain Member, and was removed from another.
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

    /// <summary>A request as <paramref name="who"/>, acting in the Account named in <c>X-Account-Id</c> when one is given.</summary>
    private async Task<HttpResponseMessage> GetAsync(AppRoleTenant who, string url, Guid? actingIn)
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);
        using var client = factory.CreateClient();
        using (var scope = factory.Services.CreateScope())
        {
            var token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who.User);
            client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        }

        if (actingIn is { } account) client.DefaultRequestHeaders.Add(AccountHeader, account.ToString());
        var response = await client.GetAsync(url);
        await response.Content.LoadIntoBufferAsync();
        return response;
    }

    private async Task<JsonElement> CurrentAsync(Guid actingIn)
    {
        var response = await GetAsync(_a, "/api/v1/accounts/current", actingIn);
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    private static async Task<Dictionary<string, string>> WithoutPerRequestFieldsAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.EnumerateObject()
            .Where(p => p.Name is not ("instance" or "traceId" or "correlationId"))
            .ToDictionary(p => p.Name, p => p.Value.GetRawText());
    }

    [Fact]
    public async Task APersonActsInAnyAccountTheyAreAnActiveMemberOf_AndSeesTheirRoleThere()
    {
        var alpha = await CurrentAsync(_alphaOfA);
        var zeta = await CurrentAsync(_zetaOfA);
        var joined = await CurrentAsync(_joinedByA);

        alpha.GetProperty("id").GetGuid().Should().Be(_alphaOfA);
        alpha.GetProperty("myRole").GetString().Should().Be("Owner");
        zeta.GetProperty("id").GetGuid().Should().Be(_zetaOfA);
        joined.GetProperty("id").GetGuid().Should().Be(_joinedByA);
        joined.GetProperty("myRole").GetString().Should().Be("Member", "the role held in the other tenant's Account, not Owner");
    }

    [Fact]
    public async Task AnAccountOfAnotherTenant_OneTheyWereRemovedFrom_AndAnUnknownId_AreRefusedAlike()
    {
        var ofAnotherTenant = await GetAsync(_a, "/api/v1/accounts/current", _aardvarkOfB);
        var removed = await GetAsync(_a, "/api/v1/accounts/current", _removedFromA);
        var unknown = await GetAsync(_a, "/api/v1/accounts/current", Guid.NewGuid());

        ofAnotherTenant.StatusCode.Should().NotBe(HttpStatusCode.OK, await ofAnotherTenant.Content.ReadAsStringAsync());
        ((int)ofAnotherTenant.StatusCode).Should().BeInRange(400, 404);
        removed.StatusCode.Should().Be(ofAnotherTenant.StatusCode);
        unknown.StatusCode.Should().Be(ofAnotherTenant.StatusCode);

        // Only the echoed path and per-request trace ids may differ: an Account that exists, one they left and one
        // that does not exist read the same, so nothing tells them apart.
        var existing = await WithoutPerRequestFieldsAsync(ofAnotherTenant);
        existing.Should().NotBeEmpty();
        existing.Should().BeEquivalentTo(await WithoutPerRequestFieldsAsync(unknown));
        existing.Should().BeEquivalentTo(await WithoutPerRequestFieldsAsync(removed));
    }

    [Fact]
    public async Task TheSignInBootstrap_IgnoresTheNamedAccount_SoItStaysTheSameOnEveryCall()
    {
        // The default is the owned Account with the first name; naming another one must not move it.
        foreach (var named in new Guid?[] { null, _zetaOfA, _joinedByA, _aardvarkOfB, Guid.NewGuid() })
        {
            var response = await GetAsync(_a, "/api/v1/auth/bootstrap", named);
            var body = await response.Content.ReadAsStringAsync();
            response.StatusCode.Should().Be(HttpStatusCode.OK, body);
            JsonDocument.Parse(body).RootElement.GetProperty("accountId").GetGuid()
                .Should().Be(_alphaOfA, $"the bootstrap does not follow X-Account-Id ({named})");
        }
    }
}
