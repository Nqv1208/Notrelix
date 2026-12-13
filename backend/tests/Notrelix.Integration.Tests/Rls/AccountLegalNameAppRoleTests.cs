using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.Accounts.Members;
using Notrelix.Domain.Identity.Users;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Authz;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The Account legal name on the application login through the production host (UC-ACC-C02): an Owner and an Admin set or
/// clear it with the version they read, a Member and another Account's Owner cannot, a stale version, a name over 200
/// characters and a closed Account change nothing, the same value is a no-op, and each change leaves one audit line.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class AccountLegalNameAppRoleTests : IAsyncLifetime
{
    private const string Url = "/api/v1/accounts/legal-name";
    private static readonly string Password = $"Pw-{Guid.NewGuid():N}-9";
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private readonly AppRoleTestContainer _fixture;
    private WebApplicationFactory<Program>? _factory;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private User _admin = null!;
    private User _member = null!;

    public AccountLegalNameAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    private WebApplicationFactory<Program> Factory => _factory ??= AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        string hash;
        using (var f = AppRoleHost.CreateFactory(_fixture, _fixture.OwnerConnectionString))
        using (var scope = f.Services.CreateScope())
            hash = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().HashPassword(Password);

        _a = await AppRoleTenants.SeedAsync(_fixture, "a-legalname@example.com", "Aaa", hash);
        _b = await AppRoleTenants.SeedAsync(_fixture, "b-legalname@example.com", "Bbb", hash);
        _admin = await AppRoleUsers.AddAsync(_fixture, "admin-legalname@example.com", "Adm", hash);
        _member = await AppRoleUsers.AddAsync(_fixture, "member-legalname@example.com", "Mem", hash);
        await AddMemberAsync(_a.AccountId, _a.User, AccountRole.Owner);
        await AddMemberAsync(_b.AccountId, _b.User, AccountRole.Owner);
        await AddMemberAsync(_a.AccountId, _admin, AccountRole.Admin);
        await AddMemberAsync(_a.AccountId, _member, AccountRole.Member);
    }

    public Task DisposeAsync()
    {
        _factory?.Dispose();
        return Task.CompletedTask;
    }

    private async Task AddMemberAsync(Guid accountId, User user, AccountRole role)
    {
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var ctx = _fixture.CreateOwnerContext(system);
        ctx.AccountMembers.Add(AccountMember.Create(accountId, user.Id, role, user.Id, Now));
        ctx.AccessGrants.Add(new AccessGrant(
            accountId: accountId, workspaceId: null, userId: user.Id, sourceContext: "Account",
            membershipStatus: "Active", roleCodes: [role.ToString()], permissionCodes: [],
            isAccountAdmin: role is AccountRole.Owner or AccountRole.Admin, isWorkspaceAdmin: false, grantedAt: Now));
        await ctx.SaveChangesAsync();
    }

    private async Task<T> OwnerScalarAsync<T>(string sql, params (string, object)[] p)
    {
        await using var c = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, c);
        foreach (var (n, v) in p) cmd.Parameters.AddWithValue(n, v);
        var value = await cmd.ExecuteScalarAsync();
        return value is null or DBNull ? default! : (T)Convert.ChangeType(value, typeof(T));
    }

    private async Task<HttpResponseMessage> SendAsync(User who, Guid accountId, HttpMethod method, string url, object? body = null)
    {
        string bearer;
        using (var scope = Factory.Services.CreateScope())
            bearer = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
        using var client = Factory.CreateClient();
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new("Bearer", bearer);
        request.Headers.Add("X-Account-Id", accountId.ToString("D"));
        if (body is not null) request.Content = JsonContent.Create(body);
        var response = await client.SendAsync(request);
        await response.Content.LoadIntoBufferAsync();
        return response;
    }

    private Task<long> VersionAsync() => OwnerScalarAsync<long>("SELECT version FROM account.accounts WHERE id = @a", ("a", _a.AccountId));

    private Task<string?> LegalNameAsync(Guid account) =>
        OwnerScalarAsync<string?>("SELECT legal_name FROM account.accounts WHERE id = @a", ("a", account));

    private Task<long> AuditLinesAsync() => OwnerScalarAsync<long>(
        "SELECT count(*) FROM account.account_admin_changes WHERE account_id = @a AND kind = 'AccountLegalNameChanged'", ("a", _a.AccountId));

    [Fact]
    public async Task AnOwnerAndAnAdmin_SetAndClearIt_AMemberAndAnotherAccountsOwnerCannot()
    {
        var version = await VersionAsync();

        (await SendAsync(_member, _a.AccountId, HttpMethod.Put, Url, new { legalName = "Nope", expectedVersion = version })).StatusCode
            .Should().Be(HttpStatusCode.Forbidden, "a Member cannot change it");
        (await SendAsync(_b.User, _a.AccountId, HttpMethod.Put, Url, new { legalName = "Nope", expectedVersion = version })).StatusCode
            .Should().NotBe(HttpStatusCode.NoContent, "another Account's Owner is answered like a stranger");
        (await LegalNameAsync(_a.AccountId)).Should().BeNull();

        (await SendAsync(_admin, _a.AccountId, HttpMethod.Put, Url, new { legalName = "  Acme Inc.  ", expectedVersion = version })).StatusCode
            .Should().Be(HttpStatusCode.NoContent);
        (await LegalNameAsync(_a.AccountId)).Should().Be("Acme Inc.");
        (await VersionAsync()).Should().Be(version + 1);
        (await LegalNameAsync(_b.AccountId)).Should().BeNull("another Account is untouched");

        var read = await SendAsync(_a.User, _a.AccountId, HttpMethod.Get, "/api/v1/accounts/current");
        JsonDocument.Parse(await read.Content.ReadAsStringAsync()).RootElement.GetProperty("legalName").GetString().Should().Be("Acme Inc.");

        (await SendAsync(_a.User, _a.AccountId, HttpMethod.Put, Url, new { legalName = "", expectedVersion = version + 1 })).StatusCode
            .Should().Be(HttpStatusCode.NoContent);
        (await LegalNameAsync(_a.AccountId)).Should().BeNull("a blank value clears it");
        (await AuditLinesAsync()).Should().Be(2);
    }

    [Fact]
    public async Task AStaleVersion_ATooLongName_TheSameValue_AndAClosedAccount_ChangeNothing()
    {
        var version = await VersionAsync();
        (await SendAsync(_a.User, _a.AccountId, HttpMethod.Put, Url, new { legalName = "Acme Inc.", expectedVersion = version })).StatusCode
            .Should().Be(HttpStatusCode.NoContent);
        var after = await VersionAsync();

        (await SendAsync(_a.User, _a.AccountId, HttpMethod.Put, Url, new { legalName = "Other", expectedVersion = version })).StatusCode
            .Should().Be(HttpStatusCode.PreconditionFailed, "a stale version changes nothing");
        (await SendAsync(_a.User, _a.AccountId, HttpMethod.Put, Url, new { legalName = new string('x', 201), expectedVersion = after })).StatusCode
            .Should().Be(HttpStatusCode.BadRequest);
        (await SendAsync(_a.User, _a.AccountId, HttpMethod.Put, Url, new { legalName = "Acme Inc.", expectedVersion = after })).StatusCode
            .Should().Be(HttpStatusCode.NoContent);
        (await VersionAsync()).Should().Be(after, "the same value is a no-op");
        (await LegalNameAsync(_a.AccountId)).Should().Be("Acme Inc.");
        (await AuditLinesAsync()).Should().Be(1);

        await using (var c = new NpgsqlConnection(_fixture.OwnerConnectionString))
        {
            await c.OpenAsync();
            await using var cmd = new NpgsqlCommand("UPDATE account.accounts SET status = 'Closed' WHERE id = @a", c);
            cmd.Parameters.AddWithValue("a", _a.AccountId);
            await cmd.ExecuteNonQueryAsync();
        }
        (await SendAsync(_a.User, _a.AccountId, HttpMethod.Put, Url, new { legalName = "Late", expectedVersion = await VersionAsync() })).StatusCode
            .Should().NotBe(HttpStatusCode.NoContent, "a closed Account is read-only");
        (await LegalNameAsync(_a.AccountId)).Should().Be("Acme Inc.");
    }
}
