using Microsoft.Extensions.DependencyInjection;
using Notrelix.Application.EventMappers.Chat;
using Notrelix.Domain.Chat.Calls;
using Notrelix.Domain.Chat.Spaces;
using Notrelix.Infrastructure.Data.Interceptors;
using Notrelix.Infrastructure.Data.Messaging;
using Notrelix.Infrastructure.Events;
using Notrelix.Infrastructure.Messaging;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using Npgsql;
using Space = Notrelix.Domain.Chat.Spaces.Space;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// Ordered delivery on the real database roles. The cursor and parked-event store works under the worker login and is closed
/// to the application login; the stream sequence is reachable only through <c>ops.next_stream_versions</c>, which gives a
/// workspace member contiguous versions, refuses anyone else and any foreign stream, and holds its counter row until the
/// producing transaction ends.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class OrderedDeliveryRealRoleTests : IAsyncLifetime
{
    private const string Consumer = "notrelix-chat-call-participant-permission-changed-v1";
    private static readonly string[] Tables = ["messaging.stream_sequences", "messaging.consumer_stream_cursors", "messaging.parked_events"];

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;

    public OrderedDeliveryRealRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "ordered-a@example.com", "Orda", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "ordered-b@example.com", "Ordb", "hash");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static string NewStream() => $"Call:{Guid.NewGuid():N}";

    private async Task<NpgsqlConnection> OpenAsync(string connectionString)
    {
        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        return connection;
    }

    private static async Task<string> ScalarAsync(NpgsqlConnection c, NpgsqlTransaction? tx, string sql, params (string, object)[] p)
    {
        await using var command = new NpgsqlCommand(sql, c, tx);
        foreach (var (name, value) in p) command.Parameters.AddWithValue(name, value);
        return Convert.ToString(await command.ExecuteScalarAsync()) ?? "";
    }

    private async Task<string> OwnerScalarAsync(string sql, params (string, object)[] p)
    {
        await using var c = await OpenAsync(_fixture.OwnerConnectionString);
        return await ScalarAsync(c, null, sql, p);
    }

    /// <summary>An application transaction as one person, in the shape the request data session gives it.</summary>
    private async Task<(NpgsqlConnection Connection, NpgsqlTransaction Transaction)> BeginAppAsync(Guid userId)
    {
        var connection = await OpenAsync(_fixture.AppConnectionString);
        var transaction = await connection.BeginTransactionAsync();
        await ScalarAsync(connection, transaction,
            "SELECT set_config('app.current_user_id', @u, true), set_config('app.request_scope', 'app', true)", ("u", userId.ToString()));
        return (connection, transaction);
    }

    private static Task<string> ReserveAsync(NpgsqlConnection c, NpgsqlTransaction tx, string stream, AppRoleTenant tenant, int count) =>
        ScalarAsync(c, tx, "SELECT ops.next_stream_versions(@s, @a, @w, @n)",
            ("s", stream), ("a", tenant.AccountId), ("w", tenant.WorkspaceId), ("n", count));

    private static ParkedEventRecord Parked(string stream, long version) => new(
        Consumer, stream, version, Guid.NewGuid(), "chat.call.participant-permission-changed", 1, null, "{\"canPublish\":true}");

    // ------------------------------------------------------------------ store under the worker login

    [Fact]
    public async Task WorkerLogin_KeepsTheCursor_NeverBackwards_AndParksOnceAndReleases()
    {
        var stream = NewStream();
        var now = DateTimeOffset.UtcNow;
        await using var context = _fixture.CreateWorkerContext();
        var store = new PostgresOrderedStreamStore(context);

        (await store.GetCursorAsync(Consumer, stream, default)).Should().Be(0);
        await store.AdvanceAsync(Consumer, stream, 3, now, default);
        await store.AdvanceAsync(Consumer, stream, 2, now, default);
        (await store.GetCursorAsync(Consumer, stream, default)).Should().Be(3, "a stale advance never moves the cursor back");
        (await store.GetCursorAsync(Consumer, NewStream(), default)).Should().Be(0, "cursors are per stream");

        (await store.ParkAsync(Parked(stream, 5), 10, now, default)).Should().Be(ParkOutcome.Parked);
        (await store.ParkAsync(Parked(stream, 5), 10, now, default)).Should().Be(ParkOutcome.AlreadyParked);
        var found = await store.FindParkedAsync(Consumer, stream, 5, default);
        found.Should().NotBeNull();
        found!.PayloadJson.Should().Contain("canPublish");
        (await store.FindParkedAsync(Consumer, stream, 6, default)).Should().BeNull();

        await store.DeleteParkedAsync(Consumer, stream, 5, default);
        (await store.FindParkedAsync(Consumer, stream, 5, default)).Should().BeNull();
    }

    [Fact]
    public async Task WorkerLogin_DeadLettersBeyondTheCap_AndAfterTheGapTimeout_WithAReason()
    {
        var stream = NewStream();
        var now = DateTimeOffset.UtcNow;
        await using var context = _fixture.CreateWorkerContext();
        var store = new PostgresOrderedStreamStore(context);

        (await store.ParkAsync(Parked(stream, 5), 2, now.AddMinutes(-10), default)).Should().Be(ParkOutcome.Parked);
        (await store.ParkAsync(Parked(stream, 6), 2, now, default)).Should().Be(ParkOutcome.Parked);
        (await store.ParkAsync(Parked(stream, 7), 2, now, default)).Should().Be(ParkOutcome.CapExceeded);
        (await store.FindParkedAsync(Consumer, stream, 7, default)).Should().BeNull("a dead letter is not released");
        (await OwnerScalarAsync("SELECT dead_letter_reason FROM messaging.parked_events WHERE stream_key = @s AND stream_version = 7", ("s", stream)))
            .Should().Be("ParkedCapExceeded");

        var swept = await store.DeadLetterExpiredAsync(now.AddMinutes(-5), now, default);

        swept.Should().Be(1, "only the event parked ten minutes ago is past a five minute timeout");
        (await store.FindParkedAsync(Consumer, stream, 5, default)).Should().BeNull();
        (await store.FindParkedAsync(Consumer, stream, 6, default)).Should().NotBeNull("the recent event keeps waiting");
        (await OwnerScalarAsync("SELECT status || '/' || dead_letter_reason FROM messaging.parked_events WHERE stream_key = @s AND stream_version = 5", ("s", stream)))
            .Should().Be("DeadLetter/GapTimeout");
    }

    // ------------------------------------------------------------------ the application login

    [Theory]
    [InlineData("messaging.stream_sequences")]
    [InlineData("messaging.consumer_stream_cursors")]
    [InlineData("messaging.parked_events")]
    public async Task ApplicationLogin_ReadsAndWritesNoOrderedDeliveryTable_Directly(string table)
    {
        var stream = NewStream();
        await using (var worker = _fixture.CreateWorkerContext())
        {
            var store = new PostgresOrderedStreamStore(worker);
            await store.AdvanceAsync(Consumer, stream, 1, DateTimeOffset.UtcNow, default);
            await store.ParkAsync(Parked(stream, 3), 10, DateTimeOffset.UtcNow, default);
        }

        await OwnerScalarAsync(
            "INSERT INTO messaging.stream_sequences (stream_key, account_id, workspace_id, last_version, updated_at) VALUES (@s, @a, @w, 1, now())",
            ("s", stream), ("a", _a.AccountId), ("w", _a.WorkspaceId));

        (await OwnerScalarAsync($"SELECT count(*) FROM {table} WHERE stream_key = @s", ("s", stream)))
            .Should().Be("1", "the row exists for the owner, so 'sees nothing' below is a policy, not an empty table");

        var (c, tx) = await BeginAppAsync(_a.User.Id);
        await using var _c = c;
        await using var _t = tx;
        (await ScalarAsync(c, tx, $"SELECT count(*) FROM {table}")).Should().Be("0", "no policy of the application login admits the table");

        var insert = table switch
        {
            "messaging.stream_sequences" => "INSERT INTO messaging.stream_sequences (stream_key, account_id, workspace_id, last_version, updated_at) VALUES ('x', @a, @w, 1, now())",
            "messaging.consumer_stream_cursors" => "INSERT INTO messaging.consumer_stream_cursors (consumer_name, stream_key, last_version, updated_at) VALUES ('x', 'x', 1, now())",
            _ => "INSERT INTO messaging.parked_events (consumer_name, stream_key, stream_version, event_id, message_name, schema_version, payload_json, status, parked_at) VALUES ('x', 'x', 1, gen_random_uuid(), 'x', 1, '{}', 'Parked', now())",
        };
        var act = () => ScalarAsync(c, tx, insert, ("a", _a.AccountId), ("w", _a.WorkspaceId));
        (await act.Should().ThrowAsync<PostgresException>()).Which.MessageText.Should().Contain("row-level security");
    }

    // ------------------------------------------------------------------ ops.next_stream_versions

    [Fact]
    public async Task AWorkspaceMember_GetsContiguousVersions_PerStream()
    {
        var stream = NewStream();
        var (c, tx) = await BeginAppAsync(_a.User.Id);
        await using var _c = c;
        await using var _t = tx;

        (await ReserveAsync(c, tx, stream, _a, 2)).Should().Be("2", "two versions reserved: 1 and 2");
        (await ReserveAsync(c, tx, stream, _a, 1)).Should().Be("3");
        (await ReserveAsync(c, tx, NewStream(), _a, 1)).Should().Be("1", "every stream counts from 1");
    }

    [Fact]
    public async Task ANonMember_IsRefused_AndSoIsAForeignStream()
    {
        var stream = NewStream();
        var (own, ownTx) = await BeginAppAsync(_a.User.Id);
        await using (own)
        await using (ownTx)
        {
            await ReserveAsync(own, ownTx, stream, _a, 1);
            await ownTx.CommitAsync();
        }

        var (c, tx) = await BeginAppAsync(_b.User.Id);
        await using var _c = c;
        await using var _t = tx;

        var notMember = () => ReserveAsync(c, tx, NewStream(), _a, 1);
        (await notMember.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be("42501");
    }

    [Fact]
    public async Task AStreamBelongsToOneWorkspace_AnotherWorkspaceMemberCannotBumpIt()
    {
        var stream = NewStream();
        var (own, ownTx) = await BeginAppAsync(_a.User.Id);
        await using (own)
        await using (ownTx)
        {
            await ReserveAsync(own, ownTx, stream, _a, 1);
            await ownTx.CommitAsync();
        }

        var (c, tx) = await BeginAppAsync(_b.User.Id);
        await using var _c = c;
        await using var _t = tx;

        var foreign = () => ReserveAsync(c, tx, stream, _b, 1);
        (await foreign.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be("42501");
        (await OwnerScalarAsync("SELECT last_version FROM messaging.stream_sequences WHERE stream_key = @s", ("s", stream))).Should().Be("1");
    }

    [Fact]
    public async Task ARolledBackReservation_ReturnsItsVersions_AndAConcurrentWriterWaitsForTheCommit()
    {
        var stream = NewStream();
        var (first, firstTx) = await BeginAppAsync(_a.User.Id);
        await using var _first = first;
        await using var _firstTx = firstTx;
        (await ReserveAsync(first, firstTx, stream, _a, 1)).Should().Be("1");

        var (second, secondTx) = await BeginAppAsync(_a.User.Id);
        await using var _second = second;
        await using var _secondTx = secondTx;
        var waiting = ReserveAsync(second, secondTx, stream, _a, 1);
        await Task.Delay(500);
        waiting.IsCompleted.Should().BeFalse("the counter row is locked until the first transaction ends");

        await firstTx.RollbackAsync();

        (await waiting).Should().Be("1", "the rolled-back reservation returned version 1, so the stream has no gap");
    }

    [Fact]
    public async Task TheWorkerLogin_ReservesVersions_ForAnyWorkspace()
    {
        var stream = NewStream();
        await using var worker = await OpenAsync(_fixture.WorkerConnectionString);
        await using var tx = await worker.BeginTransactionAsync();
        await ScalarAsync(worker, tx, "SELECT set_config('app.request_scope', 'worker', true)");

        (await ReserveAsync(worker, tx, stream, _a, 3)).Should().Be("3");
    }

    // ------------------------------------------------------------------ the producing side, end to end on the real roles

    [Fact]
    public async Task TheOutboxInterceptor_GivesAnOrderedEvent_TheNextStreamVersion_ForItsAggregate()
    {
        var now = new DateTimeOffset(2026, 12, 13, 9, 0, 0, TimeSpan.Zero);
        var member = Guid.NewGuid();
        var channel = Space.CreateChannel(_a.AccountId, _a.WorkspaceId, SpaceKind.ChannelPublic, "ordered", null, null, 1, _a.User.Id, now);
        channel.AddMember(member, MembershipRole.Member, now);
        var call = Call.Start(_a.AccountId, _a.WorkspaceId, channel.Id, SpaceKind.ChannelPublic, _a.User.Id, CallKind.Voice, "room-ordered", "ap-southeast-1", now);
        call.Join(member, now);
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using (var seed = _fixture.CreateOwnerContext(system))
        {
            seed.ChatSpaces.Add(channel);
            seed.ChatCalls.Add(call);
            await seed.SaveChangesAsync();
        }

        var mappers = new ServiceCollection();
        foreach (var type in typeof(ChatCallEventMapper).Assembly.GetTypes().Where(t =>
                     t is { IsClass: true, IsAbstract: false } && typeof(IIntegrationEventMapper).IsAssignableFrom(t)
                     && t.Namespace == typeof(ChatCallEventMapper).Namespace && t != typeof(CompositeIntegrationEventMapper)))
            mappers.AddScoped(typeof(IIntegrationEventMapper), type);
        var interceptor = new DomainEventInterceptor(
            new FixedClock(now), new EventTypeRegistry(), ClassificationPolicy.CreateBuilder().Build(),
            DeliveryPolicy.CreateBuilder().Build(), new CompositeIntegrationEventMapper(mappers.BuildServiceProvider()),
            new IntegrationEventCollector());

        await using var context = PostgresTestContainer.CreateContextFor(_fixture.WorkerConnectionString, system, [interceptor]);
        await context.Database.OpenConnectionAsync();
        await context.Database.ExecuteSqlRawAsync("SELECT set_config('app.request_scope', 'worker', false)");
        var tracked = await context.ChatCalls.Include(c => c.Participants).SingleAsync(c => c.Id == call.Id);

        tracked.ChangePublishPermission(member, false, now);
        tracked.ChangePublishPermission(member, true, now);
        await context.SaveChangesAsync();
        tracked.ChangePublishPermission(member, false, now);
        await context.SaveChangesAsync();

        var key = $"Call:{call.Id:N}";
        (await OwnerScalarAsync(
            "SELECT string_agg(stream_version::text, ',' ORDER BY stream_version) FROM messaging.outbox_messages WHERE message_name = 'chat.call.participant-permission-changed' AND stream_key = @k",
            ("k", key))).Should().Be("1,2,3", "one stream per call, contiguous across saves");
        (await OwnerScalarAsync(
            "SELECT count(*) FROM messaging.outbox_messages WHERE stream_key = @k AND aggregate_id = @id AND aggregate_type = 'Call'",
            ("k", key), ("id", call.Id))).Should().Be("3");
        (await OwnerScalarAsync("SELECT last_version FROM messaging.stream_sequences WHERE stream_key = @k", ("k", key))).Should().Be("3");
    }

    private sealed class FixedClock(DateTimeOffset now) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow => now;
    }
}
