using Notrelix.Application.Features.Analytics.Abstractions;

namespace Notrelix.Infrastructure.Data.Analytics;

/// <summary>
/// Adds one occurrence of a usage fact to <c>workspace_usage_daily</c> and <c>feature_usage_daily</c>. Both tables are
/// read-only projections for the application login; this runs on the background login the message consumers use, inside the
/// consumer's dedup transaction, so a redelivered event is dropped before it reaches here. The write is one atomic
/// <c>INSERT ... ON CONFLICT DO UPDATE</c> that adds to the stored count, so two consumers on the same workspace day cannot
/// lose an update. The distinct-actor columns (<c>active_users</c>, <c>unique_actor_count</c>) are not filled: a distinct
/// count needs a per-day actor set the rollup does not keep.
/// </summary>
public sealed class UsageRollupWriter(ApplicationDbContext context, IDateTimeProvider clock) : IUsageRollupWriter
{
    public async Task RecordAsync(Guid workspaceId, UsageSignal signal, DateTimeOffset occurredAt, CancellationToken cancellationToken)
    {
        var at = occurredAt == default ? clock.UtcNow : occurredAt;
        var day = DateOnly.FromDateTime(at.UtcDateTime);
        var now = clock.UtcNow;
        var feature = FeatureCode(signal);

        int Only(UsageSignal s) => signal == s ? 1 : 0;

        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO analytics.workspace_usage_daily
                (workspace_id, usage_date, new_users, boards_created, items_created, docs_created, comments_created, attachment_count, calculated_at, source_watermark_at)
            VALUES ({workspaceId}, {day}, {Only(UsageSignal.MemberAdded)}, {Only(UsageSignal.BoardCreated)}, {Only(UsageSignal.ItemCreated)},
                    {Only(UsageSignal.PageCreated)}, {Only(UsageSignal.CommentCreated)}, {Only(UsageSignal.AttachmentAdded)}, {now}, {at})
            ON CONFLICT (workspace_id, usage_date) DO UPDATE SET
                new_users = workspace_usage_daily.new_users + EXCLUDED.new_users,
                boards_created = workspace_usage_daily.boards_created + EXCLUDED.boards_created,
                items_created = workspace_usage_daily.items_created + EXCLUDED.items_created,
                docs_created = workspace_usage_daily.docs_created + EXCLUDED.docs_created,
                comments_created = workspace_usage_daily.comments_created + EXCLUDED.comments_created,
                attachment_count = workspace_usage_daily.attachment_count + EXCLUDED.attachment_count,
                calculated_at = EXCLUDED.calculated_at,
                source_watermark_at = GREATEST(workspace_usage_daily.source_watermark_at, EXCLUDED.source_watermark_at)
            """, cancellationToken);

        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO analytics.feature_usage_daily (workspace_id, usage_date, feature_code, usage_count, calculated_at, source_watermark_at)
            VALUES ({workspaceId}, {day}, {feature}, 1, {now}, {at})
            ON CONFLICT (workspace_id, usage_date, feature_code) DO UPDATE SET
                usage_count = feature_usage_daily.usage_count + 1,
                calculated_at = EXCLUDED.calculated_at,
                source_watermark_at = GREATEST(feature_usage_daily.source_watermark_at, EXCLUDED.source_watermark_at)
            """, cancellationToken);
    }

    internal static string FeatureCode(UsageSignal signal) => signal switch
    {
        UsageSignal.BoardCreated => "board.created",
        UsageSignal.ItemCreated => "board.item.created",
        UsageSignal.PageCreated => "page.created",
        UsageSignal.CommentCreated => "comment.created",
        UsageSignal.MemberAdded => "workspace.member.added",
        UsageSignal.AttachmentAdded => "attachment.added",
        _ => throw new ArgumentOutOfRangeException(nameof(signal)),
    };
}
