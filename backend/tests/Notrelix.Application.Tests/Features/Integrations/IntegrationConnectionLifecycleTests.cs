using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Notrelix.Application.Common.Auditing;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Connections.Commands.ConnectWebhook;
using Notrelix.Application.Features.Integrations.Connections.Commands.DisconnectIntegration;
using Notrelix.Application.Features.Integrations.Connections.Commands.PauseIntegration;
using Notrelix.Application.Features.Integrations.Connections.Commands.ResumeIntegration;
using Notrelix.Application.Features.Integrations.Connections.Queries.ListIntegrations;
using Notrelix.Application.Features.Integrations.Public.Secrets;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Application.Tests.Features.Integrations;

/// <summary>
/// Connect, pause, resume and disconnect of a webhook connection: each is scoped to its own workspace, each repeat
/// is a no-op, and the one-time signing secret appears in the connect answer and nowhere else.
/// InMemory proves the orchestration only; tenant isolation by row-level security is proven in the Integration suite.
/// </summary>
public class IntegrationConnectionLifecycleTests : IDisposable
{
    private static readonly Guid WorkspaceId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid OtherWorkspaceId = Guid.Parse("99999999-2222-3333-4444-555555555555");
    private static readonly Guid AccountId = Guid.Parse("66666666-7777-8888-9999-000000000000");
    private static readonly Guid UserId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);

    private readonly TestIntegrationDbContext _context;
    private readonly Mock<IIntegrationSecretStore> _secrets = new();
    private readonly Mock<IWebhookTargetPolicy> _policy = new();
    private readonly Mock<IAuditService> _audit = new();
    private readonly FakeCurrentRequestContext _request = new FakeCurrentRequestContext().AsUser(UserId);
    private readonly List<string> _stored = [];

    public IntegrationConnectionLifecycleTests()
    {
        _context = new TestIntegrationDbContext(new DbContextOptionsBuilder<TestIntegrationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        _request.Tenant.SetWorkspace(AccountId, WorkspaceId, UserId);
        _policy.Setup(p => p.Validate(It.IsAny<string>())).Returns((string?)null);
        _secrets.Setup(s => s.StoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<string, CancellationToken>((secret, _) => _stored.Add(secret))
            .ReturnsAsync(() => $"ref-{_stored.Count}");
    }

    public void Dispose() => _context.Dispose();

    private ConnectWebhookCommandHandler Connect() =>
        new(_context, _secrets.Object, _policy.Object, _request, FakeDateTimeProvider.WithFixedTime(Now), _audit.Object, IntegrationBillingFacts.Allowing().Object);

    private PauseIntegrationCommandHandler Pause() => new(_context, _request, FakeDateTimeProvider.WithFixedTime(Now), _audit.Object);

    private ResumeIntegrationCommandHandler Resume() => new(_context, _request, FakeDateTimeProvider.WithFixedTime(Now), _audit.Object);

    private DisconnectIntegrationCommandHandler Disconnect() => new(_context, _request, FakeDateTimeProvider.WithFixedTime(Now), _audit.Object);

    private IntegrationConnection Seed(Guid workspaceId, string url = "https://hooks.example.test/inbox")
    {
        var connection = IntegrationConnection.Create(
            AccountId, workspaceId, IntegrationProvider.Webhook, UserId, Now, targetUrl: url);
        connection.RotateSecret("1", SecretRef.Create("ref-seed"), UserId, Now);
        _context.IntegrationConnections.Add(connection);
        _context.SaveChanges();
        return connection;
    }

    // ── connect ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task Connect_CreatesAnActiveConnection_AndReturnsTheSecretOnce()
    {
        var result = await Connect().Handle(new ConnectWebhookCommand(WorkspaceId, "https://hooks.example.test/a"), default);
        await _context.SaveChangesAsync();

        result.Succeeded.Should().BeTrue();
        result.Data!.SigningSecret.Should().StartWith("whsec_").And.Be(_stored.Single());
        result.Data.Connection.Status.Should().Be("active");
        _context.IntegrationConnections.Single().WorkspaceId.Should().Be(WorkspaceId);
    }

    [Fact]
    public async Task TheSecret_IsInTheConnectAnswerOnly_NotInTheListNorAnyStoredRow()
    {
        var created = await Connect().Handle(new ConnectWebhookCommand(WorkspaceId, "https://hooks.example.test/a"), default);
        await _context.SaveChangesAsync();
        var secret = created.Data!.SigningSecret;

        var settings = new Mock<IIntegrationProviderSettings>();
        var list = await new ListIntegrationsQueryHandler(_context, settings.Object, IntegrationBillingFacts.Allowing().Object, Mock.Of<ICurrentRequestContext>())
            .Handle(new ListIntegrationsQuery(WorkspaceId), default);

        var listJson = JsonSerializer.Serialize(list.Data);
        listJson.Should().NotContain(secret, "the list never carries a secret");
        listJson.Should().NotContain("whsec_").And.NotContain("ref-");
        var rows = JsonSerializer.Serialize(new
        {
            connections = _context.IntegrationConnections.ToList().Select(c => new { c.TargetUrl, c.Status, c.CurrentSecretVersion }),
            versions = _context.IntegrationSecretVersions.ToList().Select(v => new { v.Version }),
        });
        rows.Should().NotContain(secret, "only the opaque reference is stored on the connection side");
    }

    [Fact]
    public async Task Connect_RefusesARefusedAddress_WithoutStoringASecret()
    {
        _policy.Setup(p => p.Validate("http://10.0.0.1/")).Returns("Only https addresses are allowed.");

        var result = await Connect().Handle(new ConnectWebhookCommand(WorkspaceId, "http://10.0.0.1/"), default);

        result.Succeeded.Should().BeFalse();
        result.TypedErrors.Single().Code.Should().Be("integrations.webhook.url-refused");
        result.TypedErrors.Single().Target.Should().Be("url");
        _stored.Should().BeEmpty("a refused address must not leave a secret behind");
    }

    [Fact]
    public async Task Connect_RefusesTheEleventhWebhook_OfAWorkspace()
    {
        for (var i = 0; i < ConnectWebhookCommandHandler.MaxWebhooksPerWorkspace; i++) Seed(WorkspaceId, $"https://hooks.example.test/{i}");

        var result = await Connect().Handle(new ConnectWebhookCommand(WorkspaceId, "https://hooks.example.test/new"), default);

        result.Succeeded.Should().BeFalse();
        result.TypedErrors.Single().Code.Should().Be("integrations.webhook.limit-reached");
        _stored.Should().BeEmpty();
    }

    [Fact]
    public async Task TheLimit_CountsOnlyTheOwnWorkspace()
    {
        for (var i = 0; i < ConnectWebhookCommandHandler.MaxWebhooksPerWorkspace; i++) Seed(OtherWorkspaceId, $"https://hooks.example.test/{i}");

        var result = await Connect().Handle(new ConnectWebhookCommand(WorkspaceId, "https://hooks.example.test/new"), default);

        result.Succeeded.Should().BeTrue("another workspace's webhooks are not this workspace's quota");
    }

    [Fact]
    public async Task ARetryAfterALostResponse_IsRefused_NotASecondConnection()
    {
        await Connect().Handle(new ConnectWebhookCommand(WorkspaceId, "https://hooks.example.test/a"), default);
        await _context.SaveChangesAsync();

        var retry = await Connect().Handle(new ConnectWebhookCommand(WorkspaceId, "https://hooks.example.test/a"), default);

        retry.Succeeded.Should().BeFalse();
        retry.TypedErrors.Single().Code.Should().Be("integrations.webhook.already-connected");
        retry.TypedErrors.Single().Type.Should().Be(Notrelix.Application.Common.Models.ApplicationErrorType.Conflict);
        _stored.Should().ContainSingle("the refused retry stored no second secret");
        _context.IntegrationConnections.Count().Should().Be(1);
    }

    [Fact]
    public async Task TheSameAddress_CanBeConnectedAgain_AfterItWasDisconnected_AndInAnotherWorkspace()
    {
        var first = Seed(WorkspaceId, "https://hooks.example.test/a");
        Seed(OtherWorkspaceId, "https://hooks.example.test/b");
        await Disconnect().Handle(new DisconnectIntegrationCommand(WorkspaceId, first.Id), default);
        await _context.SaveChangesAsync();

        (await Connect().Handle(new ConnectWebhookCommand(WorkspaceId, "https://hooks.example.test/a"), default))
            .Succeeded.Should().BeTrue("a disconnected connection no longer holds its address");
        (await Connect().Handle(new ConnectWebhookCommand(WorkspaceId, "https://hooks.example.test/b"), default))
            .Succeeded.Should().BeTrue("an address connected in another workspace is not this workspace's");
    }

    // ── pause and resume ────────────────────────────────────────────────────

    [Fact]
    public async Task Pause_ThenResume_MovesTheStatus_AndABoundaryRepeatIsANoOp()
    {
        var connection = Seed(WorkspaceId);

        (await Pause().Handle(new PauseIntegrationCommand(WorkspaceId, connection.Id), default)).Data!.Status.Should().Be("paused");
        var pausedVersion = connection.Version;
        (await Pause().Handle(new PauseIntegrationCommand(WorkspaceId, connection.Id), default)).Data!.Status.Should().Be("paused");
        connection.Version.Should().Be(pausedVersion, "pausing a paused connection changes nothing");

        (await Resume().Handle(new ResumeIntegrationCommand(WorkspaceId, connection.Id), default)).Data!.Status.Should().Be("active");
        var activeVersion = connection.Version;
        (await Resume().Handle(new ResumeIntegrationCommand(WorkspaceId, connection.Id), default)).Data!.Status.Should().Be("active");
        connection.Version.Should().Be(activeVersion, "resuming an active connection changes nothing");
    }

    [Fact]
    public async Task Pause_Resume_Disconnect_OfAnotherWorkspacesConnection_AreNotFound_AndChangeNothing()
    {
        var foreign = Seed(OtherWorkspaceId);
        var version = foreign.Version;

        var pause = () => Pause().Handle(new PauseIntegrationCommand(WorkspaceId, foreign.Id), default);
        var resume = () => Resume().Handle(new ResumeIntegrationCommand(WorkspaceId, foreign.Id), default);
        var disconnect = () => Disconnect().Handle(new DisconnectIntegrationCommand(WorkspaceId, foreign.Id), default);

        await pause.Should().ThrowAsync<NotFoundException>();
        await resume.Should().ThrowAsync<NotFoundException>();
        await disconnect.Should().ThrowAsync<NotFoundException>();
        foreign.Status.Should().Be(IntegrationConnectionStatus.Active);
        foreign.Version.Should().Be(version);
    }

    [Fact]
    public async Task AnUnknownConnection_IsNotFound()
    {
        var act = () => Pause().Handle(new PauseIntegrationCommand(WorkspaceId, Guid.NewGuid()), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task AnExpiredConnection_CannotBePaused()
    {
        var connection = Seed(WorkspaceId);
        connection.MarkExpired(UserId, Now);
        await _context.SaveChangesAsync();

        var act = () => Pause().Handle(new PauseIntegrationCommand(WorkspaceId, connection.Id), default);

        await act.Should().ThrowAsync<Notrelix.Domain.Common.Exceptions.BusinessRuleException>();
        connection.Status.Should().Be(IntegrationConnectionStatus.Expired);
    }

    [Fact]
    public async Task ADisconnectedConnection_CannotBePausedOrResumed()
    {
        var connection = Seed(WorkspaceId);
        await Disconnect().Handle(new DisconnectIntegrationCommand(WorkspaceId, connection.Id), default);
        await _context.SaveChangesAsync();

        var pause = () => Pause().Handle(new PauseIntegrationCommand(WorkspaceId, connection.Id), default);
        var resume = () => Resume().Handle(new ResumeIntegrationCommand(WorkspaceId, connection.Id), default);

        await pause.Should().ThrowAsync<NotFoundException>();
        await resume.Should().ThrowAsync<NotFoundException>();
        connection.Status.Should().Be(IntegrationConnectionStatus.Revoked);
    }

    // ── disconnect ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Disconnect_RevokesTheConnection_AndTheListNoLongerShowsIt()
    {
        var connection = Seed(WorkspaceId);

        (await Disconnect().Handle(new DisconnectIntegrationCommand(WorkspaceId, connection.Id), default)).Succeeded.Should().BeTrue();
        await _context.SaveChangesAsync();

        connection.Status.Should().Be(IntegrationConnectionStatus.Revoked);
        var list = await new ListIntegrationsQueryHandler(_context, new Mock<IIntegrationProviderSettings>().Object, IntegrationBillingFacts.Allowing().Object, Mock.Of<ICurrentRequestContext>())
            .Handle(new ListIntegrationsQuery(WorkspaceId), default);
        list.Data!.Connections.Should().BeEmpty();
    }

    [Fact]
    public async Task Disconnect_Twice_IsANoOp_NotAnError_AndRaisesTheRevocationOnce()
    {
        var connection = Seed(WorkspaceId);
        ((Notrelix.Domain.Common.IHasDomainEvents)connection).ClearDomainEvents();

        (await Disconnect().Handle(new DisconnectIntegrationCommand(WorkspaceId, connection.Id), default)).Succeeded.Should().BeTrue();
        await _context.SaveChangesAsync();
        var version = connection.Version;
        (await Disconnect().Handle(new DisconnectIntegrationCommand(WorkspaceId, connection.Id), default)).Succeeded.Should().BeTrue(
            "a retry after a lost response must not turn into a 404");

        connection.Version.Should().Be(version);
        connection.DomainEvents.OfType<Notrelix.Domain.Integrations.Connections.Events.IntegrationConnectionRevokedDomainEvent>()
            .Should().ContainSingle("the secret cleanup fact is raised once");
    }
}
