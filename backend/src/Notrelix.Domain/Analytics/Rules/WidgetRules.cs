using Notrelix.Domain.Analytics.Widgets;

namespace Notrelix.Domain.Analytics.Rules;

public static class WidgetRules
{
    /// <summary>The dashboard grid has twelve columns; a widget never reaches past the last one.</summary>
    public const int GridColumns = 12;

    public static void ValidateTitle(string title)
    {
        Guard.NotNullOrWhiteSpace(title);
    }

    public static void ValidatePosition(WidgetPosition position)
    {
        Guard.NotNull(position);
        if (position.X < 0 || position.Y < 0)
        {
            throw new BusinessRuleException(AnalyticsRuleCodes.Analytics_Widget_CoordinatesMustBeNonNegative, "Widget coordinates (X, Y) must be non-negative.");
        }
        if (position.W <= 0 || position.H <= 0)
        {
            throw new BusinessRuleException(AnalyticsRuleCodes.Analytics_Widget_DimensionsMustBePositive, "Widget dimensions (W, H) must be positive.");
        }
        if (position.X + position.W > GridColumns)
        {
            throw new BusinessRuleException(AnalyticsRuleCodes.Analytics_Widget_ExceedsGridWidth, $"A widget must fit the {GridColumns}-column grid (X + W at most {GridColumns}).");
        }
    }
}
