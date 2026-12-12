using Notrelix.Application.Common.Auditing;
using Notrelix.Application.Common.Tenancy;
using Notrelix.Domain.Common.Auditing;
using Notrelix.Application.Features.WorkManagement.Transfer;

namespace Notrelix.Application.Tests.Features.WorkManagement.Transfer;

/// <summary>
/// UC-GOV-E10: a request for a board export is on the workspace's audit log with what was asked for, and a refused
/// request (a Guest) leaves no job and no entry.
/// </summary>
public class BoardExportAuditTests : WorkManagementHandlerTestBase
{
    private readonly Mock<IBoardTransferJobs> _jobs = new();
    private readonly Mock<IWorkspaceAccessResolver> _access = new();
    private readonly Mock<IAuditService> _audit = new();

    private CreateBoardExportCommandHandler Handler(bool guest)
    {
        _access.Setup(a => a.ResolveAsync(TestWorkspaceId, TestUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WorkspaceAccessSnapshot(TestAccountId, TestWorkspaceId, TestUserId, CanAccess: true, IsWorkspaceActive: true, IsGuest: guest));
        return new CreateBoardExportCommandHandler(
            DbContextMock.Object, _jobs.Object, _access.Object, Mock.Of<ITransferProgress>(), RequestContextMock.Object,
            DateTimeProviderMock.Object, _audit.Object);
    }

    [Fact]
    public async Task AnExportRequest_IsAuditedInTheBoardsWorkspace_WithTheFormatAndScope()
    {
        var board = CreateBoard();
        SetupBoards(board);

        await Handler(guest: false).Handle(
            new CreateBoardExportCommand(board.Id, "csv", BoardExportBuilder.ScopeAll, null, null, "en"), CancellationToken.None);

        _audit.Verify(a => a.RecordAsync(
            TestWorkspaceId, TestUserId, CreateBoardExportCommandHandler.ExportAction,
            It.Is<ResourceRef>(r => r.ResourceId == board.Id), It.IsAny<AuditMetadata>(), It.IsAny<AuditSeverity>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>(),
            It.Is<AuditChange?>(c => c != null && c.After != null && c.After.ToString()!.Contains("csv"))), Times.Once);
    }

    [Fact]
    public async Task AGuestRequest_IsRefused_AndLeavesNoJobAndNoAuditEntry()
    {
        var board = CreateBoard();
        SetupBoards(board);

        var act = () => Handler(guest: true).Handle(
            new CreateBoardExportCommand(board.Id, "csv", BoardExportBuilder.ScopeAll, null, null, "en"), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenException>();
        _jobs.Verify(j => j.Add(It.IsAny<TransferJob>()), Times.Never);
        _audit.VerifyNoOtherCalls();
    }
}
