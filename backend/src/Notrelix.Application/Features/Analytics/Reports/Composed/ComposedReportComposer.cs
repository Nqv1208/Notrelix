using Microsoft.Extensions.DependencyInjection;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Analytics.Reports.Queries.GetAutomationRunReport;
using Notrelix.Application.Features.Analytics.Reports.Queries.GetCollaborationActivityReport;
using Notrelix.Application.Features.Analytics.Reports.Queries.GetDocumentsActivityReport;
using Notrelix.Application.Features.Analytics.Reports.Queries.GetIntegrationSyncReport;
using Notrelix.Application.Features.Analytics.Reports.Queries.GetWorkspaceReport;

namespace Notrelix.Application.Features.Analytics.Reports.Composed;

/// <summary>One source's part of the composed report.</summary>
/// <param name="Status">ready, not_permitted (the caller may not read this source) or unavailable (it could not be read).</param>
/// <param name="Data">The source's own report with its own <c>generatedAt</c>; null unless ready, never zeros standing in.</param>
public sealed record ReportSectionDto<T>(string Status, T? Data) where T : class;

/// <summary>The status values of a <see cref="ReportSectionDto{T}"/>.</summary>
public static class ReportSectionStatus
{
    public const string Ready = "ready";
    public const string NotPermitted = "not_permitted";
    public const string Unavailable = "unavailable";
}

/// <param name="Complete">False when a source could not be read; the sections say which.</param>
public sealed record ComposedReportDto(
    DateTimeOffset GeneratedAt,
    int Weeks,
    bool Complete,
    ReportSectionDto<WorkspaceReportDto> Work,
    ReportSectionDto<DocumentsActivityReportDto> Documents,
    ReportSectionDto<CollaborationActivityReportDto> Collaboration,
    ReportSectionDto<AutomationRunReportDto> Automation,
    ReportSectionDto<IntegrationSyncReportDto> Integrations);

/// <summary>
/// The Workspace report composed from every source report over the same weeks. Each source is sent as its own request in
/// its own scope, seeded with the same caller: it keeps its own authorization and its own database transaction, so a
/// source that fails leaves the others readable.
/// </summary>
public sealed class ComposedReportComposer(
    IServiceScopeFactory scopes, IExecutionContextAccessor caller, IDateTimeProvider clock, ILogger<ComposedReportComposer> logger)
{
    public async Task<ComposedReportDto> ComposeAsync(Guid workspaceId, int weeks, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        // The work section goes first and its refusals are not caught: a caller outside the Workspace, or a bad period, is
        // refused for the whole report.
        var work = await ReadAsync(new GetWorkspaceReportQuery(workspaceId, Weeks: weeks), mayBeRefused: false, cancellationToken);
        var documents = await ReadAsync(new GetDocumentsActivityReportQuery(workspaceId, weeks), mayBeRefused: false, cancellationToken);
        var collaboration = await ReadAsync(new GetCollaborationActivityReportQuery(workspaceId, weeks), mayBeRefused: false, cancellationToken);
        var automation = await ReadAsync(new GetAutomationRunReportQuery(workspaceId, weeks), mayBeRefused: true, cancellationToken);
        var integrations = await ReadAsync(new GetIntegrationSyncReportQuery(workspaceId, weeks), mayBeRefused: true, cancellationToken);

        string[] states = [work.Status, documents.Status, collaboration.Status, automation.Status, integrations.Status];
        return new ComposedReportDto(
            now, weeks, !states.Contains(ReportSectionStatus.Unavailable),
            work, documents, collaboration, automation, integrations);
    }

    private async Task<ReportSectionDto<T>> ReadAsync<T>(
        IRequest<Result<T>> query, bool mayBeRefused, CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            // The pipeline resolves its context once per scope, so one request needs one scope.
            await using var scope = scopes.CreateAsyncScope();
            var services = scope.ServiceProvider;
            var context = services.GetRequiredService<IExecutionContextAccessor>();
            context.SetUser(caller.UserId!.Value, caller.Email ?? string.Empty, caller.Name ?? string.Empty);
            context.SetCorrelation(caller.CorrelationId, caller.CausationId);
            services.GetRequiredService<ICurrentTenantContext>().SetUser(caller.UserId.Value);

            var result = await services.GetRequiredService<ISender>().Send(query, cancellationToken);
            return result.Succeeded
                ? new ReportSectionDto<T>(ReportSectionStatus.Ready, result.Data)
                : new ReportSectionDto<T>(ReportSectionStatus.Unavailable, null);
        }
        catch (ForbiddenException) when (mayBeRefused)
        {
            return new ReportSectionDto<T>(ReportSectionStatus.NotPermitted, null);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or ForbiddenException or NotFoundException
            or Common.Exceptions.ValidationException or UnauthorizedException))
        {
            logger.LogWarning(ex, "Report source {Source} is unavailable", query.GetType().Name);
            return new ReportSectionDto<T>(ReportSectionStatus.Unavailable, null);
        }
    }
}
