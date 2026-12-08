using System.Net;
using System.Net.Http.Headers;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Events.Integrations;
using Notrelix.Application.Features.Accounts.Public.Status;
using Notrelix.Application.Features.Integrations.Execution;
using Notrelix.Application.Features.Integrations.Public.Secrets;
using Notrelix.Domain.Governance.Roles;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Domain.Integrations.Webhooks;
using Notrelix.Domain.SharedKernel;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Projections.Search;
using Notrelix.Infrastructure.Integrations.Connections;
using Notrelix.Infrastructure.Messaging.Consumers.Integrations;

namespace Notrelix.Infrastructure.Tests.Messaging.Consumers;

/// <summary>
/// The send-time recheck of a queued webhook delivery: a Paused, Revoked, missing or suspended-account connection, or a
/// connector who has left, never gets a request, and the delivery log says why. A test delivery still reaches a Paused one.
/// </summary>
public sealed class IntegrationWebhookDispatchRequestedConsumerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);
    private const string Reference = "ref-1";

    private sealed class Harness
    {
        public required ApplicationDbContext Db { get; init; }
        public required IntegrationConnection Connection { get; init; }
        public int Sent { get; set; }
        public AccountStatusFact Account { get; set; } = AccountStatusFact.Active;
        public Result<IntegrationPrincipal>? Principal { get; set; }
        public Guid AccountId => Connection.AccountId;
    }

    private static Harness Seed(Action<IntegrationConnection>? shape = null)
    {
        var db = CreateContext();
        var accountId = Guid.CreateVersion7();
        var workspaceId = Guid.CreateVersion7();
        var actor = Guid.CreateVersion7();
        var connection = IntegrationConnection.Create(
            accountId, workspaceId, IntegrationProvider.Webhook, actor, Now, targetUrl: "https://hooks.example.test/in");
        connection.RotateSecret("1", SecretRef.Create(Reference), actor, Now);
        shape?.Invoke(connection);
        db.IntegrationConnections.Add(connection);
        db.IntegrationSecretVersions.Add(IntegrationSecretVersion.Create(connection.Id, "1", SecretRef.Create(Reference), Now));
        db.SaveChanges();
        return new Harness { Db = db, Connection = connection };
    }

    private static async Task<OutboundDeliveryLogEntry> Run(
        Harness h, string type = IntegrationWebhookDispatchRequestedV1.ItemCreatedType, Guid? connectionId = null,
        HttpStatusCode answer = HttpStatusCode.OK, int? retryAfterSeconds = null, Guid? deliveryId = null)
    {
        var message = new IntegrationWebhookDispatchRequestedV1(
            Guid.CreateVersion7(), deliveryId ?? Guid.CreateVersion7(), connectionId ?? h.Connection.Id, type,
            h.AccountId, h.Connection.WorkspaceId, Now, Guid.CreateVersion7(), PayloadJson: "{\"item\":\"a\"}");
        var principal = new Mock<IIntegrationExecutionPrincipal>();
        principal.Setup(p => p.ResolveAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(h.Principal ?? Result<IntegrationPrincipal>.Success(
                new IntegrationPrincipal(h.AccountId, h.Connection.WorkspaceId, h.Connection.Id, Guid.CreateVersion7())));
        var accounts = new Mock<IAccountStatusFacts>();
        accounts.Setup(a => a.GetAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(h.Account);
        var secrets = new Mock<IIntegrationSecretStore>();
        secrets.Setup(s => s.ReadAsync(Reference, It.IsAny<CancellationToken>())).ReturnsAsync("whsec_test");

        var consumer = new IntegrationWebhookDispatchRequestedConsumer(
            h.Db,
            secrets.Object,
            new OutboundWebhookSender(new Factory(new Handler(() =>
            {
                h.Sent++;
                var response = new HttpResponseMessage(answer);
                if (retryAfterSeconds is { } seconds) response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(seconds));
                return response;
            }))),
            new FixedClock(),
            accounts.Object,
            principal.Object,
            NullLogger<IntegrationWebhookDispatchRequestedConsumer>.Instance);

        var context = new Mock<ConsumeContext<IntegrationWebhookDispatchRequestedV1>>();
        context.SetupGet(c => c.Message).Returns(message);
        context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
        var retry = Mock.Of<ConsumeRetryContext>(r => r.RetryAttempt == 0);
        context.Setup(c => c.TryGetPayload(out retry)).Returns(true);
        await consumer.Consume(context.Object);

        return await h.Db.OutboundDeliveryLog.SingleAsync(d => d.Id == message.DeliveryId);
    }

    [Fact]
    public async Task APausedConnection_GetsNoRequest_AndTheLogSaysItWasPaused()
    {
        var h = Seed(c => c.Pause(Guid.CreateVersion7(), Now));

        var log = await Run(h);

        h.Sent.Should().Be(0);
        log.Status.Should().Be(OutboundDeliveryStatus.Skipped);
        log.SkipReason.Should().Be(OutboundDeliverySkipReason.ConnectionPaused);
    }

    [Fact]
    public async Task ADisconnectedConnection_GetsNoRequest_AndTheLogSaysItWasRevoked()
    {
        var h = Seed(c => c.Disconnect(Guid.CreateVersion7(), Now));

        var log = await Run(h);

        h.Sent.Should().Be(0);
        log.Status.Should().Be(OutboundDeliveryStatus.Skipped);
        log.SkipReason.Should().Be(OutboundDeliverySkipReason.ConnectionRevoked);
    }

    [Theory]
    [InlineData("webhook", 2)]
    [InlineData("webhook", 0)]
    [InlineData("slack", 1)]
    [InlineData(null, 1)]
    public async Task AConfigurationThisBuildDoesNotKnow_IsNotUsed_AndTheLogSaysSo(string? kind, int version)
    {
        var h = Seed();
        var entry = h.Db.Entry(h.Connection);
        entry.Property(nameof(IntegrationConnection.ConfigurationKind)).CurrentValue = kind;
        entry.Property(nameof(IntegrationConnection.ConfigurationVersion)).CurrentValue = version;
        h.Db.SaveChanges();

        var log = await Run(h);

        h.Sent.Should().Be(0, "an unknown discriminator or version fails closed");
        log.Status.Should().Be(OutboundDeliveryStatus.Skipped);
        log.SkipReason.Should().Be(OutboundDeliverySkipReason.ConfigurationUnsupported);
    }

    [Fact]
    public async Task ATestDelivery_AlsoRefusesAConfigurationItDoesNotKnow()
    {
        var h = Seed();
        h.Db.Entry(h.Connection).Property(nameof(IntegrationConnection.ConfigurationVersion)).CurrentValue = 7;
        h.Db.SaveChanges();

        var log = await Run(h, IntegrationWebhookDispatchRequestedV1.TestType);

        h.Sent.Should().Be(0);
        log.SkipReason.Should().Be(OutboundDeliverySkipReason.ConfigurationUnsupported);
    }

    [Fact]
    public async Task AConnectionWithItsOwnKnownConfiguration_IsDelivered()
    {
        var h = Seed();

        var log = await Run(h);

        h.Sent.Should().Be(1);
        log.Status.Should().Be(OutboundDeliveryStatus.Sent);
    }

    [Fact]
    public async Task AConnectionThatIsGone_GetsNoRequest()
    {
        var h = Seed();

        var log = await Run(h, connectionId: Guid.CreateVersion7());

        h.Sent.Should().Be(0);
        log.SkipReason.Should().Be(OutboundDeliverySkipReason.ConnectionMissing);
    }

    [Fact]
    public async Task ASuspendedAccount_SendsNothing_NotEvenATest()
    {
        var h = Seed();
        h.Account = AccountStatusFact.Suspended;

        var log = await Run(h, IntegrationWebhookDispatchRequestedV1.TestType);

        h.Sent.Should().Be(0);
        log.SkipReason.Should().Be(OutboundDeliverySkipReason.AccountSuspended);
    }

    [Fact]
    public async Task AConnectorWhoHasLeft_SendsNothing_AndTheLogSaysSo()
    {
        var h = Seed();
        h.Principal = Result<IntegrationPrincipal>.Failure(new ApplicationError(
            IntegrationExecutionPrincipal.ConnectorRemoved, "gone", ApplicationErrorType.Forbidden));

        var log = await Run(h);

        h.Sent.Should().Be(0);
        log.SkipReason.Should().Be(OutboundDeliverySkipReason.ConnectorRemoved);
    }

    [Fact]
    public async Task ATestDelivery_StillReachesAPausedConnection_AndTheLogShowsTheResult()
    {
        var h = Seed(c => c.Pause(Guid.CreateVersion7(), Now));

        var log = await Run(h, IntegrationWebhookDispatchRequestedV1.TestType);

        h.Sent.Should().Be(1);
        log.Status.Should().Be(OutboundDeliveryStatus.Sent);
        log.ResponseStatusCode.Should().Be(200);
    }

    [Fact]
    public async Task AnActiveConnection_ThatTheReceiverRefuses_ShowsAFailedDeliveryWithItsStatus()
    {
        var h = Seed();

        var log = await Run(h, answer: HttpStatusCode.NotFound);

        log.Status.Should().Be(OutboundDeliveryStatus.Failed);
        log.ResponseStatusCode.Should().Be(404);
        log.FailureClass.Should().Be(OutboundDeliveryFailureClass.ReceiverRejected);
    }

    [Fact]
    public async Task A429WithRetryAfter_WaitsForTheReceiversTime_AndDoesNotFailTheConnection()
    {
        var h = Seed();

        var log = await Run(h, answer: HttpStatusCode.TooManyRequests, retryAfterSeconds: 30);

        h.Sent.Should().Be(1, "the first attempt is sent");
        log.Status.Should().Be(OutboundDeliveryStatus.Retrying);
        log.NextAttemptAt.Should().Be(Now.AddSeconds(30));
        log.RetryPayloadJson.Should().NotBeNullOrEmpty("the message is kept for the send after the wait");
        log.RetryOccurredAt.Should().Be(Now);
        log.FailureClass.Should().Be(OutboundDeliveryFailureClass.RateLimited);
        log.AttemptCount.Should().Be(1, "the rate-limited attempt counts toward the budget");
        h.Connection.Status.Should().Be(IntegrationConnectionStatus.Active, "a rate limit never marks the connection failed");
        h.Connection.RateLimitedUntil.Should().Be(Now.AddSeconds(30), "the sync health reads rate-limited until then");
    }

    [Fact]
    public async Task ARetryAfterLongerThanTheCap_WaitsOnlyTheCap()
    {
        var h = Seed();

        var log = await Run(h, answer: HttpStatusCode.TooManyRequests, retryAfterSeconds: 86_400);

        log.NextAttemptAt.Should().Be(Now + WebhookRetryAfter.Cap);
    }

    [Fact]
    public async Task A429WithoutRetryAfter_KeepsTheInProcessRedelivery()
    {
        var h = Seed();
        var deliveryId = Guid.CreateVersion7();

        var act = () => Run(h, answer: HttpStatusCode.TooManyRequests, deliveryId: deliveryId);

        await act.Should().ThrowAsync<WebhookDispatchRetryableException>();
        var log = await h.Db.OutboundDeliveryLog.SingleAsync(d => d.Id == deliveryId);
        log.Status.Should().Be(OutboundDeliveryStatus.Retrying);
        log.NextAttemptAt.Should().BeNull("no wait without a Retry-After");
        log.RetryPayloadJson.Should().BeNull();
    }

    [Fact]
    public async Task ARateLimitedAttemptThatUsesUpTheBudget_FailsAndIsNotWaitedOn()
    {
        var h = Seed();
        var deliveryId = Guid.CreateVersion7();
        var earlier = OutboundDeliveryLogEntry.Create(deliveryId, h.AccountId, h.Connection.WorkspaceId, h.Connection.Id, IntegrationWebhookDispatchRequestedV1.ItemCreatedType, Now);
        earlier.StartAttempt(WebhookRedeliveryPolicy.MaxRedeliveries, Now);
        h.Db.OutboundDeliveryLog.Add(earlier);
        await h.Db.SaveChangesAsync();

        var log = await Run(h, answer: HttpStatusCode.TooManyRequests, retryAfterSeconds: 30, deliveryId: deliveryId);

        h.Sent.Should().Be(1, "the eighth attempt is the last one sent");
        log.AttemptCount.Should().Be(WebhookRedeliveryPolicy.MaxAttempts);
        log.Status.Should().Be(OutboundDeliveryStatus.Failed, "the budget of eight attempts is used up");
        log.NextAttemptAt.Should().BeNull();
    }

    [Fact]
    public async Task ASettledDelivery_IsNeverSentAgain()
    {
        var h = Seed();
        var deliveryId = Guid.CreateVersion7();
        var settled = OutboundDeliveryLogEntry.Create(deliveryId, h.AccountId, h.Connection.WorkspaceId, h.Connection.Id, IntegrationWebhookDispatchRequestedV1.ItemCreatedType, Now);
        settled.RecordDelivered(200, Now);
        h.Db.OutboundDeliveryLog.Add(settled);
        await h.Db.SaveChangesAsync();

        await Run(h, deliveryId: deliveryId);

        h.Sent.Should().Be(0);
    }

    [Fact]
    public async Task APausedConnection_AtTheLaterSend_IsSkipped_AndTheWaitIsCleared()
    {
        var h = Seed(c => c.Pause(Guid.CreateVersion7(), Now));
        var deliveryId = Guid.CreateVersion7();
        var waiting = OutboundDeliveryLogEntry.Create(deliveryId, h.AccountId, h.Connection.WorkspaceId, h.Connection.Id, IntegrationWebhookDispatchRequestedV1.ItemCreatedType, Now);
        waiting.StartAttempt(1, Now);
        waiting.RecordRetryAfter(429, OutboundDeliveryFailureClass.RateLimited, Now.AddSeconds(-1), "{}", Now, Now);
        h.Db.OutboundDeliveryLog.Add(waiting);
        await h.Db.SaveChangesAsync();

        var log = await Run(h, deliveryId: deliveryId);

        h.Sent.Should().Be(0);
        log.Status.Should().Be(OutboundDeliveryStatus.Skipped);
        log.SkipReason.Should().Be(OutboundDeliverySkipReason.ConnectionPaused);
        log.NextAttemptAt.Should().BeNull();
        log.RetryPayloadJson.Should().BeNull();
    }

    private sealed class FixedClock : IDateTimeProvider
    {
        public DateTimeOffset UtcNow => Now;
    }

    private sealed class Handler(Func<HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(respond());
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private static ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"Notrelix-webhook-dispatch-{Guid.NewGuid():N}")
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
