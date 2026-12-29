using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Notrelix.Application.Common.Auditing;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Connections;
using Notrelix.Application.Features.Integrations.Connections.Commands.CompleteIntegrationAuthorization;
using Notrelix.Application.Features.Integrations.Public.Secrets;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Domain.Integrations.Connections.Events;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Application.Tests.Features.Integrations;

/// <summary>
/// UC-INT-C02, UC-INT-C03 and UC-INT-E03 at the handler boundary: the signed state must name this member,
/// this workspace and this provider; a refused exchange creates nothing; a successful exchange stores the
/// tokens as one secret under an opaque reference and never on the connection or in the result.
/// </summary>
public sealed class CompleteIntegrationAuthorizationCommandHandlerTests : IDisposable
{
    private const string GoogleKey = "google-calendar";
    private const string ValidState = "valid-state";
    private const string RedirectUri = "https://api.notrelix.test/api/v1/integrations/google/callback";
    private const string RawAccessToken = "raw-access-token-value";
    private const string RawRefreshToken = "raw-refresh-token-value";

    private static readonly Guid WorkspaceId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid AccountId = Guid.Parse("66666666-7777-8888-9999-000000000000");
    private static readonly Guid UserId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
    private static readonly DateTimeOffset Now = new(2026, 11, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly TestIntegrationDbContext _context;
    private readonly Mock<IIntegrationSecretStore> _secrets = new();
    private readonly Mock<IIntegrationOAuthClient> _client = new();
    private readonly Mock<IIntegrationOAuthStateProtector> _stateProtector = new();
    private readonly Mock<IIntegrationProviderSettings> _settings = new();
    private readonly FakeCurrentRequestContext _requestContext = new FakeCurrentRequestContext().AsUser(UserId);
    private readonly Mock<IAuditService> _audit = new();

    public CompleteIntegrationAuthorizationCommandHandlerTests()
    {
        var options = new DbContextOptionsBuilder<TestIntegrationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        _context = new TestIntegrationDbContext(options);
        _requestContext.Tenant.SetAccount(AccountId, UserId);

        _stateProtector.Setup(p => p.Unprotect(ValidState))
            .Returns(new IntegrationOAuthState(GoogleKey, WorkspaceId, UserId, RedirectUri));
        _settings.Setup(s => s.IsConfigured(IntegrationProvider.Google)).Returns(true);
        _client.Setup(c => c.ExchangeCodeAsync(IntegrationProvider.Google, "good-code", RedirectUri, ValidState, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new IntegrationOAuthTokens(RawAccessToken, RawRefreshToken, "provider-account-1", ["calendar.readonly"]));
        _secrets.Setup(s => s.StoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("secret-ref-1");
    }

    public void Dispose() => _context.Dispose();

    private CompleteIntegrationAuthorizationCommandHandler CreateHandler() => new(
        _context,
        _secrets.Object,
        _client.Object,
        _stateProtector.Object,
        _settings.Object,
        _requestContext,
        FakeDateTimeProvider.WithFixedTime(Now),
        _audit.Object,
        IntegrationBillingFacts.Allowing().Object);

    private static CompleteIntegrationAuthorizationCommand Command(
        string code = "good-code", string state = ValidState, Guid? workspaceId = null, string provider = GoogleKey) =>
        new(workspaceId ?? WorkspaceId, provider, code, state);

    private async Task<Result<IntegrationConnectionDto>> RunAsync(CompleteIntegrationAuthorizationCommand command) =>
        await CreateHandler().Handle(command, CancellationToken.None);

    private void AssertNothingWasExchangedOrStored()
    {
        _client.Verify(c => c.ExchangeCodeAsync(It.IsAny<IntegrationProvider>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _secrets.Verify(s => s.StoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _context.IntegrationConnections.Local.Should().BeEmpty("a refused request creates no connection");
    }

    [Fact]
    public async Task UnreadableState_IsRefusedBeforeTheCodeIsExchanged()
    {
        _stateProtector.Setup(p => p.Unprotect("tampered-state")).Returns((IntegrationOAuthState?)null);

        var result = await RunAsync(Command(state: "tampered-state"));

        result.Succeeded.Should().BeFalse();
        result.TypedErrors.Should().ContainSingle(e => e.Code == "integrations.authorization.invalid-state");
        AssertNothingWasExchangedOrStored();
    }

    [Fact]
    public async Task ExpiredState_IsRefusedBeforeTheCodeIsExchanged()
    {
        // The protector rejects a state past its lifetime by returning null; the handler must not
        // fall through to the exchange when that happens.
        _stateProtector.Setup(p => p.Unprotect("expired-state")).Returns((IntegrationOAuthState?)null);

        var result = await RunAsync(Command(state: "expired-state"));

        result.Succeeded.Should().BeFalse();
        result.TypedErrors.Should().ContainSingle(e => e.Code == "integrations.authorization.invalid-state");
        AssertNothingWasExchangedOrStored();
    }

    [Fact]
    public async Task StateIssuedForAnotherWorkspace_IsRefused()
    {
        var otherWorkspace = Guid.NewGuid();

        var result = await RunAsync(Command(workspaceId: otherWorkspace));

        result.Succeeded.Should().BeFalse();
        result.TypedErrors.Should().ContainSingle(e => e.Code == "integrations.authorization.invalid-state");
        AssertNothingWasExchangedOrStored();
    }

    [Fact]
    public async Task StateIssuedForAnotherMember_IsRefused()
    {
        _requestContext.AsUser(Guid.NewGuid());

        var result = await RunAsync(Command());

        result.Succeeded.Should().BeFalse();
        result.TypedErrors.Should().ContainSingle(e => e.Code == "integrations.authorization.invalid-state");
        AssertNothingWasExchangedOrStored();
    }

    [Fact]
    public async Task StateIssuedForAnotherProvider_IsRefused()
    {
        var result = await RunAsync(Command(provider: "slack"));

        result.Succeeded.Should().BeFalse();
        result.TypedErrors.Should().ContainSingle(e => e.Code == "integrations.authorization.invalid-state");
        AssertNothingWasExchangedOrStored();
    }

    [Fact]
    public async Task ProviderRefusesTheCode_CreatesNoConnectionAndSaysRefused()
    {
        _client.Setup(c => c.ExchangeCodeAsync(IntegrationProvider.Google, "replayed-code", RedirectUri, ValidState, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IntegrationOAuthTokens?)null);

        var result = await RunAsync(Command(code: "replayed-code"));

        result.Succeeded.Should().BeFalse();
        result.TypedErrors.Should().ContainSingle(e => e.Code == "integrations.authorization.refused");
        _secrets.Verify(s => s.StoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _context.IntegrationConnections.Local.Should().BeEmpty();
    }

    [Fact]
    public async Task ProviderNotConfigured_IsRefusedBeforeTheExchange()
    {
        _settings.Setup(s => s.IsConfigured(IntegrationProvider.Google)).Returns(false);

        var result = await RunAsync(Command());

        result.Succeeded.Should().BeFalse();
        result.TypedErrors.Should().ContainSingle(e => e.Code == "integrations.provider.not-configured");
        AssertNothingWasExchangedOrStored();
    }

    [Fact]
    public async Task ExchangeSucceeds_CreatesAnActiveConnection_AndStoresTheTokensBehindAnOpaqueReference()
    {
        var result = await RunAsync(Command());

        result.Succeeded.Should().BeTrue();
        result.Data!.Status.Should().Be("active");
        result.Data.Provider.Should().Be(GoogleKey);

        var connection = _context.IntegrationConnections.Local.Should().ContainSingle().Subject;
        connection.Status.Should().Be(IntegrationConnectionStatus.Active);
        connection.WorkspaceId.Should().Be(WorkspaceId);
        connection.AccountId.Should().Be(AccountId);
        connection.CurrentSecretVersion.Should().Be("1");
        connection.CurrentSecretRef.Should().NotBeNull();
        connection.CurrentSecretRef!.Value.Should().Be("secret-ref-1", "the connection holds only the reference returned by the secret store");

        var versions = _context.IntegrationSecretVersions.Local.Should().ContainSingle().Subject;
        versions.ConnectionId.Should().Be(connection.Id);
        versions.SecretReference.Value.Should().Be("secret-ref-1");
    }

    [Fact]
    public async Task ExchangeSucceeds_TokensGoOnlyToTheSecretStore_NotToTheConnectionOrTheResult()
    {
        var result = await RunAsync(Command());

        result.Succeeded.Should().BeTrue();
        _secrets.Verify(s => s.StoreAsync(
            It.Is<string>(json => json.Contains(RawAccessToken) && json.Contains(RawRefreshToken)),
            It.IsAny<CancellationToken>()), Times.Once,
            "the raw tokens are handed to the secret store exactly once");

        var connection = _context.IntegrationConnections.Local.Should().ContainSingle().Subject;
        var connectionJson = JsonSerializer.Serialize(new
        {
            connection.CurrentSecretRef,
            connection.CurrentSecretVersion,
            connection.ProviderAccountId,
        });
        connectionJson.Should().NotContain(RawAccessToken).And.NotContain(RawRefreshToken);

        var resultJson = JsonSerializer.Serialize(result.Data);
        resultJson.Should().NotContain(RawAccessToken).And.NotContain(RawRefreshToken).And.NotContain("secret-ref-1",
            "the response carries the connection view only, never a secret or its reference");
    }

    [Fact]
    public async Task ExpiredConnection_IsReauthorizedInPlace_WithANewSecretVersion()
    {
        var existing = IntegrationConnection.Create(AccountId, WorkspaceId, IntegrationProvider.Google, UserId, Now, "provider-account-1");
        existing.RotateSecret("1", SecretRef.Create("old-secret-ref"), UserId, Now);
        existing.MarkExpired(UserId, Now);
        _context.IntegrationConnections.Add(existing);
        await _context.SaveChangesAsync();

        var result = await RunAsync(Command());

        result.Succeeded.Should().BeTrue();
        _context.IntegrationConnections.Local.Should().ContainSingle("the same logical connection is reused, not duplicated")
            .Which.Should().BeSameAs(existing);
        existing.Status.Should().Be(IntegrationConnectionStatus.Active);
        existing.CurrentSecretVersion.Should().Be("2");
        existing.CurrentSecretRef!.Value.Should().Be("secret-ref-1");
    }

    [Fact]
    public async Task AScopeThatWasNotApprovedAgain_LeavesTheConnection()
    {
        var connection = await SeedAsync("provider-account-1", null, expired: true);
        connection.AddScope("calendar.readonly", UserId, Now);
        connection.AddScope("calendar.events", UserId, Now);
        await _context.SaveChangesAsync();

        (await RunAsync(Command())).Succeeded.Should().BeTrue();
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        (await _context.IntegrationScopes.Where(s => s.ConnectionId == connection.Id).Select(s => s.Scope).ToListAsync())
            .Should().Equal("calendar.readonly");
    }

    [Fact]
    public async Task TheAccessTokenLifetimeTheProviderStated_BecomesTheConnectionsExpiry()
    {
        _client.Setup(c => c.ExchangeCodeAsync(IntegrationProvider.Google, "good-code", RedirectUri, ValidState, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new IntegrationOAuthTokens(RawAccessToken, RawRefreshToken, "provider-account-1", ["calendar.readonly"], ExpiresInSeconds: 3599));

        var result = await RunAsync(Command());

        result.Succeeded.Should().BeTrue();
        _context.IntegrationConnections.Local.Should().ContainSingle()
            .Which.ExpiresAt.Should().Be(Now.AddSeconds(3599));
    }

    [Fact]
    public async Task AReauthorizedConnection_TakesTheNewExpiry_EvenWhenItWasActive()
    {
        var existing = IntegrationConnection.Create(AccountId, WorkspaceId, IntegrationProvider.Google, UserId, Now, "provider-account-1", expiresAt: Now.AddMinutes(2));
        existing.RotateSecret("1", SecretRef.Create("old-secret-ref"), UserId, Now);
        _context.IntegrationConnections.Add(existing);
        await _context.SaveChangesAsync();
        _client.Setup(c => c.ExchangeCodeAsync(IntegrationProvider.Google, "good-code", RedirectUri, ValidState, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new IntegrationOAuthTokens(RawAccessToken, RawRefreshToken, "provider-account-1", ["calendar.readonly"], ExpiresInSeconds: 3600));

        await RunAsync(Command());

        existing.ExpiresAt.Should().Be(Now.AddSeconds(3600), "the old token's expiry must not outlive the new token");
    }

    // B06 and C04: a different provider account is taken only after the member confirmed it.
    private void ProviderReturnsAccount(string? id, string? name) =>
        _client.Setup(c => c.ExchangeCodeAsync(IntegrationProvider.Google, "good-code", RedirectUri, ValidState, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new IntegrationOAuthTokens(RawAccessToken, RawRefreshToken, id, ["calendar.readonly"], name));

    private void StateAccepts(bool accept) =>
        _stateProtector.Setup(p => p.Unprotect(ValidState))
            .Returns(new IntegrationOAuthState(GoogleKey, WorkspaceId, UserId, RedirectUri, accept));

    private async Task<IntegrationConnection> SeedAsync(string? accountId, string? accountName, bool disconnected = false, bool expired = false)
    {
        var existing = IntegrationConnection.Create(
            AccountId, WorkspaceId, IntegrationProvider.Google, UserId, Now, accountId, providerAccountName: accountName);
        existing.RotateSecret("1", SecretRef.Create("old-secret-ref"), UserId, Now);
        if (expired) existing.MarkExpired(UserId, Now);
        if (disconnected) existing.Disconnect(UserId, Now);
        _context.IntegrationConnections.Add(existing);
        await _context.SaveChangesAsync();
        return existing;
    }

    [Fact]
    public async Task ReauthorizingWithAnotherAccount_AsksFirst_AndStoresNothing()
    {
        var existing = await SeedAsync("account-old", "old@minhan.vn", expired: true);
        ProviderReturnsAccount("account-new", "new@minhan.vn");

        var result = await RunAsync(Command());

        result.Succeeded.Should().BeFalse();
        IntegrationAccountChange.TryRead(result).Should().Be(new IntegrationAccountChange.Names("old@minhan.vn", "new@minhan.vn"));
        _secrets.Verify(s => s.StoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        existing.Status.Should().Be(IntegrationConnectionStatus.Expired, "nothing changed before the member confirmed");
        existing.ProviderAccountId.Should().Be("account-old");
    }

    [Fact]
    public async Task ReauthorizingWithTheSameAccount_NeverAsks_AndKeepsTheConnection()
    {
        var existing = await SeedAsync("Account-1", "a@minhan.vn", expired: true);
        ProviderReturnsAccount("account-1", "a@minhan.vn");

        var result = await RunAsync(Command());

        result.Succeeded.Should().BeTrue();
        result.Data!.Id.Should().Be(existing.Id);
        existing.Status.Should().Be(IntegrationConnectionStatus.Active);
    }

    [Fact]
    public async Task ConfirmedAccountChange_EndsTheOldConnection_AndCreatesANewOne()
    {
        var existing = await SeedAsync("account-old", "old@minhan.vn");
        ProviderReturnsAccount("account-new", "new@minhan.vn");
        StateAccepts(true);

        var result = await RunAsync(Command());

        result.Succeeded.Should().BeTrue();
        result.Data!.Id.Should().NotBe(existing.Id, "a different account is a new logical connection");
        result.Data.ProviderAccountName.Should().Be("new@minhan.vn");
        existing.Status.Should().Be(IntegrationConnectionStatus.Revoked, "the old connection ends like any disconnect");
        existing.DomainEvents.Should().ContainSingle(e => e is IntegrationConnectionRevokedDomainEvent);
    }

    [Fact]
    public async Task ConnectingAgainAfterADisconnect_WithTheSameAccount_CreatesANewConnectionWithoutAsking()
    {
        var revoked = await SeedAsync("account-1", "a@minhan.vn", disconnected: true);
        ProviderReturnsAccount("account-1", "a@minhan.vn");

        var result = await RunAsync(Command());

        result.Succeeded.Should().BeTrue();
        result.Data!.Id.Should().NotBe(revoked.Id, "a revoked connection is never revived");
        revoked.Status.Should().Be(IntegrationConnectionStatus.Revoked);
    }

    [Fact]
    public async Task ConnectingAgainAfterADisconnect_WithAnotherAccount_AsksFirstThenCreatesTheNewConnection()
    {
        var revoked = await SeedAsync("account-old", "old@minhan.vn", disconnected: true);
        ProviderReturnsAccount("account-new", "new@minhan.vn");

        var refused = await RunAsync(Command());

        refused.Succeeded.Should().BeFalse();
        IntegrationAccountChange.TryRead(refused).Should().Be(new IntegrationAccountChange.Names("old@minhan.vn", "new@minhan.vn"));
        _context.IntegrationConnections.Local.Should().ContainSingle().Which.Should().BeSameAs(revoked);

        StateAccepts(true);
        var accepted = await RunAsync(Command());

        accepted.Succeeded.Should().BeTrue();
        accepted.Data!.Id.Should().NotBe(revoked.Id);
        revoked.Status.Should().Be(IntegrationConnectionStatus.Revoked);
    }

    [Theory]
    [InlineData(null, "account-new")]
    [InlineData("account-old", null)]
    public async Task AnAccountTheProviderDidNotName_CannotBeCompared_AndIsAccepted(string? before, string? after)
    {
        var existing = await SeedAsync(before, null, expired: true);
        ProviderReturnsAccount(after, null);

        var result = await RunAsync(Command());

        result.Succeeded.Should().BeTrue();
        result.Data!.Id.Should().Be(existing.Id);
    }

    [Fact]
    public async Task AnotherWorkspacesDisconnectedConnection_IsNotComparedWith()
    {
        var other = IntegrationConnection.Create(
            AccountId, Guid.NewGuid(), IntegrationProvider.Google, UserId, Now, "account-other", providerAccountName: "other@x.vn");
        other.Disconnect(UserId, Now);
        _context.IntegrationConnections.Add(other);
        await _context.SaveChangesAsync();
        ProviderReturnsAccount("account-new", "new@minhan.vn");

        var result = await RunAsync(Command());

        result.Succeeded.Should().BeTrue("the comparison is within this workspace");
    }
}
