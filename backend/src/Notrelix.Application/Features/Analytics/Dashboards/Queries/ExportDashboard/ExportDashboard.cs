using System.Text;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Analytics.Dashboards.DTOs;
using Notrelix.Application.Features.Analytics.Dashboards.Queries.GetDashboard;
using Notrelix.Application.Features.Analytics.Dashboards.Services;

namespace Notrelix.Application.Features.Analytics.Dashboards.Queries.ExportDashboard;

/// <summary>
/// Exports one dashboard as a CSV file. The file is built from the same opening of the dashboard the screen gets
/// (<see cref="GetDashboardQueryHandler"/>), so it has the same permission, the same NotFound for a dashboard the caller
/// may not open, and never a figure over a board the caller may not read. Capped at <see cref="DashboardCsv.MaxRows"/> rows.
/// </summary>
public sealed record ExportDashboardQuery(Guid WorkspaceId, Guid DashboardId, string Format)
    : IQuery<Result<DashboardExportFileDto>>, IReadRequest, IWorkspaceRequest, IAuthenticatedRequest, IRequirePermission
{
    public const string Csv = "csv";

    public PermissionAction Action => PermissionAction.ViewWorkspace;
    public ResourceRef? Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
}

public sealed record DashboardExportFileDto(string FileName, string ContentType, byte[] Content);

public sealed class ExportDashboardQueryHandler : IRequestHandler<ExportDashboardQuery, Result<DashboardExportFileDto>>
{
    private readonly GetDashboardQueryHandler _open;

    public ExportDashboardQueryHandler(GetDashboardQueryHandler open) => _open = open;

    public async Task<Result<DashboardExportFileDto>> Handle(ExportDashboardQuery request, CancellationToken cancellationToken)
    {
        var opened = await _open.Handle(new GetDashboardQuery(request.WorkspaceId, request.DashboardId), cancellationToken);
        if (!opened.Succeeded) return Result<DashboardExportFileDto>.Failure(opened.Errors);
        var dashboard = opened.Data!;
        return Result<DashboardExportFileDto>.Success(new DashboardExportFileDto(
            FileNameOf(dashboard),
            "text/csv; charset=utf-8",
            DashboardCsv.Compose(dashboard)));
    }

    private static string FileNameOf(DashboardDetailDto dashboard)
    {
        var name = new StringBuilder();
        foreach (var c in dashboard.Name.Trim())
            name.Append(char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' ? c : '-');
        var stem = name.ToString().Trim();
        return (stem.Length == 0 ? "dashboard" : stem.Length > 80 ? stem[..80] : stem) + ".csv";
    }
}
