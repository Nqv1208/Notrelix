using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Integrations.Public.SyncOutcomes;

namespace Notrelix.Application.Features.Analytics.Reports.Queries.GetIntegrationSyncReport;

/// <param name="Provider">The provider key of the connection, e.g. <c>slack</c>.</param>
/// <param name="SyncHealth">The sync health word the connection screens show, e.g. <c>idle</c> or <c>failed</c>.</param>
/// <param name="Syncs">Syncs that finished in the period; null when the provider keeps no count (a calendar), which is not zero.</param>
/// <param name="Failures">The syncs that failed; null when the provider keeps no count.</param>
/// <param name="LastSuccessAt">When a sync last succeeded, also before the period; null when none has.</param>
/// <param name="DaysSinceLastSuccess">Whole days from <paramref name="LastSuccessAt"/> to the time of the report; null when none succeeded.</param>
public sealed record ConnectionSyncDto(
    Guid ConnectionId,
    string Provider,
    string SyncHealth,
    int? Syncs,
    int? Failures,
    DateTimeOffset? LastSuccessAt,
    int? DaysSinceLastSuccess);

/// <param name="Since">Monday 00:00 UTC of the first week counted.</param>
public sealed record IntegrationSyncReportDto(
    DateTimeOffset GeneratedAt, DateTimeOffset Since, int Weeks, IReadOnlyList<ConnectionSyncDto> Connections);

/// <summary>
/// The sync health of a Workspace's connections over the last N weeks, optionally of one connection. Until Governance defines a
/// report permission it needs <c>ManageIntegrations</c> (Owner and Admin), the permission that already opens the connections and
/// their history, and it lists the connections those screens list. No token, secret, address, error text or payload is carried.
/// </summary>
public sealed record GetIntegrationSyncReportQuery(
    Guid WorkspaceId, int Weeks = WorkReportPeriod.DefaultWeeks, Guid? ConnectionId = null)
    : IQuery<Result<IntegrationSyncReportDto>>, IAuthenticatedRequest, IReadRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageIntegrations;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
}

public sealed class GetIntegrationSyncReportQueryValidator : AbstractValidator<GetIntegrationSyncReportQuery>
{
    public GetIntegrationSyncReportQueryValidator()
    {
        RuleFor(x => x.Weeks).InclusiveBetween(WorkReportPeriod.MinWeeks, WorkReportPeriod.MaxWeeks);
    }
}

public sealed class GetIntegrationSyncReportQueryHandler : IRequestHandler<GetIntegrationSyncReportQuery, Result<IntegrationSyncReportDto>>
{
    private readonly IConnectionSyncFacts _facts;
    private readonly IDateTimeProvider _clock;

    public GetIntegrationSyncReportQueryHandler(IConnectionSyncFacts facts, IDateTimeProvider clock)
    {
        _facts = facts;
        _clock = clock;
    }

    public async Task<Result<IntegrationSyncReportDto>> Handle(GetIntegrationSyncReportQuery request, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var since = WorkReportPeriod.WeekStarts(now, request.Weeks)[0];
        var connections = await _facts.ListAsync(request.WorkspaceId, since, now, request.ConnectionId, cancellationToken);

        return Result<IntegrationSyncReportDto>.Success(new IntegrationSyncReportDto(
            now, since, request.Weeks,
            connections.Select(c => new ConnectionSyncDto(
                c.ConnectionId, c.Provider, c.SyncHealth, c.Syncs, c.Failures, c.LastSuccessAt,
                // A success recorded a moment after this report took the time reads as today, not as a negative day.
                c.LastSuccessAt is { } last ? Math.Max(0, (int)(now - last).TotalDays) : null)).ToList()));
    }
}
