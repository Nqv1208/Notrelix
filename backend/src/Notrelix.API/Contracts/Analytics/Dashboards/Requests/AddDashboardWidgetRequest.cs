using System.Text.Json;
using Notrelix.Domain.Analytics.Widgets;

namespace Notrelix.API.Contracts.Analytics.Dashboards.Requests;

/// <summary>
/// A widget to add: its title, kind, config (<c>{ scope: { boardIds?, spaceIds? }, weeks: 4|8|12|26 }</c>; an unknown key is
/// refused with 422), grid position (12 columns) and the dashboard version the caller read.
/// </summary>
public sealed record AddDashboardWidgetRequest(string Title, WidgetType Type, JsonElement Config, int X, int Y, int W, int H, long ExpectedVersion);
