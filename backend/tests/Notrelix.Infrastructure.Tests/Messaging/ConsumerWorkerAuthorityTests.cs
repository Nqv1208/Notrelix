using Microsoft.Extensions.Logging.Abstractions;
using MassTransit;
using Notrelix.Application.Events.Workspaces;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Messaging;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Infrastructure.Tests.Messaging;

/// <summary>
/// UC-PLT-B02 and UC-PLT-C03: a consumed message runs as the worker login, under the tenant its own envelope
/// names, and a failed attempt leaves no tenant or principal behind for the retry to inherit.
/// </summary>
public class ConsumerWorkerAuthorityTests
{
    private const string App = "Host=db;Database=notrelix;Username=app;Password=a";
    private const string Worker = "Host=db;Database=notrelix;Username=worker;Password=w";
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 0, 0, 0, TimeSpan.Zero);

    private static DatabasePrincipal Principal() => new(new DatabaseConnectionStrings(App, Worker, false, "Host=db;Username=op"));

    private static ConsumeContext<WorkspaceMemberAddedIntegrationEvent> Context(WorkspaceMemberAddedIntegrationEvent message)
    {
        var context = new Mock<ConsumeContext<WorkspaceMemberAddedIntegrationEvent>>();
        context.SetupGet(c => c.Message).Returns(message);
        return context.Object;
    }

    private static WorkspaceMemberAddedIntegrationEvent MemberAdded(Guid account, Guid workspace, Guid user) =>
        new(Guid.CreateVersion7(), account, workspace, user, "Member", Guid.CreateVersion7(), user, null, Now);

    [Fact]
    public async Task TheWorkerFilter_SwitchesTheScopeToTheWorker_BeforeTheNextFilterRuns()
    {
        var principal = Principal();
        var seen = (DatabasePrincipalKind?)null;
        var pipe = new Mock<IPipe<ConsumeContext<WorkspaceMemberAddedIntegrationEvent>>>();
        pipe.Setup(p => p.Send(It.IsAny<ConsumeContext<WorkspaceMemberAddedIntegrationEvent>>()))
            .Callback(() => seen = principal.Kind)
            .Returns(Task.CompletedTask);

        await new WorkerPrincipalConsumeFilter<WorkspaceMemberAddedIntegrationEvent>(principal)
            .Send(Context(MemberAdded(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid())), pipe.Object);

        seen.Should().Be(DatabasePrincipalKind.Worker);
        principal.ResolveConnectionString().Should().Be(Worker, "the consume scope's context connects as the worker login");
    }

    [Fact]
    public async Task TheWorkerFilter_RefusesAScopeThatAlreadyConnectedAsTheApplication_AndRunsNothing()
    {
        var principal = Principal();
        principal.ResolveConnectionString();
        var pipe = new Mock<IPipe<ConsumeContext<WorkspaceMemberAddedIntegrationEvent>>>();

        var act = () => new WorkerPrincipalConsumeFilter<WorkspaceMemberAddedIntegrationEvent>(principal)
            .Send(Context(MemberAdded(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid())), pipe.Object);

        await act.Should().ThrowAsync<InvalidOperationException>();
        pipe.Verify(p => p.Send(It.IsAny<ConsumeContext<WorkspaceMemberAddedIntegrationEvent>>()), Times.Never);
        principal.IsWorker.Should().BeFalse("a late filter never grants the worker login to an application connection");
    }

    [Fact]
    public async Task TheWorkerFilter_NeverTurnsAnOperatorScopeIntoTheWorker()
    {
        var principal = Principal();
        principal.UseOperator();
        var pipe = new Mock<IPipe<ConsumeContext<WorkspaceMemberAddedIntegrationEvent>>>();

        var act = () => new WorkerPrincipalConsumeFilter<WorkspaceMemberAddedIntegrationEvent>(principal)
            .Send(Context(MemberAdded(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid())), pipe.Object);

        await act.Should().ThrowAsync<InvalidOperationException>();
        principal.IsOperator.Should().BeTrue();
    }

    [Fact]
    public async Task AFailedAttempt_LeavesNoTenant_AndTheRetryRestoresOnlyWhatItsOwnEnvelopeNames()
    {
        var tenant = new FakeCurrentTenantContext();
        var filter = new TenantContextConsumeFilter<WorkspaceMemberAddedIntegrationEvent>(
            tenant, NullLogger<TenantContextConsumeFilter<WorkspaceMemberAddedIntegrationEvent>>.Instance);
        var accountA = Guid.NewGuid();
        var workspaceA = Guid.NewGuid();
        var removedMember = Guid.NewGuid();
        var first = MemberAdded(accountA, workspaceA, removedMember);

        var failing = new Mock<IPipe<ConsumeContext<WorkspaceMemberAddedIntegrationEvent>>>();
        failing.Setup(p => p.Send(It.IsAny<ConsumeContext<WorkspaceMemberAddedIntegrationEvent>>()))
            .ThrowsAsync(new TimeoutException("handler failed"));
        var firstAttempt = () => filter.Send(Context(first), failing.Object);

        await firstAttempt.Should().ThrowAsync<TimeoutException>();
        tenant.IsResolved.Should().BeFalse("a failed attempt must not leave its tenant for the next message of the scope");
        tenant.UserId.Should().BeNull();

        (Guid? Account, Guid? Workspace, Guid? User) retryTenant = default;
        var ok = new Mock<IPipe<ConsumeContext<WorkspaceMemberAddedIntegrationEvent>>>();
        ok.Setup(p => p.Send(It.IsAny<ConsumeContext<WorkspaceMemberAddedIntegrationEvent>>()))
            .Callback(() => retryTenant = (tenant.AccountId, tenant.WorkspaceId, tenant.UserId))
            .Returns(Task.CompletedTask);
        await filter.Send(Context(first), ok.Object);

        retryTenant.Should().Be((accountA, workspaceA, removedMember), "the retry rebuilds the tenant from the envelope, not from the failed attempt");
        tenant.IsResolved.Should().BeFalse();
    }
}
