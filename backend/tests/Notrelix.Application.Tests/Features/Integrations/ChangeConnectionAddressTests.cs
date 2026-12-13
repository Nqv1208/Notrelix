using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Notrelix.Application.Common.Auditing;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Connections.Commands.ChangeConnectionAddress;
using Notrelix.Domain.Common.Auditing;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Application.Tests.Features.Integrations;

public class ChangeConnectionAddressTests : IDisposable
{
    private const string OldUrl = "https://hooks.example.test/old";
    private const string NewUrl = "https://hooks.example.test/new";
    private static readonly Guid WorkspaceId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid AccountId = Guid.Parse("66666666-7777-8888-9999-000000000000");
    private static readonly Guid UserId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);

    private readonly TestIntegrationDbContext _context;
    private readonly Mock<IWebhookTargetPolicy> _policy = new();
    private readonly Mock<IAuditService> _audit = new();
    private readonly FakeCurrentRequestContext _requestContext = new FakeCurrentRequestContext().AsUser(UserId);

    public ChangeConnectionAddressTests()
    {
        _context = new TestIntegrationDbContext(new DbContextOptionsBuilder<TestIntegrationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
        _policy.Setup(p => p.Validate(It.IsAny<string>())).Returns((string?)null);
    }

    public void Dispose() => _context.Dispose();

    private IntegrationConnection AddWebhook(string url = OldUrl, IntegrationConnectionStatus status = IntegrationConnectionStatus.Active)
    {
        var connection = IntegrationConnection.Create(
            AccountId, WorkspaceId, IntegrationProvider.Webhook, UserId, Now, targetUrl: url);
        connection.RotateSecret("1", SecretRef.Create("ref-1"), UserId, Now);
        if (status == IntegrationConnectionStatus.Paused) connection.Pause(UserId, Now);
        _context.IntegrationConnections.Add(connection);
        _context.SaveChanges();
        return connection;
    }

    private ChangeConnectionAddressCommandHandler CreateHandler() =>
        new(_context, _policy.Object, _requestContext, FakeDateTimeProvider.WithFixedTime(Now.AddMinutes(1)), _audit.Object);

    [Theory]
    [InlineData(IntegrationConnectionStatus.Active)]
    [InlineData(IntegrationConnectionStatus.Paused)]
    public async Task Change_MovesTheAddress_AndKeepsTheSecretAndTheStatus(IntegrationConnectionStatus status)
    {
        var connection = AddWebhook(status: status);
        var version = connection.Version;

        var result = await CreateHandler().Handle(new ChangeConnectionAddressCommand(WorkspaceId, connection.Id, $" {NewUrl} ", version), default);

        result.Succeeded.Should().BeTrue();
        connection.TargetUrl.Should().Be(NewUrl);
        connection.Status.Should().Be(status);
        connection.CurrentSecretVersion.Should().Be("1");
        connection.CurrentSecretRef!.Value.Should().Be("ref-1");
        connection.Version.Should().BeGreaterThan(version);
    }

    [Fact]
    public async Task TheNewAddress_GoesThroughTheSameAddressPolicy_AndARefusedOneChangesNothing()
    {
        var connection = AddWebhook();
        _policy.Setup(p => p.Validate("http://169.254.169.254/")).Returns("The address points to a network the webhook may not reach.");

        var result = await CreateHandler().Handle(
            new ChangeConnectionAddressCommand(WorkspaceId, connection.Id, "http://169.254.169.254/", connection.Version), default);

        result.Succeeded.Should().BeFalse();
        result.TypedErrors.Should().ContainSingle(e => e.Code == "integrations.webhook.url-refused" && e.Target == "url");
        connection.TargetUrl.Should().Be(OldUrl);
        _audit.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task TheSameAddress_IsANoOp_WithNoVersionBumpAndNoAuditRow()
    {
        var connection = AddWebhook();
        var version = connection.Version;

        var result = await CreateHandler().Handle(new ChangeConnectionAddressCommand(WorkspaceId, connection.Id, OldUrl, version), default);

        result.Succeeded.Should().BeTrue();
        connection.Version.Should().Be(version);
        _audit.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AnAddressAnotherLiveWebhookHas_IsRefusedAsAConflict()
    {
        var connection = AddWebhook();
        AddWebhook(NewUrl);

        var result = await CreateHandler().Handle(new ChangeConnectionAddressCommand(WorkspaceId, connection.Id, NewUrl, connection.Version), default);

        result.Succeeded.Should().BeFalse();
        result.TypedErrors.Should().ContainSingle(e => e.Code == "integrations.webhook.already-connected");
        connection.TargetUrl.Should().Be(OldUrl);
    }

    [Fact]
    public async Task ADisconnectedWebhooksAddress_CanBeTaken()
    {
        var connection = AddWebhook();
        var gone = AddWebhook(NewUrl);
        gone.Disconnect(UserId, Now);
        await _context.SaveChangesAsync();

        var result = await CreateHandler().Handle(new ChangeConnectionAddressCommand(WorkspaceId, connection.Id, NewUrl, connection.Version), default);

        result.Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task AuditRow_NamesTheConnection_AndNeverTheAddressOrTheSecret()
    {
        var connection = AddWebhook();

        await CreateHandler().Handle(new ChangeConnectionAddressCommand(WorkspaceId, connection.Id, NewUrl, connection.Version), default);

        _audit.Verify(a => a.RecordAsync(
            WorkspaceId,
            UserId,
            "IntegrationAddressChanged",
            It.IsAny<ResourceRef>(),
            It.IsAny<AuditMetadata>(),
            AuditSeverity.Info,
            It.IsAny<string>(),
            It.IsAny<string>(),
            It.IsAny<CancellationToken>(),
            It.IsAny<AuditChange?>()), Times.Once);
        var recorded = JsonSerializer.Serialize(_audit.Invocations.Single().Arguments.Last());
        recorded.Should().NotContain("hooks.example.test").And.NotContain("ref-1");
    }

    [Fact]
    public async Task AConnectionThatIsNotAnActiveOrPausedWebhook_IsRefused()
    {
        var connection = AddWebhook();
        connection.MarkError("boom", UserId, Now);
        await _context.SaveChangesAsync();

        var result = await CreateHandler().Handle(new ChangeConnectionAddressCommand(WorkspaceId, connection.Id, NewUrl, connection.Version), default);

        result.Succeeded.Should().BeFalse();
        result.TypedErrors.Should().ContainSingle(e => e.Code == "integrations.webhook.address.connection-state");
        connection.TargetUrl.Should().Be(OldUrl);
    }

    [Fact]
    public async Task ARevokedOrMadeUpConnection_IsNotFound()
    {
        var connection = AddWebhook();
        connection.Disconnect(UserId, Now);
        await _context.SaveChangesAsync();

        var revoked = () => CreateHandler().Handle(new ChangeConnectionAddressCommand(WorkspaceId, connection.Id, NewUrl, 1), default);
        var madeUp = () => CreateHandler().Handle(new ChangeConnectionAddressCommand(WorkspaceId, Guid.CreateVersion7(), NewUrl, 1), default);

        await revoked.Should().ThrowAsync<NotFoundException>();
        await madeUp.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task AConnectionOfAnotherWorkspace_IsNotFound()
    {
        var connection = AddWebhook();

        var act = () => CreateHandler().Handle(
            new ChangeConnectionAddressCommand(Guid.CreateVersion7(), connection.Id, NewUrl, connection.Version), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Validator_RequiresAPositiveExpectedVersion(long expectedVersion)
    {
        new ChangeConnectionAddressCommandValidator()
            .Validate(new ChangeConnectionAddressCommand(WorkspaceId, Guid.NewGuid(), NewUrl, expectedVersion))
            .IsValid.Should().BeFalse();
    }
}
