using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Analytics.Abstractions;
using Notrelix.Application.Features.Analytics.Dashboards.Services;
using Notrelix.Application.Features.Workspaces.Public.Members;
using Notrelix.Domain.Analytics.Dashboards;
using Notrelix.Domain.Analytics.Schedules;

namespace Notrelix.Application.Features.Analytics.Schedules.Commands.CreateReportSchedule;

/// <summary>
/// The owner of a dashboard schedules it: daily, weekly or monthly, for 1 to 20 recipients who are active members of the Workspace.
/// A dashboard that is still private to its owner can be scheduled for the owner alone, because nobody else may open it. At each slot
/// a file is cut per recipient as that recipient may read the dashboard at that moment. At most 5 schedules per dashboard. A retry
/// under the same Idempotency-Key returns the first schedule.
/// </summary>
[IdempotencyOperation("analytics.dashboard.create-schedule.v1")]
public sealed record CreateReportScheduleCommand(Guid WorkspaceId, Guid DashboardId, string Cadence, IReadOnlyList<Guid> RecipientUserIds)
    : ICommand<Result<ReportScheduleDto>>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission, IRequireVerifiedEmail, IIdempotentRequest
{
    public const int MaxPerDashboard = 5;

    Guid IWorkspaceRequest.WorkspaceId => WorkspaceId;
    PermissionAction IRequirePermission.Action => PermissionAction.ViewWorkspace;
    ResourceRef IRequirePermission.Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
}

public sealed class CreateReportScheduleCommandValidator : AbstractValidator<CreateReportScheduleCommand>
{
    public CreateReportScheduleCommandValidator()
    {
        RuleFor(x => x.WorkspaceId).NotEmpty();
        RuleFor(x => x.DashboardId).NotEmpty();
        RuleFor(x => x.Cadence).Must(c => Enum.TryParse<ReportCadence>(c, true, out var parsed) && Enum.IsDefined(parsed))
            .WithMessage("The cadence is daily, weekly or monthly.");
        RuleFor(x => x.RecipientUserIds)
            .Must(r => r is { Count: > 0 and <= ReportSchedule.MaxRecipients } && r.All(id => id != Guid.Empty))
            .WithMessage($"A schedule has 1 to {ReportSchedule.MaxRecipients} recipients.");
    }
}

public sealed class CreateReportScheduleCommandHandler : IRequestHandler<CreateReportScheduleCommand, Result<ReportScheduleDto>>
{
    private readonly IReportingDbContext _context;
    private readonly IWorkspaceMemberFacts _members;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _clock;

    public CreateReportScheduleCommandHandler(
        IReportingDbContext context, IWorkspaceMemberFacts members, ICurrentRequestContext requestContext, IDateTimeProvider clock)
    {
        _context = context;
        _members = members;
        _requestContext = requestContext;
        _clock = clock;
    }

    public async Task<Result<ReportScheduleDto>> Handle(CreateReportScheduleCommand request, CancellationToken cancellationToken)
    {
        var userId = _requestContext.UserId;
        var dashboard = await DashboardOwnership.OwnedBy(_context, request.WorkspaceId, userId)
            .FirstOrDefaultAsync(d => d.Id == request.DashboardId, cancellationToken)
            ?? throw DashboardOwnership.NotFound(request.DashboardId);
        if (dashboard.Status != DashboardStatus.Active)
            throw new Notrelix.Domain.Common.Exceptions.BusinessRuleException(Notrelix.Domain.Analytics.AnalyticsRuleCodes.Analytics_Dashboard_ArchivedReadOnly, "An archived dashboard cannot be scheduled.");

        var recipients = request.RecipientUserIds.Distinct().ToList();
        if (dashboard.Visibility != DashboardVisibility.Workspace && recipients.Any(r => r != userId))
            throw new Notrelix.Domain.Common.Exceptions.BusinessRuleException(Notrelix.Domain.Analytics.AnalyticsRuleCodes.Analytics_Schedule_RecipientCannotOpen,
                "Only the owner may open a private dashboard; share it with the Workspace to send it to others.");
        foreach (var recipient in recipients)
        {
            var member = await _members.FindAsync(request.WorkspaceId, recipient, cancellationToken);
            if (member is not { IsActive: true })
                throw new Notrelix.Domain.Common.Exceptions.BusinessRuleException(Notrelix.Domain.Analytics.AnalyticsRuleCodes.Analytics_Schedule_RecipientNotMember,
                    "Every recipient must be an active member of the Workspace.");
        }

        var existing = await _context.ReportSchedules.CountAsync(s => s.DashboardId == request.DashboardId, cancellationToken);
        if (existing >= CreateReportScheduleCommand.MaxPerDashboard)
            throw new Notrelix.Domain.Common.Exceptions.BusinessRuleException(Notrelix.Domain.Analytics.AnalyticsRuleCodes.Analytics_Schedule_LimitExceeded,
                $"A dashboard has at most {CreateReportScheduleCommand.MaxPerDashboard} schedules.");

        var schedule = ReportSchedule.Create(
            _requestContext.RequireAccountId(), request.WorkspaceId, request.DashboardId, userId,
            Enum.Parse<ReportCadence>(request.Cadence, true), recipients, _clock.UtcNow);
        _context.ReportSchedules.Add(schedule);
        return Result<ReportScheduleDto>.Success(ReportScheduleDto.From(schedule));
    }
}
