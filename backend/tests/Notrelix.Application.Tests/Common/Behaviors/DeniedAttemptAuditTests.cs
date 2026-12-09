using Notrelix.Application.Common.Auditing;
using Notrelix.Application.Common.Diagnostics;
using Notrelix.Domain.Governance.Permissions;

namespace Notrelix.Application.Tests.Common.Behaviors;

/// <summary>
/// A refused attempt at a governed action is recorded once, by the pipeline, before the refusal is thrown;
/// an ordinary refusal is not recorded; the refusal itself is the same whether or not the record is written.
/// </summary>
public sealed class DeniedAttemptAuditTests
{
    private static readonly Guid Workspace = Guid.NewGuid();
    private static readonly Guid Actor = Guid.NewGuid();

    private sealed record GovernedRequest : IRequest<string>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission
    {
        public Guid WorkspaceId => Workspace;
        public PermissionAction Action => PermissionAction.ManageApiTokens;
        public ResourceRef? Resource => null;
    }

    private sealed record OrdinaryRequest : IRequest<string>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission
    {
        public Guid WorkspaceId => Workspace;
        public PermissionAction Action => PermissionAction.ManageWorkspaceSettings;
        public ResourceRef? Resource => null;
    }

    [Fact]
    public async Task GovernedDenial_IsRecordedOnceWithTheActorWorkspaceAndAction_AndTheRefusalIsForbidden()
    {
        var recorder = new RecordingDeniedAttempts();
        var behavior = Create<GovernedRequest>(recorder);

        var act = () => behavior.Handle(new GovernedRequest(), _ => Task.FromResult("ran"), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenException>();
        recorder.Attempts.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            WorkspaceId = Workspace,
            ActorUserId = Actor,
            Action = "ManageApiTokens",
        }, options => options.ExcludingMissingMembers());
    }

    [Fact]
    public async Task OrdinaryDenial_IsNotRecorded()
    {
        var recorder = new RecordingDeniedAttempts();
        var behavior = Create<OrdinaryRequest>(recorder);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            behavior.Handle(new OrdinaryRequest(), _ => Task.FromResult("ran"), CancellationToken.None));

        recorder.Attempts.Should().BeEmpty();
    }

    [Fact]
    public async Task AFailingRecorder_DoesNotChangeTheRefusal()
    {
        var behavior = Create<GovernedRequest>(new ThrowingRecorder());

        var act = () => behavior.Handle(new GovernedRequest(), _ => Task.FromResult("ran"), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    private static AccessControlBehavior<TRequest, string> Create<TRequest>(IDeniedAttemptRecorder recorder)
        where TRequest : IRequest<string>
    {
        var descriptor = RequestDescriptorValidator.Create(typeof(TRequest));
        var descriptors = new Mock<IRequestDescriptorRegistry>();
        descriptors.Setup(r => r.GetRequired(typeof(TRequest))).Returns(descriptor);
        var context = new Mock<IExecutionContextReader>();
        context.SetupGet(r => r.Snapshot).Returns(new ExecutionContextSnapshot(
            Actor, Guid.NewGuid(), Workspace, null,
            descriptor.Principal, descriptor.Scope, Guid.NewGuid().ToString("D")));

        // A Workspace Member with no grant for the action: the baseline refuses it.
        var provider = new Mock<IAccessFactsProvider>();
        provider.Setup(p => p.ResolveAsync(
                It.IsAny<RequestDescriptor>(), It.IsAny<ExecutionContextSnapshot>(),
                It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AccessFacts(true, true, true, "Member", true, "Member", false, null, null, false,
                [], false, false, null, null));

        return new AccessControlBehavior<TRequest, string>(
            descriptors.Object,
            context.Object,
            provider.Object,
            new AccessPolicyEngine(),
            new PipelineMetrics(),
            recorder,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<AccessControlBehavior<TRequest, string>>.Instance);
    }

    private sealed class ThrowingRecorder : IDeniedAttemptRecorder
    {
        public Task RecordAsync(DeniedAttempt attempt, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("audit store is down");
    }
}
