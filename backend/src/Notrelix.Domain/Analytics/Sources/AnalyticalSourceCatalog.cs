using static Notrelix.Domain.Analytics.Sources.AnalyticalSourceKind;
using static Notrelix.Domain.Analytics.Sources.AnalyticalSourceSecurity;

namespace Notrelix.Domain.Analytics.Sources;

/// <summary>
/// The sources Analytics counts today. An architecture test keeps this list and the code equal: a facts contract or an event
/// Analytics uses and that is not listed here fails the build, and so does an entry nothing uses.
/// </summary>
public static class AnalyticalSourceCatalog
{
    public const string WorkReport = "work-management.work-report";
    public const string ItemPlacement = "work-management.item-placement";

    private const string Live = "None: the figure is counted when it is asked for.";
    private const string CountedOnce = "The event id; a repeated delivery is counted once.";
    private const string OnItsDay = "A late event counts on the day it happened; a count is never taken back.";
    private const string CountStays = "The day's count stays: it says what was made that day, not what exists now.";

    public static readonly AnalyticalSourceRegistry Registry = Build();

    private static AnalyticalSourceRegistry Build()
    {
        var registry = new AnalyticalSourceRegistry();
        registry.Admit(new AnalyticalSource(
            WorkReport, "WorkManagement", Query, ["IWorkReportFacts"],
            "Item id.",
            "One workspace, limited to the board ids the caller passes, which are the boards the reader may read.",
            Live,
            "A deleted item, or an item of a deleted board, is not counted from the next read on and is counted again when restored.",
            ResourceNames));
        registry.Admit(new AnalyticalSource(
            ItemPlacement, "WorkManagement", Events,
            [
                "IWorkItemProjectionSource", "BoardItemCreatedIntegrationEventV2", "BoardItemMovedIntegrationEventV2",
                "BoardItemMovedToBoardIntegrationEvent", "BoardItemArchivedIntegrationEventV2", "BoardItemUnarchivedIntegrationEvent",
                "BoardItemDeletedIntegrationEvent", "BoardItemRestoredIntegrationEvent",
            ],
            "Item id.",
            "One workspace; every item, filtered by the boards the reader may read when a figure is asked for.",
            "Any event about an item makes its row equal to the item's present placement, so order and repeats do not matter.",
            "The row goes with the item and comes back when it is restored; an item of a deleted board is not counted.",
            Counts));
        registry.Admit(new AnalyticalSource(
            "work-management.created", "WorkManagement", Events,
            ["BoardCreatedIntegrationEvent", "BoardItemCreatedIntegrationEventV2"],
            CountedOnce, "One workspace, one day.", OnItsDay, CountStays, Counts));
        registry.Admit(new AnalyticalSource(
            "documents.page-activity", "Documents", Query, ["IPageActivityFacts"],
            "Page id.", "One workspace, limited to the pages the reader may read.", Live,
            "A deleted page and its edits are not counted from the next read on.", Counts));
        registry.Admit(new AnalyticalSource(
            "documents.created", "Documents", Events, ["PageCreatedIntegrationEvent"],
            CountedOnce, "One workspace, one day.", OnItsDay, CountStays, Counts));
        registry.Admit(new AnalyticalSource(
            "collaboration.comment-activity", "Collaboration", Query, ["ICommentActivityFacts"],
            "Comment id.", "One workspace, limited to the pages and items the reader may read.", Live,
            "A deleted comment, or a comment on a deleted page or item, is not counted from the next read on. A mention stays counted when only its comment is deleted.", Counts));
        registry.Admit(new AnalyticalSource(
            "collaboration.created", "Collaboration", Events, ["CommentCreatedIntegrationEvent", "AttachmentAddedIntegrationEvent"],
            CountedOnce, "One workspace, one day.", OnItsDay, CountStays, Counts));
        registry.Admit(new AnalyticalSource(
            "automation.run-outcomes", "Automation", Query, ["IAutomationRunFacts"],
            "Run id.", "One workspace; Owner and Admin only.", Live,
            "A run leaves the figure when Automation's own retention removes it.", Counts));
        registry.Admit(new AnalyticalSource(
            "integrations.sync-outcomes", "Integrations", Query, ["IConnectionSyncFacts"],
            "Delivery id.", "One workspace; Owner and Admin only.", Live,
            "A removed connection and its deliveries leave the figure.", Counts));
        registry.Admit(new AnalyticalSource(
            "workspaces.member-added", "Workspaces", Events, ["WorkspaceMemberAddedIntegrationEvent"],
            CountedOnce, "One workspace, one day.", OnItsDay, CountStays, Counts));
        registry.Admit(new AnalyticalSource(
            "billing.capability-usage", "Billing", Query, ["IBillingCapabilityFacts"],
            "Account id and capability code.", "One account; people who hold ViewBilling only.", Live,
            "Billing's own figure: what Billing stops counting leaves it at once.", Counts));
        return registry;
    }
}
