namespace Notrelix.Domain.Analytics.Widgets;

/// <summary>
/// The widget kinds of a dashboard in v1. Every kind reads a measure the work report already computes, so a widget
/// never invents a source: the figures are counted for the viewer, over the boards the viewer may read.
/// </summary>
public enum WidgetType
{
    ItemsByStatus,
    CompletedVsCreated,
    OpenItemsPerAssignee,
    OverdueItems
}
