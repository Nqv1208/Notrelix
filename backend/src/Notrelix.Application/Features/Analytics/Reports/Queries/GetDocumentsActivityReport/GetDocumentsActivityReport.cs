using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Documents.Public.PageActivity;
using Notrelix.Application.Features.Governance.Public.Visibility;

namespace Notrelix.Application.Features.Analytics.Reports.Queries.GetDocumentsActivityReport;

/// <param name="WeekStart">Monday 00:00 UTC of the week.</param>
/// <param name="Edited">Pages edited in the week, each once however often it was edited.</param>
public sealed record DocumentsActivityWeekDto(DateTimeOffset WeekStart, int Created, int Edited);

/// <param name="PageCount">Readable Pages the report covers; 0 means there is nothing to report on, not that nobody wrote.</param>
/// <param name="PerWeek">Every week of the period, oldest first; a week without activity has zeros.</param>
public sealed record DocumentsActivityReportDto(
    DateTimeOffset GeneratedAt, int PageCount, IReadOnlyList<DocumentsActivityWeekDto> PerWeek);

/// <summary>
/// Pages created and edited per week across the Pages of a Workspace the caller may read (ViewWorkspace, then the Governance
/// visible Page ids). Activity on a Page the caller cannot read, or that is in the trash, is not counted and not hinted at.
/// </summary>
public sealed record GetDocumentsActivityReportQuery(Guid WorkspaceId, int Weeks = WorkReportPeriod.DefaultWeeks)
    : IQuery<Result<DocumentsActivityReportDto>>, IAuthenticatedRequest, IReadRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewWorkspace;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
}

public sealed class GetDocumentsActivityReportQueryValidator : AbstractValidator<GetDocumentsActivityReportQuery>
{
    public GetDocumentsActivityReportQueryValidator()
    {
        RuleFor(x => x.Weeks).InclusiveBetween(WorkReportPeriod.MinWeeks, WorkReportPeriod.MaxWeeks);
    }
}

public sealed class GetDocumentsActivityReportQueryHandler : IRequestHandler<GetDocumentsActivityReportQuery, Result<DocumentsActivityReportDto>>
{
    private readonly IPageActivityFacts _facts;
    private readonly IResourceVisibility _visibility;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _clock;

    public GetDocumentsActivityReportQueryHandler(
        IPageActivityFacts facts, IResourceVisibility visibility, ICurrentRequestContext requestContext, IDateTimeProvider clock)
    {
        _facts = facts;
        _visibility = visibility;
        _requestContext = requestContext;
        _clock = clock;
    }

    public async Task<Result<DocumentsActivityReportDto>> Handle(GetDocumentsActivityReportQuery request, CancellationToken cancellationToken)
    {
        var pages = await _visibility.VisiblePageIdsAsync(request.WorkspaceId, _requestContext.UserId, cancellationToken);
        var now = _clock.UtcNow;
        var weeks = WorkReportPeriod.WeekStarts(now, request.Weeks);
        var active = (await _facts.PerWeekAsync(request.WorkspaceId, pages, weeks[0], now, cancellationToken))
            .ToDictionary(w => w.WeekStart);

        return Result<DocumentsActivityReportDto>.Success(new DocumentsActivityReportDto(
            now,
            pages.Count,
            weeks.Select(week => active.TryGetValue(week, out var fact)
                ? new DocumentsActivityWeekDto(week, fact.Created, fact.Edited)
                : new DocumentsActivityWeekDto(week, 0, 0)).ToList()));
    }
}
