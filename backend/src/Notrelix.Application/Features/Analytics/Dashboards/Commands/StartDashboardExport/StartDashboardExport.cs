using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Analytics.Abstractions;
using Notrelix.Application.Features.Analytics.Dashboards.Exports;
using Notrelix.Application.Features.Analytics.Dashboards.Services;

namespace Notrelix.Application.Features.Analytics.Dashboards.Commands.StartDashboardExport;

/// <summary>
/// Asks for a file of one dashboard to be built in the background. Any member who may open the dashboard may ask (a dashboard the
/// caller may not open, and one that does not exist, are the same NotFound). The request is stored as a queued job and a worker
/// builds the file as the person who asked would see the dashboard; the answer is the job, to poll. A retry under the same
/// Idempotency-Key returns the first job and starts nothing.
/// </summary>
[IdempotencyOperation("analytics.dashboard.start-export.v1")]
public record StartDashboardExportCommand(Guid WorkspaceId, Guid DashboardId, string Format)
    : ICommand<Result<DashboardExportDto>>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission, IRequireVerifiedEmail, IIdempotentRequest
{
    public const string Csv = "csv";

    Guid IWorkspaceRequest.WorkspaceId => WorkspaceId;
    PermissionAction IRequirePermission.Action => PermissionAction.ViewWorkspace;
    ResourceRef IRequirePermission.Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
}

public class StartDashboardExportCommandValidator : AbstractValidator<StartDashboardExportCommand>
{
    public StartDashboardExportCommandValidator()
    {
        RuleFor(x => x.WorkspaceId).NotEmpty();
        RuleFor(x => x.DashboardId).NotEmpty();
        RuleFor(x => x.Format).Must(f => string.Equals(f, StartDashboardExportCommand.Csv, StringComparison.OrdinalIgnoreCase))
            .WithMessage("Only csv is available for a dashboard.");
    }
}

public class StartDashboardExportCommandHandler : IRequestHandler<StartDashboardExportCommand, Result<DashboardExportDto>>
{
    private readonly IReportingDbContext _context;
    private readonly IDashboardExportJobs _jobs;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _clock;

    public StartDashboardExportCommandHandler(
        IReportingDbContext context, IDashboardExportJobs jobs, ICurrentRequestContext requestContext, IDateTimeProvider clock)
    {
        _context = context;
        _jobs = jobs;
        _requestContext = requestContext;
        _clock = clock;
    }

    public async Task<Result<DashboardExportDto>> Handle(StartDashboardExportCommand request, CancellationToken cancellationToken)
    {
        var userId = _requestContext.UserId;
        var openable = await DashboardOwnership.OpenableBy(_context, request.WorkspaceId, userId)
            .AnyAsync(d => d.Id == request.DashboardId, cancellationToken);
        if (!openable) throw DashboardOwnership.NotFound(request.DashboardId);

        var now = _clock.UtcNow;
        var job = new DashboardExportJob
        {
            Id = Guid.NewGuid(),
            WorkspaceId = request.WorkspaceId,
            DashboardId = request.DashboardId,
            RequestedBy = userId,
            Format = StartDashboardExportCommand.Csv,
            CreatedAt = now,
        };
        _jobs.Add(job);
        return Result<DashboardExportDto>.Success(DashboardExportDto.From(job, now));
    }
}
