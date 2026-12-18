namespace Notrelix.Application.Features.Analytics.Abstractions;

/// <summary>
/// The named outbox facts the daily usage rollup counts. Each maps to one counter of the workspace day and to one
/// feature code (the event name). Only counts: no title, body, name or payload is carried.
/// </summary>
public enum UsageSignal
{
    BoardCreated,
    ItemCreated,
    PageCreated,
    CommentCreated,
    MemberAdded,
    AttachmentAdded,
}

/// <summary>Adds one occurrence of a usage fact to the workspace's usage day (UTC) in the two Analytics rollup tables.</summary>
public interface IUsageRollupWriter
{
    Task RecordAsync(Guid workspaceId, UsageSignal signal, DateTimeOffset occurredAt, CancellationToken cancellationToken);
}
