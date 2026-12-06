using Microsoft.EntityFrameworkCore;
using Notrelix.Application.Features.Integrations.Execution;
using Notrelix.Domain.Governance.Permissions;
using Notrelix.Domain.Integrations.Connections;

namespace Notrelix.Application.Tests.Features.Integrations;

/// <summary>
/// An integration runs as the person who connected it, limited to that person's own permissions at run time
/// (lead decision 2026-12-06). If they lost access or left, the run is refused with a clear reason. The person who
/// triggered the run, or an admin who is allowed, never widens what the connector may do.
/// </summary>
public class IntegrationExecutionPrincipalTests : IDisposable
{
    private static readonly Guid WorkspaceId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid AccountId = Guid.Parse("66666666-7777-8888-9999-000000000000");
    private static readonly Guid Connector = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);
    private static readonly ResourceRef Item =
        ResourceRef.Create(ResourceKind.Create("work-management.board-item"), Guid.Parse("99999999-0000-0000-0000-000000000001"), WorkspaceId);

    /// <summary>Stands for the owning context's command (for example an item update): the decision asked for the connector.</summary>
    private sealed record WriteItem(ResourceRef Target) : IRequirePermission
    {
        public PermissionAction Action => PermissionAction.UpdateItem;
        public ResourceRef? Resource => Target;
    }

    private readonly TestIntegrationDbContext _context;
    private readonly Mock<IWorkspaceAccessResolver> _membership = new();
    private readonly Mock<IRequestDescriptorRegistry> _descriptors = new();
    private readonly Mock<IAccessFactsProvider> _facts = new();
    private readonly Mock<IAccessPolicyEvaluator> _policy = new();
    private readonly List<Guid> _evaluatedFor = [];

    public IntegrationExecutionPrincipalTests()
    {
        _context = new TestIntegrationDbContext(new DbContextOptionsBuilder<TestIntegrationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        _descriptors.Setup(d => d.GetRequired(It.IsAny<Type>())).Returns(Descriptor());
        _facts.Setup(f => f.ResolveAsync(It.IsAny<RequestDescriptor>(), It.IsAny<ExecutionContextSnapshot>(), It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((AccessFacts)null!);
        Membership(active: true);
    }

    public void Dispose() => _context.Dispose();

    private static RequestDescriptor Descriptor() => new(
        typeof(object), ApplicationRequestKind.Command, ApplicationPrincipalKind.Authenticated, ApplicationScopeKind.Workspace,
        ApplicationDataAccessKind.Write, new AccessRequirements(true, false, false, false), false, false);

    private void Membership(bool active) => _membership
        .Setup(m => m.ResolveAsync(WorkspaceId, Connector, It.IsAny<CancellationToken>()))
        .ReturnsAsync(new WorkspaceAccessSnapshot(AccountId, WorkspaceId, Connector, active, true, Role: active ? "Member" : null));

    /// <summary>The connector's own permission at run time: the engine answers for the person it is asked about.</summary>
    private void ConnectorMayWrite(bool mayWrite) => _policy
        .Setup(p => p.Evaluate(It.IsAny<RequestDescriptor>(), It.IsAny<ExecutionContextSnapshot>(), It.IsAny<AccessFacts>(), It.IsAny<object>()))
        .Returns((RequestDescriptor _, ExecutionContextSnapshot snapshot, AccessFacts _, object _) =>
        {
            _evaluatedFor.Add(snapshot.UserId!.Value);
            return snapshot.UserId == Connector && mayWrite
                ? AccessDecision.Allow()
                : AccessDecision.Deny(AccessDecisionKind.Forbidden, "not allowed");
        });

    private IntegrationConnection Connect(Guid? connectedBy = null, bool revoked = false)
    {
        var connection = IntegrationConnection.Create(AccountId, WorkspaceId, IntegrationProvider.Slack, connectedBy ?? Connector, Now);
        if (revoked) connection.Disconnect(Connector, Now);
        _context.IntegrationConnections.Add(connection);
        _context.SaveChanges();
        return connection;
    }

    private IntegrationExecutionPrincipal Principal() =>
        new(_context, _membership.Object, _descriptors.Object, _facts.Object, _policy.Object);

    [Fact]
    public async Task AnActiveConnector_WithThePermission_RunsAsThemselves()
    {
        var connection = Connect();
        ConnectorMayWrite(true);

        var decision = await Principal().AuthorizeAsync(WorkspaceId, connection.Id, new WriteItem(Item), default);

        decision.Succeeded.Should().BeTrue();
        decision.Data!.ConnectorUserId.Should().Be(Connector);
        _evaluatedFor.Should().ContainSingle().Which.Should().Be(Connector);
    }

    [Fact]
    public async Task ARemovedConnector_IsRefused_WithTheReasonTheyLeft_AndNothingIsEvaluated()
    {
        var connection = Connect();
        Membership(active: false);
        ConnectorMayWrite(true);

        var decision = await Principal().AuthorizeAsync(WorkspaceId, connection.Id, new WriteItem(Item), default);

        decision.Succeeded.Should().BeFalse();
        decision.TypedErrors.Single().Code.Should().Be(IntegrationExecutionPrincipal.ConnectorRemoved);
        decision.TypedErrors.Single().Message.Should().Contain("no longer");
        _evaluatedFor.Should().BeEmpty("a person who left holds no permission to check");
    }

    [Fact]
    public async Task ADowngradedConnector_CannotWriteWhereTheyCannot_EvenIfAnAdminTriggeredTheRun()
    {
        var connection = Connect();
        ConnectorMayWrite(false);

        var decision = await Principal().AuthorizeAsync(WorkspaceId, connection.Id, new WriteItem(Item), default);

        decision.Succeeded.Should().BeFalse();
        decision.TypedErrors.Single().Code.Should().Be(IntegrationExecutionPrincipal.ConnectorForbidden);
        _evaluatedFor.Should().OnlyContain(id => id == Connector, "the decision is the connector's, never the trigger's");
    }

    [Fact]
    public async Task ADisconnectedConnection_IsRefused()
    {
        var connection = Connect(revoked: true);
        ConnectorMayWrite(true);

        var decision = await Principal().AuthorizeAsync(WorkspaceId, connection.Id, new WriteItem(Item), default);

        decision.TypedErrors.Single().Code.Should().Be(IntegrationExecutionPrincipal.ConnectionNotUsable);
    }

    [Fact]
    public async Task APausedConnection_IsRefused()
    {
        var connection = Connect();
        connection.Pause(Connector, Now);
        _context.SaveChanges();
        ConnectorMayWrite(true);

        var decision = await Principal().AuthorizeAsync(WorkspaceId, connection.Id, new WriteItem(Item), default);

        decision.TypedErrors.Single().Code.Should().Be(IntegrationExecutionPrincipal.ConnectionNotUsable);
    }

    [Fact]
    public async Task AConnectionOfAnotherWorkspace_IsNotFound_NotRunnable()
    {
        var connection = Connect();
        ConnectorMayWrite(true);

        var decision = await Principal().AuthorizeAsync(Guid.NewGuid(), connection.Id, new WriteItem(Item), default);

        decision.TypedErrors.Single().Code.Should().Be(IntegrationExecutionPrincipal.ConnectionNotUsable);
        _evaluatedFor.Should().BeEmpty();
    }
}
