using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Notrelix.Application.Common.Auditing;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Calendar.Commands.ConnectCalendar;
using Notrelix.Application.Features.Integrations.Calendar.Commands.DisconnectCalendar;
using Notrelix.Application.Features.Integrations.Connections;
using Notrelix.Application.Features.Integrations.Connections.Commands.CompleteIntegrationAuthorization;
using Notrelix.Application.Features.Integrations.Connections.Commands.ConnectWebhook;
using Notrelix.Application.Features.Integrations.Connections.Commands.DisconnectIntegration;
using Notrelix.Application.Features.Integrations.Connections.Commands.PauseIntegration;
using Notrelix.Application.Features.Integrations.Connections.Commands.ResumeIntegration;
using Notrelix.Application.Features.Integrations.Public.Secrets;
using Notrelix.Domain.Integrations;
using Notrelix.Domain.Integrations.Calendar;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Application.Tests.Features.Integrations;

/// <summary>
/// Each connection lifecycle handler writes one audit row for a change it actually made, and none for a refused command or a
/// repeat that changes nothing. The row names the connection, its provider and the action; it never carries a token, a
/// signing secret or a secret reference. Tenant isolation of the read is proven by ConnectionActivityUsageAndImpactTests and
/// the Integration suite.
/// </summary>
public class IntegrationConnectionAuditTests : IDisposable
{
    private const string RawAccessToken = "raw-access-token-value";
    private const string RawRefreshToken = "raw-refresh-token-value";
    private const string FirstSecretRef = "secret-ref-1";

    private static readonly Guid WorkspaceId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid AccountId = Guid.Parse("66666666-7777-8888-9999-000000000000");
    private static readonly Guid UserId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);

    private readonly TestIntegrationDbContext _context;
    private readonly Mock<IIntegrationSecretStore> _secrets = new();
    private readonly Mock<IWebhookTargetPolicy> _policy = new();
    private readonly Mock<IIntegrationOAuthClient> _oauthClient = new();
    private readonly Mock<IIntegrationOAuthStateProtector> _stateProtector = new();
    private readonly Mock<IIntegrationProviderSettings> _settings = new();
    private readonly Mock<IAuditService> _audit = new();
    private readonly FakeCurrentRequestContext _request = new FakeCurrentRequestContext().AsUser(UserId);
    private readonly List<string> _stored = [];

    public IntegrationConnectionAuditTests()
    {
        _context = new TestIntegrationDbContext(new DbContextOptionsBuilder<TestIntegrationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        _request.Tenant.SetWorkspace(AccountId, WorkspaceId, UserId);
        _request.Tenant.SetAccount(AccountId, UserId);
        _policy.Setup(p => p.Validate(It.IsAny<string>())).Returns((string?)null);
        _secrets.Setup(s => s.StoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<string, CancellationToken>((secret, _) => _stored.Add(secret))
            .ReturnsAsync(() => _stored.Count == 1 ? FirstSecretRef : $"ref-{_stored.Count}");
        _settings.Setup(s => s.IsConfigured(It.IsAny<IntegrationProvider>())).Returns(true);
    }

    public void Dispose() => _context.Dispose();

    private FakeDateTimeProvider Clock() => FakeDateTimeProvider.WithFixedTime(Now);

    private IntegrationConnection SeedWebhook(IntegrationConnectionStatus status = IntegrationConnectionStatus.Active, string url = "https://hooks.example.test/inbox")
    {
        var connection = IntegrationConnection.Create(AccountId, WorkspaceId, IntegrationProvider.Webhook, UserId, Now, targetUrl: url);
        connection.RotateSecret("1", SecretRef.Create("ref-seed"), UserId, Now);
        if (status == IntegrationConnectionStatus.Paused) connection.Pause(UserId, Now);
        if (status == IntegrationConnectionStatus.Revoked) connection.Disconnect(UserId, Now);
        _context.IntegrationConnections.Add(connection);
        _context.SaveChanges();
        return connection;
    }

    private IntegrationConnection SeedProvider(IntegrationProvider provider, string accountId)
    {
        var connection = IntegrationConnection.Create(AccountId, WorkspaceId, provider, UserId, Now, accountId);
        connection.RotateSecret("1", SecretRef.Create("ref-seed"), UserId, Now);
        _context.IntegrationConnections.Add(connection);
        _context.SaveChanges();
        return connection;
    }

    /// <summary>Each recorded row: the action, the resource it names, and its whole payload as JSON.</summary>
    private List<(string Action, string Kind, Guid? ResourceId, string Json)> Rows() => _audit.Invocations
        .Where(i => i.Method.Name == nameof(IAuditService.RecordAsync))
        .Select(i =>
        {
            var target = (ResourceRef)i.Arguments[3];
            return (Action: (string)i.Arguments[2], Kind: target.Kind.Value, ResourceId: (Guid?)target.ResourceId,
                Json: JsonSerializer.Serialize(i.Arguments[9]));
        })
        .ToList();

    private void AssertNoRowWasWritten() => Rows().Should().BeEmpty();

    private void AssertRowNamesOnlyTheConnection(string action, IntegrationConnection connection, string provider)
    {
        var rows = Rows();
        rows.Should().ContainSingle(r => r.Action == action);
        var row = rows.Single(r => r.Action == action);
        row.Kind.Should().Be("integrations.connection");
        row.ResourceId.Should().Be(connection.Id);
        row.Json.Should().Contain(connection.Id.ToString());
        row.Json.Should().Contain($"\"provider\":\"{provider}\"");
    }

    private void AssertNoSecretInAnyRow(params string[] secrets)
    {
        foreach (var row in Rows())
        {
            foreach (var secret in secrets) row.Json.Should().NotContain(secret);
            row.Json.Should().NotContain(FirstSecretRef);
            row.Json.Should().NotContain("ref-seed");
        }
    }

    // ── webhook: connect, pause, resume, disconnect ──────────────────────────

    [Fact]
    public async Task ConnectWebhook_WritesAConnectedRow_WithoutTheSigningSecret()
    {
        var result = await new ConnectWebhookCommandHandler(
                _context, _secrets.Object, _policy.Object, _request, Clock(), _audit.Object, IntegrationBillingFacts.Allowing().Object)
            .Handle(new ConnectWebhookCommand(WorkspaceId, "https://hooks.example.test/new"), default);

        result.Succeeded.Should().BeTrue();
        var connection = _context.IntegrationConnections.Local.Single();
        AssertRowNamesOnlyTheConnection(IntegrationConnectionAudit.Connected, connection, "Webhook");
        AssertNoSecretInAnyRow(result.Data!.SigningSecret);
    }

    [Fact]
    public async Task ConnectWebhook_RefusedAddress_WritesNoRow()
    {
        _policy.Setup(p => p.Validate(It.IsAny<string>())).Returns("Only https addresses are allowed.");

        var result = await new ConnectWebhookCommandHandler(
                _context, _secrets.Object, _policy.Object, _request, Clock(), _audit.Object, IntegrationBillingFacts.Allowing().Object)
            .Handle(new ConnectWebhookCommand(WorkspaceId, "http://plain.example.test"), default);

        result.Succeeded.Should().BeFalse();
        AssertNoRowWasWritten();
    }

    [Fact]
    public async Task ConnectWebhook_DuplicateAddress_WritesNoRow()
    {
        SeedWebhook(url: "https://hooks.example.test/inbox");

        var result = await new ConnectWebhookCommandHandler(
                _context, _secrets.Object, _policy.Object, _request, Clock(), _audit.Object, IntegrationBillingFacts.Allowing().Object)
            .Handle(new ConnectWebhookCommand(WorkspaceId, "https://hooks.example.test/inbox"), default);

        result.Succeeded.Should().BeFalse();
        AssertNoRowWasWritten();
    }

    [Fact]
    public async Task Pause_WritesAPausedRow()
    {
        var connection = SeedWebhook();

        var result = await new PauseIntegrationCommandHandler(_context, _request, Clock(), _audit.Object)
            .Handle(new PauseIntegrationCommand(WorkspaceId, connection.Id), default);

        result.Succeeded.Should().BeTrue();
        AssertRowNamesOnlyTheConnection(IntegrationConnectionAudit.Paused, connection, "Webhook");
    }

    [Fact]
    public async Task Pause_OfAnAlreadyPausedConnection_WritesNoRow()
    {
        var connection = SeedWebhook(IntegrationConnectionStatus.Paused);

        await new PauseIntegrationCommandHandler(_context, _request, Clock(), _audit.Object)
            .Handle(new PauseIntegrationCommand(WorkspaceId, connection.Id), default);

        AssertNoRowWasWritten();
    }

    [Fact]
    public async Task Pause_OfARevokedConnection_IsRefused_AndWritesNoRow()
    {
        var connection = SeedWebhook(IntegrationConnectionStatus.Revoked);

        var act = () => new PauseIntegrationCommandHandler(_context, _request, Clock(), _audit.Object)
            .Handle(new PauseIntegrationCommand(WorkspaceId, connection.Id), default);

        await act.Should().ThrowAsync<Exception>();
        AssertNoRowWasWritten();
    }

    [Fact]
    public async Task Resume_WritesAResumedRow()
    {
        var connection = SeedWebhook(IntegrationConnectionStatus.Paused);

        var result = await new ResumeIntegrationCommandHandler(_context, _request, Clock(), _audit.Object)
            .Handle(new ResumeIntegrationCommand(WorkspaceId, connection.Id), default);

        result.Succeeded.Should().BeTrue();
        AssertRowNamesOnlyTheConnection(IntegrationConnectionAudit.Resumed, connection, "Webhook");
    }

    [Fact]
    public async Task Resume_OfAnActiveConnection_WritesNoRow()
    {
        var connection = SeedWebhook();

        await new ResumeIntegrationCommandHandler(_context, _request, Clock(), _audit.Object)
            .Handle(new ResumeIntegrationCommand(WorkspaceId, connection.Id), default);

        AssertNoRowWasWritten();
    }

    [Fact]
    public async Task Disconnect_WritesADisconnectedRow()
    {
        var connection = SeedWebhook();

        var result = await new DisconnectIntegrationCommandHandler(_context, _request, Clock(), _audit.Object)
            .Handle(new DisconnectIntegrationCommand(WorkspaceId, connection.Id), default);

        result.Succeeded.Should().BeTrue();
        AssertRowNamesOnlyTheConnection(IntegrationConnectionAudit.Disconnected, connection, "Webhook");
    }

    [Fact]
    public async Task Disconnect_RepeatedOnARevokedConnection_WritesNoSecondRow()
    {
        var connection = SeedWebhook(IntegrationConnectionStatus.Revoked);

        var result = await new DisconnectIntegrationCommandHandler(_context, _request, Clock(), _audit.Object)
            .Handle(new DisconnectIntegrationCommand(WorkspaceId, connection.Id), default);

        result.Succeeded.Should().BeTrue();
        AssertNoRowWasWritten();
    }

    [Fact]
    public async Task Disconnect_OfAnotherWorkspacesConnection_IsNotFound_AndWritesNoRow()
    {
        var connection = SeedWebhook();

        var act = () => new DisconnectIntegrationCommandHandler(_context, _request, Clock(), _audit.Object)
            .Handle(new DisconnectIntegrationCommand(Guid.CreateVersion7(), connection.Id), default);

        await act.Should().ThrowAsync<NotFoundException>();
        AssertNoRowWasWritten();
    }

    // ── OAuth: connect and reauthorize ───────────────────────────────────────

    private void ArrangeOAuth(string accountId = "google-account-1")
    {
        _stateProtector.Setup(p => p.Unprotect("state"))
            .Returns(new IntegrationOAuthState("google-calendar", WorkspaceId, UserId, "https://api.notrelix.test/cb"));
        _oauthClient.Setup(c => c.ExchangeCodeAsync(
                IntegrationProvider.Google, "code", "https://api.notrelix.test/cb", "state", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new IntegrationOAuthTokens(RawAccessToken, RawRefreshToken, accountId, ["calendar.readonly"]));
    }

    private CompleteIntegrationAuthorizationCommandHandler OAuthHandler() => new(
        _context, _secrets.Object, _oauthClient.Object, _stateProtector.Object, _settings.Object, _request, Clock(), _audit.Object, IntegrationBillingFacts.Allowing().Object);

    [Fact]
    public async Task OAuthConnect_NewConnection_WritesAConnectedRow_WithoutTokens()
    {
        ArrangeOAuth();

        var result = await OAuthHandler().Handle(
            new CompleteIntegrationAuthorizationCommand(WorkspaceId, "google-calendar", "code", "state"), default);

        result.Succeeded.Should().BeTrue();
        var connection = _context.IntegrationConnections.Local.Single();
        AssertRowNamesOnlyTheConnection(IntegrationConnectionAudit.Connected, connection, "Google");
        AssertNoSecretInAnyRow(RawAccessToken, RawRefreshToken);
    }

    [Fact]
    public async Task OAuthReauthorize_LiveConnection_WritesAReauthorizedRow_WithoutTokens()
    {
        ArrangeOAuth();
        var connection = SeedProvider(IntegrationProvider.Google, "google-account-1");

        var result = await OAuthHandler().Handle(
            new CompleteIntegrationAuthorizationCommand(WorkspaceId, "google-calendar", "code", "state"), default);

        result.Succeeded.Should().BeTrue();
        AssertRowNamesOnlyTheConnection(IntegrationConnectionAudit.Reauthorized, connection, "Google");
        AssertNoSecretInAnyRow(RawAccessToken, RawRefreshToken);
    }

    [Fact]
    public async Task OAuthConnect_ProviderRefusedTheCode_WritesNoRow()
    {
        ArrangeOAuth();
        _oauthClient.Setup(c => c.ExchangeCodeAsync(
                It.IsAny<IntegrationProvider>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IntegrationOAuthTokens?)null);

        var result = await OAuthHandler().Handle(
            new CompleteIntegrationAuthorizationCommand(WorkspaceId, "google-calendar", "bad-code", "state"), default);

        result.Succeeded.Should().BeFalse();
        AssertNoRowWasWritten();
        _context.IntegrationConnections.Should().BeEmpty();
    }

    // ── calendar: connect and disconnect ─────────────────────────────────────

    [Fact]
    public async Task ConnectCalendar_BindingAnActiveConnection_WritesACalendarLinkedRow_WithoutAnySecret()
    {
        var connection = SeedProvider(IntegrationProvider.Google, "google-account-1");
        connection.AddScope("https://www.googleapis.com/auth/calendar.events", UserId, Now);
        _context.SaveChanges();

        var result = await new ConnectCalendarCommandHandler(_context, _request, Clock(), _audit.Object)
            .Handle(new ConnectCalendarCommand(WorkspaceId, connection.Id, "primary", "Pull"), default);

        result.Succeeded.Should().BeTrue();
        AssertRowNamesOnlyTheConnection(IntegrationConnectionAudit.CalendarLinked, connection, "Google");
        AssertNoSecretInAnyRow(RawAccessToken);
        _secrets.Verify(s => s.StoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task DisconnectCalendar_LastBinding_WritesADisconnectedRow()
    {
        var connection = SeedProvider(IntegrationProvider.Google, "google-account-1");
        var binding = CalendarIntegration.Create(
            AccountId, WorkspaceId, connection.Id, "/hooks/calendar/1", CalendarProvider.Google,
            CalendarSyncDirection.Pull, UserId, Now);
        _context.CalendarIntegrations.Add(binding);
        _context.SaveChanges();

        var result = await new DisconnectCalendarCommandHandler(_context, _request, Clock(), _audit.Object)
            .Handle(new DisconnectCalendarCommand(binding.Id), default);

        result.Succeeded.Should().BeTrue();
        AssertRowNamesOnlyTheConnection(IntegrationConnectionAudit.Disconnected, connection, "Google");
    }
}
