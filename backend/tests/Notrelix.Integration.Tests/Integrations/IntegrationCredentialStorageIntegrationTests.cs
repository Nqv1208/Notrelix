using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;
using MassTransit;
using Notrelix.Application.Events.Integrations;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Domain.SharedKernel;
using Notrelix.Infrastructure.Messaging.Consumers.Integrations;
using Notrelix.Infrastructure.Security.Encryption;
using Notrelix.Infrastructure.Security.Secrets;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Integrations;

/// <summary>
/// Credential storage over real PostgreSQL and the production secret store (UC-INT-E03, UC-INT-E05): the token set is
/// sealed in the blob, no connection or version row carries it, a read returns it, and a disconnect retires every
/// blob through the real consumer, once and again.
/// </summary>
[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class IntegrationCredentialStorageIntegrationTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private const string AccessToken = "ya29.access-token-never-in-a-row";
    private const string RefreshToken = "1//refresh-token-never-in-a-row";

    private readonly PostgresTestContainer _db;
    private readonly SecretEncryptor _encryptor = new(new EphemeralDataProtectionProvider());

    public IntegrationCredentialStorageIntegrationTests(PostgresTestContainer db) => _db = db;

    public async Task InitializeAsync() => await new DatabaseReset(_db.OwnerConnectionString).ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private static FakeCurrentTenantContext SystemTenant()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        return tenant;
    }

    private static string TokenSet => System.Text.Json.JsonSerializer.Serialize(new { accessToken = AccessToken, refreshToken = RefreshToken });

    private DataProtectionIntegrationSecretStore StoreOn(Notrelix.Infrastructure.Data.ApplicationDbContext context) =>
        new(context, _encryptor, new FakeClock(Now));

    /// <summary>Stores a token set through the production store and records the connection and version that point at it.</summary>
    private async Task<(Guid AccountId, Guid WorkspaceId, Guid ConnectionId, string Reference)> SeedConnectedAsync()
    {
        var accountId = Guid.NewGuid();
        var workspaceId = Guid.NewGuid();
        var actor = Guid.NewGuid();
        await using var context = _db.CreateOwnerContext(SystemTenant());
        var reference = await StoreOn(context).StoreAsync(TokenSet, default);
        var connection = IntegrationConnection.Create(accountId, workspaceId, IntegrationProvider.Google, actor, Now, "provider-account-1");
        connection.RotateSecret("1", SecretRef.Create(reference), actor, Now);
        context.IntegrationConnections.Add(connection);
        context.IntegrationSecretVersions.Add(IntegrationSecretVersion.Create(connection.Id, "1", SecretRef.Create(reference), Now));
        await context.SaveChangesAsync();
        return (accountId, workspaceId, connection.Id, reference);
    }

    private static async Task<string> RowsAsJsonAsync(Notrelix.Infrastructure.Data.ApplicationDbContext context, Type entity)
    {
        var table = context.Model.FindEntityType(entity)!.GetSchemaQualifiedTableName()!;
        // The table name comes from the EF model, never from input.
#pragma warning disable EF1002
        var rows = await context.Database.SqlQueryRaw<string>($"select row_to_json(t)::text as \"Value\" from {table} t").ToListAsync();
#pragma warning restore EF1002
        return string.Join('\n', rows);
    }

    [Fact]
    public async Task TheTokenSet_IsSealedInTheBlob_AndNoStoredRowCarriesIt()
    {
        await SeedConnectedAsync();

        await using var owner = _db.CreateOwnerContext(SystemTenant());
        var stored = string.Join('\n',
            await RowsAsJsonAsync(owner, typeof(IntegrationConnection)),
            await RowsAsJsonAsync(owner, typeof(IntegrationSecretVersion)),
            await RowsAsJsonAsync(owner, typeof(Notrelix.Infrastructure.Data.Integrations.IntegrationSecretBlob)));

        stored.Should().NotBeNullOrEmpty();
        stored.Should().NotContain(AccessToken).And.NotContain(RefreshToken)
            .And.NotContain("accessToken").And.NotContain("refreshToken");
    }

    [Fact]
    public async Task TheConnectionKeepsOnlyTheOpaqueReference_AndTheStoreReadsTheTokensBack()
    {
        var (_, _, connectionId, reference) = await SeedConnectedAsync();

        await using var owner = _db.CreateOwnerContext(SystemTenant());
        var connection = await owner.IntegrationConnections.IgnoreQueryFilters().SingleAsync(c => c.Id == connectionId);
        var version = await owner.IntegrationSecretVersions.SingleAsync(v => v.ConnectionId == connectionId);
        version.Version.Should().Be(connection.CurrentSecretVersion);
        version.SecretReference.Value.Should().Be(reference, "the stored version row is the only pointer to the blob");
        Guid.TryParse(reference, out _).Should().BeTrue("the reference is the blob id, not derived from the secret");

        (await StoreOn(owner).ReadAsync(reference, default)).Should().Be(TokenSet);
        (await StoreOn(owner).ReadAsync("not-a-reference", default)).Should().BeNull();
        (await StoreOn(owner).ReadAsync(Guid.NewGuid().ToString(), default)).Should().BeNull();
    }

    [Fact]
    public async Task AFailedCommit_LeavesNoBlobAnyOneCanRead()
    {
        string reference;
        await using (var context = _db.CreateOwnerContext(SystemTenant()))
        {
            await using var transaction = await context.Database.BeginTransactionAsync();
            reference = await StoreOn(context).StoreAsync(TokenSet, default);
            await context.SaveChangesAsync();
            await transaction.RollbackAsync();
        }

        await using var reader = _db.CreateOwnerContext(SystemTenant());
        (await StoreOn(reader).ReadAsync(reference, default)).Should().BeNull();
        (await reader.IntegrationSecretBlobs.AnyAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task Disconnect_RetiresTheBlob_ThroughTheRealConsumer_AndAGainOfTheFactIsANoOp()
    {
        var (accountId, workspaceId, connectionId, reference) = await SeedConnectedAsync();
        var fact = new IntegrationConnectionRevokedIntegrationEvent(
            Guid.NewGuid(), accountId, workspaceId, connectionId, Guid.NewGuid(), Guid.NewGuid(), OccurredAt: Now);

        var revoker = new Mock<IIntegrationProviderGrantRevoker>();
        revoker.Setup(r => r.RevokeAsync(It.IsAny<IntegrationProvider>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Notrelix.Application.Features.Integrations.Public.Secrets.ProviderCleanupResult(
                Notrelix.Application.Features.Integrations.Public.Secrets.ProviderCleanupOutcome.Success));

        async Task ConsumeAsync()
        {
            var tenant = new FakeCurrentTenantContext();
            tenant.SetWorkspace(accountId, workspaceId, Guid.NewGuid());
            await using var context = _db.CreateOwnerContext(tenant);
            var consumer = new IntegrationConnectionRevokedConsumer(
                context, StoreOn(context), revoker.Object, new FakeClock(Now),
                NullLogger<IntegrationConnectionRevokedConsumer>.Instance);
            var consume = new Mock<ConsumeContext<IntegrationConnectionRevokedIntegrationEvent>>();
            consume.SetupGet(x => x.Message).Returns(fact);
            consume.SetupGet(x => x.CancellationToken).Returns(CancellationToken.None);
            await consumer.Consume(consume.Object);
        }

        await ConsumeAsync();
        await using (var probe = _db.CreateOwnerContext(SystemTenant()))
        {
            (await StoreOn(probe).ReadAsync(reference, default)).Should().BeNull("a retired secret is gone for every reader");
            var blob = await probe.IntegrationSecretBlobs.SingleAsync();
            blob.Revoked.Should().BeTrue();
            blob.RevokedAt.Should().NotBeNull();
        }

        var again = async () => await ConsumeAsync();
        await again.Should().NotThrowAsync("a duplicate revocation fact converges");
        revoker.Verify(
            r => r.RevokeAsync(It.IsAny<IntegrationProvider>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Once, "the provider grant is revoked once, however many times the fact arrives");
    }

    private sealed class FakeClock(DateTimeOffset now) : Notrelix.Application.Common.Time.IDateTimeProvider
    {
        public DateTimeOffset UtcNow => now;
    }
}
