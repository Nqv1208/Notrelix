using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Npgsql;
using Notrelix.Domain.Identity.Users;
using Notrelix.Integration.Tests.Containers;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// <c>POST /api/v1/accounts</c> over the real HTTP graph under the application role: a person with a confirmed email creates
/// an additional Account and is its only Owner; a retry under one Idempotency-Key leaves one Account; a slug already taken is
/// a conflict that adds no row (also when two creates race); the 11th owned Account and an unconfirmed email are refused.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class AccountCreateAppRoleTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;
    private User _a = null!;
    private User _b = null!;
    private User _unverified = null!;

    public AccountCreateAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleUsers.AddAsync(_fixture, "a-acccreate@example.com", "Aaa", "hash");
        _b = await AppRoleUsers.AddAsync(_fixture, "b-acccreate@example.com", "Bbb", "hash");
        _unverified = await AppRoleUsers.AddAsync(_fixture, "u-acccreate@example.com", "Uuu", "hash", confirmEmail: false);
    }

    public Task DisposeAsync()
    {
        _factory?.Dispose();
        return Task.CompletedTask;
    }

    private WebApplicationFactory<Program>? _factory;

    private WebApplicationFactory<Program> Factory => _factory ??= AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString);

    private async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(
        User who, HttpMethod method, string url, object? body = null, string? key = null, Guid? accountId = null)
    {
        var factory = Factory;
        string token;
        using (var scope = factory.Services.CreateScope())
            token = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(who);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        using var request = new HttpRequestMessage(method, url);
        if (key is not null) request.Headers.Add("Idempotency-Key", key);
        if (accountId is { } hinted) request.Headers.Add("X-Account-Id", hinted.ToString("D"));
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        if ((int)response.StatusCode >= 500) throw new InvalidOperationException($"{(int)response.StatusCode}: {text}");
        return (response.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone());
    }

    private Task<(HttpStatusCode Status, JsonElement Body)> CreateAsync(User who, string name, string? slug = null, string? key = null) =>
        SendAsync(who, HttpMethod.Post, "/api/v1/accounts", new { name, slug }, key ?? Guid.NewGuid().ToString());

    private async Task<long> CountAsync(string sql, params (string, object)[] parameters)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    [Fact]
    public async Task AVerifiedPerson_CreatesATeamAccount_AndIsItsOnlyOwner_WhoCanReadAndListIt()
    {
        var (status, body) = await CreateAsync(_a, "Acme Co", "acme-co");

        status.Should().Be(HttpStatusCode.Created, body.ToString());
        var id = body.GetProperty("id").GetGuid();
        body.GetProperty("slug").GetString().Should().Be("acme-co");
        body.GetProperty("type").GetString().Should().Be("Team");
        body.GetProperty("myRole").GetString().Should().Be("Owner");
        (await CountAsync("SELECT count(*) FROM account.account_members WHERE account_id = @a", ("a", id))).Should().Be(1);
        (await CountAsync("SELECT count(*) FROM account.account_members WHERE account_id = @a AND user_id = @u AND role = 'Owner' AND status = 'Active'",
            ("a", id), ("u", _a.Id))).Should().Be(1);
        (await CountAsync("SELECT count(*) FROM authz.access_grants WHERE account_id = @a AND user_id = @u AND is_account_admin AND membership_status = 'Active'",
            ("a", id), ("u", _a.Id))).Should().Be(1);

        var current = await SendAsync(_a, HttpMethod.Get, "/api/v1/accounts/current", accountId: id);
        current.Status.Should().Be(HttpStatusCode.OK, current.Body.ToString());
        current.Body.GetProperty("myRole").GetString().Should().Be("Owner");
        current.Body.GetProperty("people").GetInt32().Should().Be(1);

        var mine = await SendAsync(_a, HttpMethod.Get, "/api/v1/accounts");
        mine.Body.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).Should().Contain(id);
        var others = await SendAsync(_b, HttpMethod.Get, "/api/v1/accounts");
        others.Body.GetProperty("items").EnumerateArray().Should().BeEmpty("another person's new Account is not theirs to list");
    }

    [Fact]
    public async Task ARetryUnderOneIdempotencyKey_ReturnsTheFirstAccount_AndAddsNoSecondOne()
    {
        var first = await CreateAsync(_a, "Retry Co", "retry-co", key: "same-key");
        var second = await CreateAsync(_a, "Retry Co", "retry-co", key: "same-key");

        first.Status.Should().Be(HttpStatusCode.Created);
        second.Status.Should().Be(HttpStatusCode.Created, second.Body.ToString());
        second.Body.GetProperty("id").GetGuid().Should().Be(first.Body.GetProperty("id").GetGuid());
        (await CountAsync("SELECT count(*) FROM account.accounts WHERE slug = 'retry-co'")).Should().Be(1);

        // The key belongs to the person: another person under the same key gets their own Account, not the first one's.
        var other = await CreateAsync(_b, "Other Co", "other-key-co", key: "same-key");
        other.Status.Should().Be(HttpStatusCode.Created, other.Body.ToString());
        other.Body.GetProperty("id").GetGuid().Should().NotBe(first.Body.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task ASlugAlreadyTaken_IsAConflictOnTheSlugAlone_AndAddsNoRow()
    {
        (await CreateAsync(_a, "Acme", "acme")).Status.Should().Be(HttpStatusCode.Created);

        var (status, body) = await CreateAsync(_b, "Another Acme", "acme");

        status.Should().Be(HttpStatusCode.Conflict, body.ToString());
        body.GetRawText().Should().Contain("accounts.account.slug-taken").And.NotContain("Another Acme");
        (await CountAsync("SELECT count(*) FROM account.accounts WHERE slug = 'acme'")).Should().Be(1);
        (await CountAsync("SELECT count(*) FROM account.account_members WHERE user_id = @u", ("u", _b.Id))).Should().Be(0);
    }

    [Fact]
    public async Task TwoCreatesOfOneSlugAtOnce_LeaveExactlyOneAccount()
    {
        var results = await Task.WhenAll(CreateAsync(_a, "Race A", "race-co"), CreateAsync(_b, "Race B", "race-co"));

        results.Select(r => r.Status).Should().BeEquivalentTo([HttpStatusCode.Created, HttpStatusCode.Conflict]);
        (await CountAsync("SELECT count(*) FROM account.accounts WHERE slug = 'race-co'")).Should().Be(1);
    }

    [Fact]
    public async Task ASlugLeftOut_IsMadeFromTheName_AndATakenOneGetsATail()
    {
        var first = await CreateAsync(_a, "Công ty An Phát");
        var second = await CreateAsync(_b, "Công ty An Phát");

        first.Body.GetProperty("slug").GetString().Should().Be("cong-ty-an-phat");
        second.Body.GetProperty("slug").GetString().Should().MatchRegex("^cong-ty-an-phat-[0-9a-f]{6}$");
    }

    [Fact]
    public async Task ThePersonOwningTenAccounts_CannotCreateAnEleventh()
    {
        for (var n = 0; n < 10; n++)
            (await CreateAsync(_a, $"Own {n}", $"own-co-{n}")).Status.Should().Be(HttpStatusCode.Created);

        var (status, body) = await CreateAsync(_a, "Own 10", "own-co-10");

        status.Should().Be(HttpStatusCode.Conflict, body.ToString());
        body.GetRawText().Should().Contain("accounts.account.limit-reached");
        (await CountAsync("SELECT count(*) FROM account.accounts WHERE slug = 'own-co-10'")).Should().Be(0);
        (await CreateAsync(_b, "Other person", "other-co")).Status.Should().Be(HttpStatusCode.Created, "the limit is per person");
    }

    [Fact]
    public async Task AnUnconfirmedEmail_IsRefused_AndLeavesNoAccount()
    {
        var (status, _) = await CreateAsync(_unverified, "Nope Co", "nope-co");

        status.Should().Be(HttpStatusCode.Forbidden);
        (await CountAsync("SELECT count(*) FROM account.accounts WHERE slug = 'nope-co'")).Should().Be(0);
    }

    [Fact]
    public async Task InvalidInput_IsRefusedWithoutARow_AndNoSignInIsRefused()
    {
        (await CreateAsync(_a, "", "ok-slug")).Status.Should().Be(HttpStatusCode.BadRequest);
        (await CreateAsync(_a, "Name", "Not A Slug")).Status.Should().Be(HttpStatusCode.BadRequest);
        (await CreateAsync(_a, "Name", "ab")).Status.Should().Be(HttpStatusCode.BadRequest);
        (await CountAsync("SELECT count(*) FROM account.accounts WHERE created_by = @u", ("u", _a.Id))).Should().Be(0);

        using var client = Factory.CreateClient();
        using var anonymous = await client.PostAsJsonAsync("/api/v1/accounts", new { name = "x", slug = "xxx" });
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
