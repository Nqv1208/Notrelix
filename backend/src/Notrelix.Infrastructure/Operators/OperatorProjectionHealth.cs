using Notrelix.Application.Features.Analytics.Operator;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Messaging;
using Notrelix.Infrastructure.Messaging.Consumers.Analytics;

namespace Notrelix.Infrastructure.Operators;

/// <summary>
/// Reads projection health under the <c>notrelix_operator</c> login, which holds no privilege on the outbox, the dedup
/// records or the projections. It calls the two owner-defined functions of 053_analytics_projection_health.sql.
/// </summary>
internal sealed class OperatorProjectionHealth : IOperatorProjectionHealth
{
    // The outbox index starts with the producing context. Naming every context lets the search use the index, and a new
    // context is included as soon as its constant exists, so a fact cannot be left out in silence.
    private static readonly string[] Contexts = typeof(OutboxConstants.SourceContexts).GetFields()
        .Select(f => (string)f.GetRawConstantValue()!)
        .ToArray();

    private readonly ApplicationDbContext _context;
    private readonly IDateTimeProvider _clock;

    public OperatorProjectionHealth(ApplicationDbContext context, IDateTimeProvider clock)
    {
        _context = context;
        _clock = clock;
    }

    public async Task<IReadOnlyList<ProjectionHealthDto>> ListAsync(CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var since = now - ProjectionHealthPolicy.Window;
        var known = AnalyticsProjection.All.SelectMany(p => p.Facts.Select(f => (Projection: p.Name, Fact: f))).ToList();
        var projections = known.Select(k => k.Projection).ToArray();
        var messages = known.Select(k => k.Fact.MessageName).ToArray();
        var versions = known.Select(k => k.Fact.Version).ToArray();
        var consumers = known.Select(k => k.Fact.Consumer).ToArray();

        var facts = await _context.Database
            .SqlQuery<FactRow>($"SELECT projection, message_name, waiting, dead_lettered, not_applied, discarded, oldest_at, last_applied_at FROM operators.projection_facts({projections}, {messages}, {versions}, {consumers}, {Contexts}, {since})")
            .ToListAsync(cancellationToken);
        var checks = (await _context.Database
                .SqlQuery<CheckRow>($"SELECT projection, checked_at, workspaces, drifted, missing_rows, extra_rows, stale_rows, failed, repaired FROM operators.projection_checks()")
                .ToListAsync(cancellationToken))
            .ToDictionary(c => c.Projection);

        return AnalyticsProjection.All
            .Select(p => Health(p, facts.Where(f => f.Projection == p.Name).ToList(), checks.GetValueOrDefault(p.Name), now))
            .OrderBy(h => h.State).ThenBy(h => h.Health.Name, StringComparer.Ordinal)
            .Select(h => h.Health)
            .ToList();
    }

    private static (ProjectionHealthState State, ProjectionHealthDto Health) Health(AnalyticsProjection projection, List<FactRow> facts, CheckRow? check, DateTimeOffset now)
    {
        var oldest = facts.Min(f => f.OldestAt);
        var lag = oldest is { } at && at < now ? now - at : TimeSpan.Zero;
        var lastCheck = check is null ? null : new ProjectionCheckDto(
            check.CheckedAt, check.Workspaces, check.Drifted, check.MissingRows, check.ExtraRows, check.StaleRows, check.Failed, check.Repaired);

        var state = ProjectionHealthPolicy.StateOf(lag, facts.Sum(f => f.DeadLettered), lastCheck);
        return (state, new ProjectionHealthDto(
            projection.Name,
            state.ToString(),
            (long)lag.TotalSeconds,
            facts.OrderBy(f => f.MessageName, StringComparer.Ordinal)
                .Select(f => new ProjectionFactHealthDto(f.MessageName, f.Waiting, f.DeadLettered, f.NotApplied, f.Discarded, f.OldestAt, f.LastAppliedAt))
                .ToList(),
            lastCheck));
    }

    private sealed class FactRow
    {
        public string Projection { get; set; } = "";
        public string MessageName { get; set; } = "";
        public int Waiting { get; set; }
        public int DeadLettered { get; set; }
        public int NotApplied { get; set; }
        public int Discarded { get; set; }
        public DateTimeOffset? OldestAt { get; set; }
        public DateTimeOffset? LastAppliedAt { get; set; }
    }

    private sealed class CheckRow
    {
        public string Projection { get; set; } = "";
        public DateTimeOffset CheckedAt { get; set; }
        public int Workspaces { get; set; }
        public int Drifted { get; set; }
        public int MissingRows { get; set; }
        public int ExtraRows { get; set; }
        public int StaleRows { get; set; }
        public int Failed { get; set; }
        public int Repaired { get; set; }
    }
}
