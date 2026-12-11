using DomainRuleException = Notrelix.Domain.Common.Exceptions.BusinessRuleException;
using Notrelix.Application.Common.Auditing;
using Notrelix.Application.Features.Workspaces.Audit;
using Notrelix.Application.Features.Workspaces.Settings.Commands.UpdateApiTokenPolicy;
using Notrelix.Domain.Common.Auditing;
using Notrelix.Domain.Workspaces;

namespace Notrelix.Application.Tests.Features.Workspaces.Settings.Commands;

public class UpdateApiTokenPolicyCommandHandlerTests : WorkspaceHandlerTestBase
{
    private readonly Mock<IAuditService> _audit = new();

    private UpdateApiTokenPolicyCommandHandler CreateSut() => new(
        DbContextMock.Object, RequestContextMock.Object, DateTimeProviderMock.Object, _audit.Object);

    private void VerifyAudit(AuditSeverity severity, Times times) => _audit.Verify(a => a.RecordAsync(
        It.IsAny<Guid>(), It.IsAny<Guid>(), WorkspaceChangeAudit.WorkspaceApiTokenPolicyChanged, It.IsAny<ResourceRef>(), It.IsAny<AuditMetadata>(),
        severity, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>(), It.IsAny<AuditChange?>()), times);

    [Fact]
    public async Task Handle_WhenOwnerSetsACap_StoresItAndRecordsOneInfoAuditFact()
    {
        var workspace = CreateWorkspace();
        SetupWorkspaces(workspace);

        var result = await CreateSut().Handle(new UpdateApiTokenPolicyCommand(workspace.Id, 90, 1), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        workspace.Settings.ApiTokenMaxLifetimeDays.Should().Be(90);
        workspace.Version.Should().Be(2);
        VerifyAudit(AuditSeverity.Info, Times.Once());
    }

    [Fact]
    public async Task Handle_WhenTheCapIsRemoved_RecordsAWarningAuditFact()
    {
        var workspace = CreateWorkspace();
        workspace.UpdateSettings(workspace.Settings.WithApiTokenMaxLifetimeDays(90), TestUserId, TestNow);
        SetupWorkspaces(workspace);

        await CreateSut().Handle(new UpdateApiTokenPolicyCommand(workspace.Id, null, 2), CancellationToken.None);

        workspace.Settings.ApiTokenMaxLifetimeDays.Should().BeNull();
        VerifyAudit(AuditSeverity.Warning, Times.Once());
    }

    [Fact]
    public async Task Handle_WhenTheCapIsTightened_RecordsAnInfoAuditFact()
    {
        var workspace = CreateWorkspace();
        workspace.UpdateSettings(workspace.Settings.WithApiTokenMaxLifetimeDays(90), TestUserId, TestNow);
        SetupWorkspaces(workspace);

        await CreateSut().Handle(new UpdateApiTokenPolicyCommand(workspace.Id, 30, 2), CancellationToken.None);

        workspace.Settings.ApiTokenMaxLifetimeDays.Should().Be(30);
        VerifyAudit(AuditSeverity.Info, Times.Once());
        VerifyAudit(AuditSeverity.Warning, Times.Never());
    }

    [Fact]
    public async Task Handle_WhenTheCapDoesNotChange_RecordsNoAuditFact()
    {
        var workspace = CreateWorkspace();
        SetupWorkspaces(workspace);

        await CreateSut().Handle(new UpdateApiTokenPolicyCommand(workspace.Id, null, 1), CancellationToken.None);

        workspace.Version.Should().Be(1, "a no-op write does not bump the version");
        VerifyAudit(AuditSeverity.Info, Times.Never());
        VerifyAudit(AuditSeverity.Warning, Times.Never());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(366)]
    public async Task Handle_WithCapOutsideOneToThreeSixtyFive_IsRejectedAndChangesNothing(int days)
    {
        var workspace = CreateWorkspace();
        SetupWorkspaces(workspace);

        Func<Task> act = () => CreateSut().Handle(new UpdateApiTokenPolicyCommand(workspace.Id, days, 1), CancellationToken.None);

        (await act.Should().ThrowAsync<DomainRuleException>()).Which.RuleCode
            .Should().Be(WorkspaceRuleCodes.Workspaces_Settings_ApiTokenMaxLifetimeDaysOutOfRange);
        workspace.Settings.ApiTokenMaxLifetimeDays.Should().BeNull();
        workspace.Version.Should().Be(1);
        VerifyAudit(AuditSeverity.Info, Times.Never());
    }

    [Fact]
    public async Task Handle_WhenWorkspaceNotFound_ThrowsNotFoundException()
    {
        SetupWorkspaces();

        Func<Task> act = () => CreateSut().Handle(new UpdateApiTokenPolicyCommand(TestWorkspaceId, 30, 1), CancellationToken.None);

        await act.Should().ThrowAsync<Notrelix.Application.Common.Exceptions.NotFoundException>();
    }
}
