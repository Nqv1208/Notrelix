namespace Notrelix.Domain.Integrations;

/// <summary>
/// Rule codes for the Integrations bounded context.
/// </summary>
public static class IntegrationRuleCodes
{
    // ── WebhookDelivery ───────────────────────────────────────────────────
    public const string Integrations_WebhookDelivery_CannotScheduleRetryUnlessFailed = "Integrations_WebhookDelivery_CannotScheduleRetryUnlessFailed";
    public const string Integrations_Webhook_MaxRetriesOutOfRange = "Integrations_Webhook_MaxRetriesOutOfRange";
    public const string Integrations_WebhookDelivery_CannotMarkSentFromStatus = "Integrations_WebhookDelivery_CannotMarkSentFromStatus";
    public const string Integrations_WebhookDelivery_CannotMarkFailedFromStatus = "Integrations_WebhookDelivery_CannotMarkFailedFromStatus";
    public const string Integrations_WebhookDelivery_MaxRetriesReached = "Integrations_WebhookDelivery_MaxRetriesReached";

    // ── Connection ────────────────────────────────────────────────────────
    public const string Integrations_Connection_SecretVersionAlreadyExists = "Integrations_Connection_SecretVersionAlreadyExists";
    public const string Integrations_Connection_AlreadyActive = "Integrations_Connection_AlreadyActive";
    public const string Integrations_Connection_ExpirationMustBeFuture = "Integrations_Connection_ExpirationMustBeFuture";
    public const string Integrations_Connection_NotUsable = "Integrations_Connection_NotUsable";
    public const string Integrations_Connection_PermissionMissing = "Integrations_Connection_PermissionMissing";

    // ── Calendar ──────────────────────────────────────────────────────────
    public const string Integrations_Calendar_ConnectionMustBeActive = "Integrations_Calendar_ConnectionMustBeActive";
    public const string Integrations_Calendar_CannotLinkEventToSelf = "Integrations_Calendar_CannotLinkEventToSelf";
    public const string Integrations_Calendar_CannotChangeDirectionDeactivated = "Integrations_Calendar_CannotChangeDirectionDeactivated";
    public const string Integrations_Calendar_CannotLinkEventsDeactivated = "Integrations_Calendar_CannotLinkEventsDeactivated";
    public const string Integrations_Calendar_EventLinkAlreadyExists = "Integrations_Calendar_EventLinkAlreadyExists";
    public const string Integrations_Calendar_EventLinkNotFound = "Integrations_Calendar_EventLinkNotFound";
    public const string Integrations_Calendar_AlreadyBound = "Integrations_Calendar_AlreadyBound";
    public const string Integrations_Calendar_SyncNeedsPull = "Integrations_Calendar_SyncNeedsPull";
    public const string Integrations_Calendar_SyncNeedsCalendar = "Integrations_Calendar_SyncNeedsCalendar";
    public const string Integrations_Calendar_NotActive = "Integrations_Calendar_NotActive";
    public const string Integrations_Calendar_ProviderRead = "Integrations_Calendar_ProviderRead";
    public const string Integrations_Calendar_PushNeedsPush = "Integrations_Calendar_PushNeedsPush";
    public const string Integrations_Calendar_PushNeedsCalendar = "Integrations_Calendar_PushNeedsCalendar";
    public const string Integrations_Calendar_ItemNeedsDate = "Integrations_Calendar_ItemNeedsDate";
    public const string Integrations_Calendar_ItemArchived = "Integrations_Calendar_ItemArchived";
    public const string Integrations_Calendar_ProviderWrite = "Integrations_Calendar_ProviderWrite";
}
