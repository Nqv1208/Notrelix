namespace Notrelix.Domain.Analytics.Reports;

/// <summary>
/// The only way to name a cached report figure. A key always carries the tenant, the Metric id and version,
/// the filters, the period and the audience, so one member's figures never answer another member (or another
/// tenant). A key without a tenant or an audience cannot be built.
/// </summary>
public sealed record ReportCacheKey
{
    public Guid Account { get; }
    public Guid Workspace { get; }
    public string MetricId { get; }
    public int MetricVersion { get; }
    public string Filters { get; }
    public string Period { get; }
    public string Audience { get; }

    private ReportCacheKey(Guid accountId, Guid workspaceId, string metricId, int metricVersion, string filters, string period, string audience)
    {
        Account = accountId;
        Workspace = workspaceId;
        MetricId = metricId;
        MetricVersion = metricVersion;
        Filters = filters;
        Period = period;
        Audience = audience;
    }

    /// <param name="audience">The viewer, or a visibility-set digest, whose readable resources shaped the figures.</param>
    public static ReportCacheKey Create(
        Guid accountId, Guid workspaceId, string metricId, int metricVersion, string? filters, string period, string audience)
    {
        if (accountId == Guid.Empty) throw new ArgumentException("A cache key needs the account.", nameof(accountId));
        if (workspaceId == Guid.Empty) throw new ArgumentException("A cache key needs the workspace.", nameof(workspaceId));
        if (string.IsNullOrWhiteSpace(metricId)) throw new ArgumentException("A cache key needs the Metric id.", nameof(metricId));
        if (metricVersion < 1) throw new ArgumentOutOfRangeException(nameof(metricVersion), "A Metric version starts at 1.");
        if (string.IsNullOrWhiteSpace(period)) throw new ArgumentException("A cache key needs the period.", nameof(period));
        if (string.IsNullOrWhiteSpace(audience)) throw new ArgumentException("A cache key needs the audience.", nameof(audience));
        return new ReportCacheKey(accountId, workspaceId, metricId.Trim(), metricVersion, filters?.Trim() ?? string.Empty, period.Trim(), audience.Trim());
    }

    /// <summary>The string a cache store uses; every part is escaped so two keys never collide by concatenation.</summary>
    public string ToStoreKey() =>
        string.Join('|',
            "report",
            Account.ToString("N"),
            Workspace.ToString("N"),
            Escape($"{MetricId}:v{MetricVersion}"),
            Escape(Filters),
            Escape(Period),
            Escape(Audience));

    private static string Escape(string part) => Uri.EscapeDataString(part);
}
