using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Collaboration.Public.CommentActivity;
using Notrelix.Application.Features.Governance.Public.Visibility;

namespace Notrelix.Application.Features.Analytics.Reports.Queries.GetCollaborationActivityReport;

/// <param name="WeekStart">Monday 00:00 UTC of the week.</param>
/// <param name="Comments">Comments and replies written in the week that are not deleted.</param>
/// <param name="Mentions">Times a person was mentioned in the week.</param>
public sealed record CollaborationActivityWeekDto(DateTimeOffset WeekStart, int Comments, int Mentions);

/// <param name="BoardCount">Readable Boards whose Items the report covers.</param>
/// <param name="PageCount">Readable Pages the report covers.</param>
/// <param name="PerWeek">Every week of the period, oldest first; a week without activity has zeros.</param>
public sealed record CollaborationActivityReportDto(
    DateTimeOffset GeneratedAt, int BoardCount, int PageCount, IReadOnlyList<CollaborationActivityWeekDto> PerWeek);

/// <summary>
/// Comments and mentions per week on the Pages and the Board Items of a Workspace the caller may read (ViewWorkspace, then the
/// Governance visible Page and Board ids). Counts only: no text, author or place. Activity on a Page or Board the caller cannot
/// read is not counted and not hinted at.
/// </summary>
public sealed record GetCollaborationActivityReportQuery(Guid WorkspaceId, int Weeks = WorkReportPeriod.DefaultWeeks)
    : IQuery<Result<CollaborationActivityReportDto>>, IAuthenticatedRequest, IReadRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewWorkspace;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
}

public sealed class GetCollaborationActivityReportQueryValidator : AbstractValidator<GetCollaborationActivityReportQuery>
{
    public GetCollaborationActivityReportQueryValidator()
    {
        RuleFor(x => x.Weeks).InclusiveBetween(WorkReportPeriod.MinWeeks, WorkReportPeriod.MaxWeeks);
    }
}

public sealed class GetCollaborationActivityReportQueryHandler
    : IRequestHandler<GetCollaborationActivityReportQuery, Result<CollaborationActivityReportDto>>
{
    private readonly ICommentActivityFacts _facts;
    private readonly IResourceVisibility _visibility;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _clock;

    public GetCollaborationActivityReportQueryHandler(
        ICommentActivityFacts facts, IResourceVisibility visibility, ICurrentRequestContext requestContext, IDateTimeProvider clock)
    {
        _facts = facts;
        _visibility = visibility;
        _requestContext = requestContext;
        _clock = clock;
    }

    public async Task<Result<CollaborationActivityReportDto>> Handle(
        GetCollaborationActivityReportQuery request, CancellationToken cancellationToken)
    {
        var pages = await _visibility.VisiblePageIdsAsync(request.WorkspaceId, _requestContext.UserId, cancellationToken);
        var boards = await _visibility.VisibleBoardIdsAsync(request.WorkspaceId, _requestContext.UserId, cancellationToken);
        var now = _clock.UtcNow;
        var weeks = WorkReportPeriod.WeekStarts(now, request.Weeks);
        var active = (await _facts.PerWeekAsync(request.WorkspaceId, pages, boards, weeks[0], now, cancellationToken))
            .ToDictionary(w => w.WeekStart);

        return Result<CollaborationActivityReportDto>.Success(new CollaborationActivityReportDto(
            now,
            boards.Count,
            pages.Count,
            weeks.Select(week => active.TryGetValue(week, out var fact)
                ? new CollaborationActivityWeekDto(week, fact.Comments, fact.Mentions)
                : new CollaborationActivityWeekDto(week, 0, 0)).ToList()));
    }
}
