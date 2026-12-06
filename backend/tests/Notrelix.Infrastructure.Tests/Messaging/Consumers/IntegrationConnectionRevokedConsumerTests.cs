using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text.Json;
using Notrelix.Application.Events.Integrations;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Public.Secrets;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Domain.Governance.Roles;
using Notrelix.Domain.SharedKernel;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Projections.Search;
using Notrelix.Infrastructure.Messaging.Consumers.Integrations;

namespace Notrelix.Infrastructure.Tests.Messaging.Consumers;

public sealed class IntegrationConnectionRevokedConsumerTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 21, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task SuccessOutcome_RevokesEveryDistinctSecretReference()
    {
        await using var db = CreateContext();
        var (message, reference) = SeedConnection(db);
        var store = new Mock<IIntegrationSecretStore>();
        store.Setup(s => s.RevokeAsync(reference, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ProviderCleanupResult(ProviderCleanupOutcome.Success));

        await new IntegrationConnectionRevokedConsumer(
                db,
                store.Object,
                new Mock<IIntegrationProviderGrantRevoker>().Object,
                new FixedClock(),
                NullLogger<IntegrationConnectionRevokedConsumer>.Instance)
            .Consume(CreateContext(message));

        store.Verify(s => s.RevokeAsync(reference, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(ProviderCleanupOutcome.Retryable, typeof(IntegrationSecretCleanupRetryableException))]
    [InlineData(ProviderCleanupOutcome.Unknown, typeof(IntegrationSecretCleanupUnknownException))]
    [InlineData(ProviderCleanupOutcome.Terminal, typeof(IntegrationSecretCleanupTerminalException))]
    public async Task NonSuccessOutcome_IsExplicitlyClassified(
        ProviderCleanupOutcome outcome,
        Type expectedException)
    {
        await using var db = CreateContext();
        var (message, reference) = SeedConnection(db);
        var store = new Mock<IIntegrationSecretStore>();
        store.Setup(s => s.RevokeAsync(reference, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ProviderCleanupResult(outcome, "test outcome"));

        var action = () => new IntegrationConnectionRevokedConsumer(
                db,
                store.Object,
                new Mock<IIntegrationProviderGrantRevoker>().Object,
                new FixedClock(),
                NullLogger<IntegrationConnectionRevokedConsumer>.Instance)
            .Consume(CreateContext(message));

        (await action.Should().ThrowAsync<Exception>())
            .Which.GetType().Should().Be(expectedException);
    }

    private const string Tokens = "{\"accessToken\":\"access-SECRET\",\"refreshToken\":\"refresh-SECRET\"}";

    private sealed class FixedClock : IDateTimeProvider
    {
        public DateTimeOffset UtcNow => Now;
    }

    /// <summary>A secret store that keeps the token set in memory and forgets it when it is revoked.</summary>
    private sealed class MemorySecretStore(string reference, string? payload) : IIntegrationSecretStore
    {
        private string? _payload = payload;
        public int Revokes { get; private set; }
        public Task<string> StoreAsync(string secret, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<string?> ReadAsync(string secretReference, CancellationToken cancellationToken)
            => Task.FromResult(secretReference == reference ? _payload : null);
        public Task<ProviderCleanupResult> RevokeAsync(string secretReference, CancellationToken cancellationToken)
        {
            Revokes++;
            _payload = null;
            return Task.FromResult(new ProviderCleanupResult(ProviderCleanupOutcome.Success));
        }
    }

    private static async Task ConsumeAsync(
        ApplicationDbContext db, IIntegrationSecretStore store, IIntegrationProviderGrantRevoker revoker,
        IntegrationConnectionRevokedIntegrationEvent message, int retryAttempt = 0)
    {
        var context = new Mock<ConsumeContext<IntegrationConnectionRevokedIntegrationEvent>>();
        context.SetupGet(c => c.Message).Returns(message);
        context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
        var retry = Mock.Of<ConsumeRetryContext>(r => r.RetryAttempt == retryAttempt);
        context.Setup(c => c.TryGetPayload(out retry)).Returns(true);
        await new IntegrationConnectionRevokedConsumer(
                db, store, revoker, new FixedClock(), NullLogger<IntegrationConnectionRevokedConsumer>.Instance)
            .Consume(context.Object);
    }

    private static Mock<IIntegrationProviderGrantRevoker> RevokerAnswering(ProviderCleanupOutcome outcome)
    {
        var revoker = new Mock<IIntegrationProviderGrantRevoker>();
        revoker.Setup(r => r.RevokeAsync(It.IsAny<IntegrationProvider>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ProviderCleanupResult(outcome, "provider answered"));
        return revoker;
    }

    [Fact]
    public async Task AGoogleDisconnect_RevokesTheGrantAtTheProvider_ThenDestroysTheSecret_AndRecordsIt()
    {
        await using var db = CreateContext();
        var (message, reference) = SeedConnection(db);
        var store = new MemorySecretStore(reference, Tokens);
        var revoker = RevokerAnswering(ProviderCleanupOutcome.Success);

        await ConsumeAsync(db, store, revoker.Object, message);

        revoker.Verify(r => r.RevokeAsync(IntegrationProvider.Google, "access-SECRET", "refresh-SECRET", It.IsAny<CancellationToken>()), Times.Once);
        store.Revokes.Should().Be(1);
        var row = db.EnterpriseAuditLogs.Should().ContainSingle().Which;
        row.Action.Should().Be(IntegrationGrantRevokePolicy.RevokedAction);
        row.ResourceId.Should().Be(message.ConnectionId);
        row.Outcome.Should().Be("Succeeded");
        row.MetadataJson.RootElement.GetRawText().Should().NotContain("SECRET");
    }

    [Fact]
    public async Task ASecondDelivery_OfTheSameFact_MakesNoSecondProviderCall()
    {
        await using var db = CreateContext();
        var (message, reference) = SeedConnection(db);
        var store = new MemorySecretStore(reference, Tokens);
        var revoker = RevokerAnswering(ProviderCleanupOutcome.Success);

        await ConsumeAsync(db, store, revoker.Object, message);
        await ConsumeAsync(db, store, revoker.Object, message);

        revoker.Verify(r => r.RevokeAsync(It.IsAny<IntegrationProvider>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ATransientProviderFailure_IsRedelivered_AndTheSecretIsKept()
    {
        await using var db = CreateContext();
        var (message, reference) = SeedConnection(db);
        var store = new MemorySecretStore(reference, Tokens);

        var action = () => ConsumeAsync(db, store, RevokerAnswering(ProviderCleanupOutcome.Retryable).Object, message);

        await action.Should().ThrowAsync<IntegrationProviderRevokeRetryableException>();
        store.Revokes.Should().Be(0, "the token is still needed for the next attempt");
        db.EnterpriseAuditLogs.Should().BeEmpty();
    }

    [Fact]
    public async Task WhenTheRedeliveryBudgetIsUsedUp_TheFailureIsRecorded_AndTheSecretIsStillDestroyed()
    {
        await using var db = CreateContext();
        var (message, reference) = SeedConnection(db);
        var store = new MemorySecretStore(reference, Tokens);

        await ConsumeAsync(
            db, store, RevokerAnswering(ProviderCleanupOutcome.Retryable).Object, message,
            retryAttempt: IntegrationGrantRevokePolicy.MaxRedeliveries);

        store.Revokes.Should().Be(1, "a provider outage never blocks the disconnect");
        var row = db.EnterpriseAuditLogs.Should().ContainSingle().Which;
        row.Action.Should().Be(IntegrationGrantRevokePolicy.RevokeFailedAction);
        row.Outcome.Should().Be("Failed");
        JsonSerializer.Serialize(row.MetadataJson).Should().NotContain("SECRET");
    }

    [Fact]
    public async Task ATerminalProviderRefusal_IsRecorded_WithoutRedelivery_AndTheSecretIsDestroyed()
    {
        await using var db = CreateContext();
        var (message, reference) = SeedConnection(db);
        var store = new MemorySecretStore(reference, Tokens);

        await ConsumeAsync(db, store, RevokerAnswering(ProviderCleanupOutcome.Terminal).Object, message);

        store.Revokes.Should().Be(1);
        db.EnterpriseAuditLogs.Should().ContainSingle().Which.Action.Should().Be(IntegrationGrantRevokePolicy.RevokeFailedAction);
    }

    [Fact]
    public async Task AWebhookConnection_HasNoProviderGrant_SoNoProviderCallIsMade()
    {
        await using var db = CreateContext();
        var (message, reference) = SeedConnection(db, IntegrationProvider.Webhook);
        var store = new MemorySecretStore(reference, "whsec_plain");
        var revoker = RevokerAnswering(ProviderCleanupOutcome.Success);

        await ConsumeAsync(db, store, revoker.Object, message);

        revoker.VerifyNoOtherCalls();
        store.Revokes.Should().Be(1);
    }

    private static (IntegrationConnectionRevokedIntegrationEvent Message, string Reference) SeedConnection(
        ApplicationDbContext db, IntegrationProvider provider = IntegrationProvider.Google)
    {
        var accountId = Guid.CreateVersion7();
        var workspaceId = Guid.CreateVersion7();
        var actorId = Guid.CreateVersion7();
        var connection = IntegrationConnection.Create(
            accountId,
            workspaceId,
            provider,
            actorId,
            Now);
        var reference = Guid.CreateVersion7().ToString();
        connection.RotateSecret("1", SecretRef.Create(reference), actorId, Now);
        db.IntegrationConnections.Add(connection);
        db.IntegrationSecretVersions.Add(
            IntegrationSecretVersion.Create(connection.Id, "1", SecretRef.Create(reference), Now));
        db.SaveChanges();

        return (
            new IntegrationConnectionRevokedIntegrationEvent(
                Guid.CreateVersion7(),
                accountId,
                workspaceId,
                connection.Id,
                Guid.CreateVersion7(),
                actorId,
                null,
                Now),
            reference);
    }

    private static ConsumeContext<IntegrationConnectionRevokedIntegrationEvent> CreateContext(
        IntegrationConnectionRevokedIntegrationEvent message)
    {
        var context = new Mock<ConsumeContext<IntegrationConnectionRevokedIntegrationEvent>>();
        context.SetupGet(c => c.Message).Returns(message);
        context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
        return context.Object;
    }

    private static ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"Notrelix-secret-cleanup-{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning))
            .Options;

        var tenant = new Notrelix.Testing.Application.Fakes.FakeCurrentTenantContext();
        tenant.SetSystem();
        return new TestApplicationDbContext(options, tenant);
    }

    private sealed class TestApplicationDbContext(DbContextOptions<ApplicationDbContext> options, Notrelix.Application.Common.Context.ICurrentTenantContext tenant)
        : ApplicationDbContext(options, tenant)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Entity<CustomRole>().Ignore(x => x.Permissions);
            modelBuilder.Entity<SearchDocumentRecord>().Ignore(x => x.SearchVector);
        }
    }
}
