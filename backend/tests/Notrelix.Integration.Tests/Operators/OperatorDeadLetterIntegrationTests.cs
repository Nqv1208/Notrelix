using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.API;
using Notrelix.Domain.Operators;
using Notrelix.Infrastructure.Data.Messaging;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Integration.Tests.Rls;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Operators;

/// <summary>
/// UC-PLT-H05 on the production-shaped database: the operator lists dead-lettered outbox messages (metadata only),
/// requeues one or discards one with a reason, every action is audited in the same transaction, and a row that is not
/// (or is no longer) a dead letter is out of reach. The operator login holds no table privilege on the outbox.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class OperatorDeadLetterIntegrationTests : IAsyncLifetime
{
    private const string OperatorEmail = "dl-ops@notrelix.test";
    private const string OperatorPassword = "Operator-Pass-12345";

    private readonly AppRoleTestContainer _fixture;
    private WebApplicationFactory<Program> _host = null!;
    private AppRoleTenant _tenant = null!;

    public OperatorDeadLetterIntegrationTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        // The api role only: the hosted outbox dispatcher would claim the seeded rows (no consumer is registered for
        // the test message names) and dead-letter or settle them while the test reads them.
        _host = AppRoleHost.CreateFactory(
            _fixture, _fixture.AppConnectionString, new Dictionary<string, string?> { ["Runtime:Roles"] = "api" });

        string hash;
        using (var scope = _host.Services.CreateScope())
            hash = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().HashPassword(OperatorPassword);

        await using (var owner = _fixture.CreateOwnerContext(new FakeCurrentTenantContext()))
        {
            owner.OperatorAccounts.Add(OperatorAccount.Create(OperatorEmail, "Ops", hash, DateTimeOffset.UtcNow));
            await owner.SaveChangesAsync();
        }

        _tenant = await AppRoleTenants.SeedAsync(_fixture, "dead-letter-tenant@example.com", "Dltenant", "hash");
    }

    public Task DisposeAsync()
    {
        _host.Dispose();
        return Task.CompletedTask;
    }

    private async Task<HttpClient> OperatorClientAsync()
    {
        using var signIn = _host.CreateClient();
        var response = await signIn.PostAsJsonAsync("/operator/v1/auth/sign-in", new { email = OperatorEmail, password = OperatorPassword });
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var token = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;
        var client = _host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return client;
    }

    private async Task<MessagingOutboxMessage> SeedAsync(string status, string name = "test.dead-letter.v1", string? streamKey = null, long? streamVersion = null)
    {
        var now = DateTimeOffset.UtcNow;
        var message = new MessagingOutboxMessage(
            Guid.NewGuid(), null, "test", name, 1, null, null, null, null, null, null, _tenant.AccountId, null,
            Guid.NewGuid().ToString(), null, null, JsonDocument.Parse("""{"secret":"tenant content"}"""), null, null, now);
        if (status == "DeadLetter") message.MarkDeadLetter("DispatchFailed", "boom, password=hunter2 was refused", now);
        if (status == "Retryable") message.MarkFailed("DispatchFailed", "boom", now);
        await using var owner = _fixture.CreateOwnerContext(new FakeCurrentTenantContext());
        owner.Set<MessagingOutboxMessage>().Add(message);
        await owner.SaveChangesAsync();
        if (streamKey is not null)
        {
            await using var c = new NpgsqlConnection(_fixture.OwnerConnectionString);
            await c.OpenAsync();
            await using var set = new NpgsqlCommand("UPDATE messaging.outbox_messages SET stream_key = @k, stream_version = @v WHERE id = @id", c);
            set.Parameters.AddWithValue("k", streamKey);
            set.Parameters.AddWithValue("v", streamVersion!.Value);
            set.Parameters.AddWithValue("id", message.Id);
            await set.ExecuteNonQueryAsync();
        }

        return message;
    }

    private async Task<string> ScalarAsync(string sql)
    {
        await using var c = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await c.OpenAsync();
        await using var command = new NpgsqlCommand(sql, c);
        return Convert.ToString(await command.ExecuteScalarAsync()) ?? "";
    }

    [Fact]
    public async Task The_list_holds_dead_letters_only_with_metadata_and_a_masked_error_and_never_a_payload()
    {
        var dead = await SeedAsync("DeadLetter");
        await SeedAsync("Pending");
        await SeedAsync("Retryable");
        using var op = await OperatorClientAsync();

        var response = await op.GetAsync("/operator/v1/outbox/dead-letters");

        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        var rows = JsonDocument.Parse(body).RootElement.EnumerateArray().ToList();
        rows.Should().ContainSingle("a Pending row and a Failed row still inside its retry budget are not dead letters");
        rows[0].GetProperty("id").GetGuid().Should().Be(dead.Id);
        rows[0].GetProperty("eventId").GetGuid().Should().Be(dead.EventId);
        rows[0].GetProperty("error").GetString().Should().Contain("[redacted]").And.NotContain("hunter2");
        body.Should().NotContain("tenant content", "the operator inspects metadata, never the payload");
    }

    [Fact]
    public async Task Requeue_gives_the_same_message_a_fresh_budget_and_audits_the_reason()
    {
        var dead = await SeedAsync("DeadLetter");
        using var op = await OperatorClientAsync();

        var response = await op.PostAsJsonAsync($"/operator/v1/outbox/dead-letters/{dead.Id}/requeue", new { reason = "consumer fixed in 1.4" });

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await ScalarAsync($"SELECT status || '|' || retry_count || '|' || event_id || '|' || coalesce(error_message, '-') FROM messaging.outbox_messages WHERE id = '{dead.Id}'"))
            .Should().Be($"Pending|0|{dead.EventId}|-", "the logical id is kept, so a consumer's dedup record still applies");
        (await ScalarAsync($"SELECT action || '|' || reason || '|' || target_kind FROM operators.operator_audit WHERE target_id = '{dead.Id}'"))
            .Should().Be("outbox.requeue|consumer fixed in 1.4|outbox-message");
        (await op.GetFromJsonAsync<JsonElement>("/operator/v1/outbox/dead-letters")).GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Discard_keeps_the_row_as_evidence_releases_the_stream_and_audits_the_reason()
    {
        var first = await SeedAsync("DeadLetter", streamKey: "dl-stream-1", streamVersion: 1);
        await SeedAsync("Pending", streamKey: "dl-stream-1", streamVersion: 2);
        using var op = await OperatorClientAsync();

        var response = await op.PostAsJsonAsync($"/operator/v1/outbox/dead-letters/{first.Id}/discard", new { reason = "obsolete message, nothing to deliver" });

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await ScalarAsync($"SELECT status || '|' || last_error_code || '|' || (processed_at IS NOT NULL) FROM messaging.outbox_messages WHERE id = '{first.Id}'"))
            .Should().Be("Processed|OperatorDiscarded|true");
        (await ScalarAsync("SELECT min(stream_version) FROM messaging.outbox_messages WHERE stream_key = 'dl-stream-1' AND status <> 'Processed'"))
            .Should().Be("2", "the stream head moves past the discarded version, so version 2 is claimable");
        (await ScalarAsync($"SELECT action || '|' || reason FROM operators.operator_audit WHERE target_id = '{first.Id}'"))
            .Should().Be("outbox.discard|obsolete message, nothing to deliver");
    }

    [Fact]
    public async Task A_reason_is_required_and_a_refused_action_changes_nothing_and_writes_no_audit_row()
    {
        var dead = await SeedAsync("DeadLetter");
        using var op = await OperatorClientAsync();

        var response = await op.PostAsJsonAsync($"/operator/v1/outbox/dead-letters/{dead.Id}/discard", new { reason = "  " });

        response.IsSuccessStatusCode.Should().BeFalse();
        (await ScalarAsync($"SELECT status FROM messaging.outbox_messages WHERE id = '{dead.Id}'")).Should().Be("Failed");
        (await ScalarAsync($"SELECT count(*) FROM operators.operator_audit WHERE target_id = '{dead.Id}'")).Should().Be("0");
    }

    [Fact]
    public async Task A_message_that_is_not_a_dead_letter_and_one_already_settled_answer_not_found()
    {
        var pending = await SeedAsync("Pending");
        var retryable = await SeedAsync("Retryable");
        var dead = await SeedAsync("DeadLetter");
        using var op = await OperatorClientAsync();

        foreach (var id in new[] { pending.Id, retryable.Id })
        {
            (await op.PostAsJsonAsync($"/operator/v1/outbox/dead-letters/{id}/requeue", new { reason = "try" })).StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await op.PostAsJsonAsync($"/operator/v1/outbox/dead-letters/{id}/discard", new { reason = "try" })).StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        (await op.PostAsJsonAsync($"/operator/v1/outbox/dead-letters/{dead.Id}/requeue", new { reason = "first" })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await op.PostAsJsonAsync($"/operator/v1/outbox/dead-letters/{dead.Id}/requeue", new { reason = "second" })).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ScalarAsync("SELECT count(*) FROM operators.operator_audit WHERE action LIKE 'outbox.%'")).Should().Be("1", "only the one change that happened is audited");
    }

    [Fact]
    public async Task No_token_and_a_tenant_token_are_refused_and_no_tenant_login_may_call_the_functions()
    {
        var dead = await SeedAsync("DeadLetter");
        using var anonymous = _host.CreateClient();
        (await anonymous.GetAsync("/operator/v1/outbox/dead-letters")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        using (var scope = _host.Services.CreateScope())
        {
            using var tenant = _host.CreateClient();
            tenant.DefaultRequestHeaders.Authorization = new("Bearer", scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(_tenant.User));
            (await tenant.PostAsJsonAsync($"/operator/v1/outbox/dead-letters/{dead.Id}/requeue", new { reason = "forged" })).StatusCode
                .Should().BeOneOf(HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden);
        }

        foreach (var role in new[] { "notrelix_app", "notrelix_auth", "notrelix_worker", "notrelix_support_readonly" })
        {
            (await ScalarAsync($"SELECT has_function_privilege('{role}', 'operators.settle_dead_letter(uuid,text,timestamptz)', 'EXECUTE') OR has_function_privilege('{role}', 'operators.dead_letters(integer,uuid)', 'EXECUTE')"))
                .Should().Be("False", role);
        }

        (await ScalarAsync($"SELECT status FROM messaging.outbox_messages WHERE id = '{dead.Id}'")).Should().Be("Failed");
    }
}
