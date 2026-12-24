namespace Notrelix.API.Contracts.Analytics.Dashboards.Requests;

/// <param name="Cadence"><c>daily</c>, <c>weekly</c> (Monday) or <c>monthly</c> (the 1st); always 06:00 UTC.</param>
/// <param name="RecipientUserIds">1 to 20 active members of the Workspace.</param>
public sealed record CreateReportScheduleRequest(string Cadence, IReadOnlyList<Guid> RecipientUserIds);
