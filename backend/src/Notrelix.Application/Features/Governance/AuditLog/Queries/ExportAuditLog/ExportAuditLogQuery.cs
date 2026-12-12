using System.Globalization;
using System.Text;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Governance.Abstractions;

namespace Notrelix.Application.Features.Governance.AuditLog.Queries.ExportAuditLog;

/// <summary>The CSV of an audit export and the file name it is offered under.</summary>
public sealed record AuditLogExportDto(byte[] Content, string FileName, int RowCount);

/// <summary>
/// One CSV of the workspace audit log (newest first): at most <see cref="MaxRows"/> rows from the last
/// <see cref="WindowDays"/> days, for the workspace Owner alone (<c>ManageWorkspace</c>, which a custom role can never hold).
/// A filter that matches more rows is refused so the person narrows it. Every export writes an <c>AuditLogExport</c> row
/// naming the filters and the row count on the request's session: if that row cannot be written the export is not served.
/// </summary>
public sealed record ExportAuditLogQuery(
    Guid WorkspaceId,
    string? ResourceType = null,
    Guid? ResourceId = null,
    Guid? ActorUserId = null,
    string? Action = null,
    string? Outcome = null,
    string? Severity = null,
    DateTimeOffset? OccurredFrom = null,
    DateTimeOffset? OccurredTo = null)
    : IQuery<Result<AuditLogExportDto>>, IAuthenticatedRequest, IWorkspaceRequest, IWriteRequest, IRequirePermission
{
    public const int MaxRows = 10_000;
    public const int WindowDays = 365;
    public const string ExportAction = "AuditLogExport";
    public const string TooLargeCode = "governance.audit-log.export-too-large";

    public PermissionAction Permission => PermissionAction.ManageWorkspace;
    PermissionAction IRequirePermission.Action => Permission;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
    ResourceRef? IRequirePermission.Resource => Resource;
}

public sealed class ExportAuditLogQueryHandler : IRequestHandler<ExportAuditLogQuery, Result<AuditLogExportDto>>
{
    private static readonly string[] Headers =
    [
        "occurred_at", "actor_user_id", "actor_type", "action", "outcome", "severity",
        "resource_type", "resource_id", "subject_type", "subject_id", "metadata", "before", "after",
    ];

    private readonly IAuditLogReader _reader;
    private readonly IAuditService _audit;
    private readonly ICurrentRequestContext _request;
    private readonly IDateTimeProvider _clock;

    public ExportAuditLogQueryHandler(
        IAuditLogReader reader, IAuditService audit, ICurrentRequestContext request, IDateTimeProvider clock)
    {
        _reader = reader;
        _audit = audit;
        _request = request;
        _clock = clock;
    }

    public async Task<Result<AuditLogExportDto>> Handle(ExportAuditLogQuery request, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var windowStart = now.AddDays(-ExportAuditLogQuery.WindowDays);
        var from = request.OccurredFrom is { } asked && asked > windowStart ? asked : windowStart;
        var filter = new AuditLogFilter(
            Text(request.ResourceType), request.ResourceId, request.ActorUserId, Text(request.Action),
            Text(request.Outcome), Text(request.Severity), from, request.OccurredTo);

        // One row past the cap tells "too many" without counting the whole table.
        var rows = await _reader.ListAsync(request.WorkspaceId, filter, null, ExportAuditLogQuery.MaxRows + 1, cancellationToken);
        if (rows.Count > ExportAuditLogQuery.MaxRows)
        {
            return Result<AuditLogExportDto>.Failure(new ApplicationError(
                ExportAuditLogQuery.TooLargeCode,
                $"More than {ExportAuditLogQuery.MaxRows} rows match. Narrow the filters and export again.",
                ApplicationErrorType.BusinessRule));
        }

        await _audit.RecordAsync(
            request.WorkspaceId,
            _request.UserId,
            ExportAuditLogQuery.ExportAction,
            ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), request.WorkspaceId, request.WorkspaceId),
            AuditMetadata.Create(),
            AuditSeverity.Warning,
            cancellationToken: cancellationToken,
            change: new AuditChange(null, null, null, new
            {
                resourceType = request.ResourceType,
                resourceId = request.ResourceId,
                actorUserId = request.ActorUserId,
                action = request.Action,
                outcome = request.Outcome,
                severity = request.Severity,
                occurredFrom = from,
                occurredTo = request.OccurredTo,
                rowCount = rows.Count,
            }));

        return Result<AuditLogExportDto>.Success(new AuditLogExportDto(
            Write(rows), $"audit-log-{now:yyyyMMdd-HHmmss}.csv", rows.Count));
    }

    internal static byte[] Write(IReadOnlyList<AuditLogEntryDto> rows)
    {
        var text = new StringBuilder();
        text.Append(string.Join(',', Headers)).Append("\r\n");
        foreach (var row in rows)
        {
            text.Append(string.Join(',', new[]
            {
                Cell(row.OccurredAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)),
                Cell(row.ActorUserId?.ToString()),
                Cell(row.ActorType),
                Cell(row.Action),
                Cell(row.Outcome),
                Cell(row.Severity),
                Cell(row.ResourceType),
                Cell(row.ResourceId?.ToString()),
                Cell(row.SubjectType),
                Cell(row.SubjectId?.ToString()),
                Cell(row.Metadata.GetRawText()),
                Cell(row.Before?.GetRawText()),
                Cell(row.After?.GetRawText()),
            })).Append("\r\n");
        }

        // UTF-8 with a BOM so a spreadsheet reads Vietnamese names.
        return new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(text.ToString())).ToArray();
    }

    /// <summary>
    /// Text a person typed (an action's metadata can carry names) is never written as a formula: a cell starting with
    /// <c>=</c>, <c>+</c>, <c>-</c>, <c>@</c>, tab or CR gets a leading apostrophe.
    /// </summary>
    public static string Cell(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return "";
        if (value[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
            value = "'" + value;
        return value.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }

    private static string? Text(string? value) => string.IsNullOrEmpty(value) ? null : value;
}

public sealed class ExportAuditLogQueryValidator : AbstractValidator<ExportAuditLogQuery>
{
    public ExportAuditLogQueryValidator()
    {
        RuleFor(x => x.ResourceType)
            .Must(k => ResourceKind.TryCreate(k!, out _))
            .When(x => !string.IsNullOrEmpty(x.ResourceType))
            .WithMessage("'ResourceType' must be a canonical resource kind.");
        RuleFor(x => x.ResourceId).NotEqual(Guid.Empty).When(x => x.ResourceId.HasValue);
        RuleFor(x => x.ActorUserId).NotEqual(Guid.Empty).When(x => x.ActorUserId.HasValue);
        RuleFor(x => x.Action).MaximumLength(160).When(x => !string.IsNullOrEmpty(x.Action));
        RuleFor(x => x.Outcome).MaximumLength(40).When(x => !string.IsNullOrEmpty(x.Outcome));
        RuleFor(x => x.Severity)
            .Must(s => Enum.TryParse<AuditSeverity>(s, out _))
            .When(x => !string.IsNullOrEmpty(x.Severity))
            .WithMessage("'Severity' must be Info, Warning or Critical.");
        RuleFor(x => x)
            .Must(x => x.OccurredFrom is null || x.OccurredTo is null || x.OccurredFrom < x.OccurredTo)
            .WithMessage("'OccurredFrom' must be earlier than 'OccurredTo'.");
    }
}
