using Notrelix.Application.Features.Analytics.Abstractions;
using Notrelix.Application.Features.Analytics.Dashboards.Commands.StartDashboardExport;
using Notrelix.Application.Features.Analytics.Dashboards.Exports;
using Notrelix.Domain.Governance.Permissions;

namespace Notrelix.Application.Tests.Features.Analytics;

public class DashboardExportJobTests
{
    private static readonly Guid WorkspaceId = Guid.Parse("0196a1b2-0000-7000-8000-000000000002");
    private static readonly Guid DashboardId = Guid.Parse("0196a1b2-0000-7000-8000-000000000003");
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 8, 0, 0, TimeSpan.Zero);

    private static DashboardExportJob Job(string status, DateTimeOffset? expiresAt = null, string? key = "k") => new()
    {
        Id = Guid.NewGuid(),
        WorkspaceId = WorkspaceId,
        DashboardId = DashboardId,
        RequestedBy = Guid.NewGuid(),
        Status = status,
        StorageKey = key,
        ExpiresAt = expiresAt,
        CreatedAt = Now,
    };

    [Theory]
    [InlineData(DashboardExportStatus.Queued)]
    [InlineData(DashboardExportStatus.Running)]
    [InlineData(DashboardExportStatus.Failed)]
    public void A_job_that_is_not_completed_keeps_its_state_and_has_no_download(string status)
    {
        var dto = DashboardExportDto.From(Job(status, Now.AddHours(1)), Now);

        Assert.Equal(status, dto.Status);
        Assert.Null(dto.DownloadPath);
    }

    [Fact]
    public void A_completed_job_inside_its_day_offers_the_authorized_download_route()
    {
        var job = Job(DashboardExportStatus.Completed, Now.AddHours(1));

        var dto = DashboardExportDto.From(job, Now);

        Assert.Equal(DashboardExportStatus.Completed, dto.Status);
        Assert.Equal($"/api/v1/workspaces/{WorkspaceId}/dashboards/{DashboardId}/exports/{job.Id}/content", dto.DownloadPath);
    }

    [Fact]
    public void A_completed_job_past_its_expiry_reads_as_expired_before_the_sweep_runs()
    {
        var job = Job(DashboardExportStatus.Completed, Now.AddSeconds(-1));

        Assert.Equal(DashboardExportStatus.Expired, job.StatusAt(Now));
        Assert.False(job.IsDownloadableAt(Now));
        Assert.Null(DashboardExportDto.From(job, Now).DownloadPath);
    }

    [Fact]
    public void Only_csv_is_accepted_and_any_member_may_start_an_idempotent_job()
    {
        var validator = new StartDashboardExportCommandValidator();

        Assert.True(validator.Validate(new StartDashboardExportCommand(WorkspaceId, DashboardId, "csv")).IsValid);
        Assert.True(validator.Validate(new StartDashboardExportCommand(WorkspaceId, DashboardId, "CSV")).IsValid);
        Assert.False(validator.Validate(new StartDashboardExportCommand(WorkspaceId, DashboardId, "pdf")).IsValid);

        var command = new StartDashboardExportCommand(WorkspaceId, DashboardId, "csv");
        Assert.Equal(PermissionAction.ViewWorkspace, ((IRequirePermission)command).Action);
        Assert.IsAssignableFrom<IIdempotentRequest>(command);
    }
}
