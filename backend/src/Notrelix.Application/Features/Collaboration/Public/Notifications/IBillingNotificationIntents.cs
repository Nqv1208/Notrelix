namespace Notrelix.Application.Features.Collaboration.Public.Notifications;

/// <summary>
/// A Billing fact its managers are told in the Inbox. <see cref="Key"/> names the fact and its step, so a person gets it
/// once; <see cref="Detail"/> is the short value the sentence shows (a date, a card), never an amount or provider text.
/// </summary>
public sealed record BillingNotification(
    Guid AccountId, Guid WorkspaceId, Guid SubjectId, string ProducedType, string Key, string Title, string Detail,
    DateTimeOffset At);

/// <summary>Collaboration-owned boundary for Billing's Inbox notices, next to the emails Billing queues.</summary>
public interface IBillingNotificationIntents
{
    /// <summary>
    /// Adds one notification per recipient who has not turned the in-app notice off. It does not save: the caller commits
    /// them together with what made the fact be told once, so they are stored once or not at all.
    /// </summary>
    Task AddAsync(BillingNotification notification, IReadOnlyCollection<Guid> recipientUserIds, CancellationToken cancellationToken);
}
