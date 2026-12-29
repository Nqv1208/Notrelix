using Microsoft.EntityFrameworkCore;
using Notrelix.Application.Common.Auditing;
using Notrelix.Application.Common.Exceptions;
using Notrelix.Application.Common.Security;
using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Connections;
using Notrelix.Application.Features.Integrations.Connections.Commands.CompleteIntegrationAuthorization;
using Notrelix.Application.Features.Integrations.Connections.Commands.ConnectWebhook;
using Notrelix.Application.Features.Integrations.Connections.Queries.StartIntegrationAuthorization;
using Notrelix.Application.Features.Integrations.Public.Secrets;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Application.Tests.Features.Integrations;

/// <summary>
/// A new connection of any provider asks Billing for room before it is made: not entitled is a 403 with the stable
/// feature code, a full plan a 422 with the limit code, no answer a retryable 503. A reauthorization keeps its slot.
/// </summary>
public sealed class IntegrationPlanLimitTests : IDisposable
{
    private const string GoogleKey = "google-calendar";
    private const string State = "valid-state";
    private const string RedirectUri = "https://api.notrelix.test/api/v1/integrations/google/callback";

    private static readonly Guid WorkspaceId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid AccountId = Guid.Parse("66666666-7777-8888-9999-000000000000");
    private static readonly Guid UserId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);

    private static readonly BillingCapabilityFact Full = new(false, 3, 3, 0, BillingDenialReason.LimitReached);
    private static readonly BillingCapabilityFact NotEntitled = new(false, null, 0, null, BillingDenialReason.NotEntitled);

    private readonly TestIntegrationDbContext _context = new(new DbContextOptionsBuilder<TestIntegrationDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly FakeCurrentRequestContext _request = new FakeCurrentRequestContext().AsUser(UserId);
    private readonly Mock<IIntegrationSecretStore> _secrets = new();
    private readonly Mock<IIntegrationOAuthClient> _client = new();
    private readonly Mock<IIntegrationOAuthStateProtector> _state = new();
    private readonly Mock<IIntegrationProviderSettings> _settings = new();
    private readonly Mock<IWebhookTargetPolicy> _policy = new();

    public IntegrationPlanLimitTests()
    {
        _request.Tenant.SetAccount(AccountId, UserId);
        _policy.Setup(p => p.Validate(It.IsAny<string>())).Returns((string?)null);
        _settings.Setup(s => s.IsConfigured(It.IsAny<IntegrationProvider>())).Returns(true);
        _secrets.Setup(s => s.StoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync("secret-ref-1");
        _state.Setup(p => p.Unprotect(State)).Returns(new IntegrationOAuthState(GoogleKey, WorkspaceId, UserId, RedirectUri));
        _client.Setup(c => c.ExchangeCodeAsync(IntegrationProvider.Google, "code", RedirectUri, State, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new IntegrationOAuthTokens("access", "refresh", "provider-account-1", ["calendar.readonly"]));
        _client.Setup(c => c.BuildAuthorizeUrl(It.IsAny<IntegrationProvider>(), It.IsAny<string>(), It.IsAny<string>()))
            .Returns("https://provider.example.test/authorize");
    }

    public void Dispose() => _context.Dispose();

    private Task<Notrelix.Application.Common.Models.Result<CreatedWebhookConnectionDto>> ConnectWebhook(BillingCapabilityFact? fact) =>
        new ConnectWebhookCommandHandler(_context, _secrets.Object, _policy.Object, _request,
                FakeDateTimeProvider.WithFixedTime(Now), new Mock<IAuditService>().Object, IntegrationBillingFacts.Answering(fact).Object)
            .Handle(new ConnectWebhookCommand(WorkspaceId, "https://hooks.example.test/new"), default);

    private Task<Notrelix.Application.Common.Models.Result<IntegrationAuthorizationDto>> StartAuthorization(BillingCapabilityFact? fact) =>
        new StartIntegrationAuthorizationQueryHandler(_settings.Object, _client.Object, _state.Object, _request, _context,
                IntegrationBillingFacts.Answering(fact).Object)
            .Handle(new StartIntegrationAuthorizationQuery(WorkspaceId, GoogleKey, "https://api.notrelix.test"), default);

    private Task<Notrelix.Application.Common.Models.Result<IntegrationConnectionDto>> CompleteAuthorization(BillingCapabilityFact? fact) =>
        new CompleteIntegrationAuthorizationCommandHandler(_context, _secrets.Object, _client.Object, _state.Object, _settings.Object,
                _request, FakeDateTimeProvider.WithFixedTime(Now), new Mock<IAuditService>().Object, IntegrationBillingFacts.Answering(fact).Object)
            .Handle(new CompleteIntegrationAuthorizationCommand(WorkspaceId, GoogleKey, "code", State), default);

    private async Task SeedGoogleAsync()
    {
        var connection = IntegrationConnection.Create(AccountId, WorkspaceId, IntegrationProvider.Google, UserId, Now, "provider-account-1");
        connection.RotateSecret("1", SecretRef.Create("old-ref"), UserId, Now);
        _context.IntegrationConnections.Add(connection);
        await _context.SaveChangesAsync();
    }

    [Fact]
    public async Task WebhookConnect_OnAFullPlan_IsRefusedWithTheLimitCode_AndMakesNothing()
    {
        var act = () => ConnectWebhook(Full);

        var thrown = await act.Should().ThrowAsync<UnprocessableException>();
        thrown.Which.ErrorCode.Should().Be(AccessDenialCodes.PlanLimitReached);
        thrown.Which.Message.Should().Contain("allows 3 connections");
        _context.IntegrationConnections.Local.Should().BeEmpty();
        _secrets.Verify(s => s.StoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task WebhookConnect_OnAPlanWithoutIntegrations_IsRefusedWithTheFeatureCode()
    {
        var act = () => ConnectWebhook(NotEntitled);

        var thrown = await act.Should().ThrowAsync<ForbiddenException>();
        thrown.Which.Code.Should().Be(AccessDenialCodes.FeatureNotEnabled);
    }

    [Fact]
    public async Task WebhookConnect_WhenBillingCannotAnswer_FailsClosed()
    {
        var act = () => ConnectWebhook(null);

        await act.Should().ThrowAsync<BillingUnavailableException>();
        _context.IntegrationConnections.Local.Should().BeEmpty();
    }

    [Fact]
    public async Task WebhookConnect_WithRoomInThePlan_Succeeds()
    {
        var result = await ConnectWebhook(new BillingCapabilityFact(true, 3, 2, 1));

        result.Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task StartAuthorization_ForANewProvider_OnAFullPlan_IsRefusedBeforeTheProviderIsReached()
    {
        var act = () => StartAuthorization(Full);

        var thrown = await act.Should().ThrowAsync<UnprocessableException>();
        thrown.Which.ErrorCode.Should().Be(AccessDenialCodes.PlanLimitReached);
        _client.Verify(c => c.BuildAuthorizeUrl(It.IsAny<IntegrationProvider>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task StartAuthorization_ForAProviderAlreadyConnected_NeedsNoSlot()
    {
        await SeedGoogleAsync();

        var result = await StartAuthorization(Full);

        result.Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task CompleteAuthorization_ForANewConnection_OnAFullPlan_IsRefused_BeforeTheTokensAreStored()
    {
        var act = () => CompleteAuthorization(Full);

        var thrown = await act.Should().ThrowAsync<UnprocessableException>();
        thrown.Which.ErrorCode.Should().Be(AccessDenialCodes.PlanLimitReached);
        _secrets.Verify(s => s.StoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _context.IntegrationConnections.Local.Should().BeEmpty();
    }

    [Fact]
    public async Task CompleteAuthorization_ReauthorizingALiveConnection_KeepsItsSlot_OnAFullPlan()
    {
        await SeedGoogleAsync();

        var result = await CompleteAuthorization(Full);

        result.Succeeded.Should().BeTrue();
        _context.IntegrationConnections.Local.Should().ContainSingle();
    }
}
