namespace Notrelix.Domain.Analytics;

/// <summary>
/// Rule codes for the Analytics bounded context.
/// </summary>
public static class AnalyticsRuleCodes
{
    public const string Analytics_Dashboard_WidgetNotFound = "Analytics_Dashboard_WidgetNotFound";
    public const string Analytics_Dashboard_InvalidWidgetConfig = "Analytics_Dashboard_InvalidWidgetConfig";
    public const string Analytics_Dashboard_WidgetLimitExceeded = "Analytics_Dashboard_WidgetLimitExceeded";
    public const string Analytics_Dashboard_ArchivedReadOnly = "Analytics_Dashboard_ArchivedReadOnly";

    public const string Analytics_Dashboard_PublicVisibilityUnavailable = "Analytics_Dashboard_PublicVisibilityUnavailable";

    // ── Widget position/dimensions ─────────────────────────────────────────
    public const string Analytics_Widget_CoordinatesMustBeNonNegative = "Analytics_Widget_CoordinatesMustBeNonNegative";
    public const string Analytics_Widget_DimensionsMustBePositive = "Analytics_Widget_DimensionsMustBePositive";
    public const string Analytics_Widget_ExceedsGridWidth = "Analytics_Widget_ExceedsGridWidth";

    // ── Schedule ──────────────────────────────────────────────────────────
    public const string Analytics_Schedule_CadenceInvalid = "Analytics_Schedule_CadenceInvalid";
    public const string Analytics_Schedule_RecipientCount = "Analytics_Schedule_RecipientCount";
    public const string Analytics_Schedule_RecipientNotMember = "Analytics_Schedule_RecipientNotMember";
    public const string Analytics_Schedule_RecipientCannotOpen = "Analytics_Schedule_RecipientCannotOpen";
    public const string Analytics_Schedule_LimitExceeded = "Analytics_Schedule_LimitExceeded";

    // ── Snapshot ──────────────────────────────────────────────────────────
    public const string Analytics_Snapshot_DataMustBeJsonObject = "Analytics_Snapshot_DataMustBeJsonObject";
    public const string Analytics_Snapshot_InvalidDataJson = "Analytics_Snapshot_InvalidDataJson";
    public const string Analytics_Snapshot_CapturedAtDefault = "Analytics_Snapshot_CapturedAtDefault";
    public const string Analytics_Snapshot_SchemaVersionMustBePositive = "Analytics_Snapshot_SchemaVersionMustBePositive";
    public const string Analytics_Snapshot_LineageInvalid = "Analytics_Snapshot_LineageInvalid";
    public const string Analytics_Snapshot_UnknownSchema = "Analytics_Snapshot_UnknownSchema";
}
