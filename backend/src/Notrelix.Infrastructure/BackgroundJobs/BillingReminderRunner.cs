using Notrelix.Application.Common.SystemOperations;
using Notrelix.Application.Features.Collaboration.Public.Notifications;
using Notrelix.Domain.Collaboration.Preferences;
using Notrelix.Application.Features.Billing.Subscriptions;
using Notrelix.Infrastructure.Configuration;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>
/// Emails the billing managers about an overdue payment (on the day it fails, then 3 and 7 days later) and about a trial that
/// ends within 3 days, under the background login, and tells them in the Inbox. The email's deduplication key names the
/// subscription, what happened and the step, so each is sent once. A pass that was missed sends only the latest step.
/// </summary>
public sealed class BillingReminderRunner
{
    private static readonly SystemOperationReason Reason = new("Billing", "Remind the billing managers of a payment or a trial end");

    private readonly IBillingNotificationIntents _inbox;
    private readonly ApplicationDbContext _context;
    private readonly ICurrentTenantContext _tenant;
    private readonly IRlsSessionContext _rls;
    private readonly IEmailOutboxWriter _outbox;
    private readonly BillingManagerReader _managers;
    private readonly IOptions<FrontendOptions> _frontend;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<BillingReminderRunner> _logger;

    public BillingReminderRunner(
        ApplicationDbContext context, ICurrentTenantContext tenant, IRlsSessionContext rls, IEmailOutboxWriter outbox,
        BillingManagerReader managers, IOptions<FrontendOptions> frontend, IDateTimeProvider clock, ILogger<BillingReminderRunner> logger,
        IBillingNotificationIntents inbox)
    {
        _inbox = inbox;
        (_context, _tenant, _rls, _outbox) = (context, tenant, rls, outbox);
        (_managers, _frontend, _clock, _logger) = (managers, frontend, clock, logger);
    }

    private sealed record Reminder(
        Guid SubscriptionId, Guid AccountId, string Key, bool Overdue, DateTimeOffset At, bool BilledByProvider);

    private sealed record RecipientRow(Guid UserId, string Email, string Name);

    /// <summary>Returns how many reminders were queued. A failing one never stops the rest.</summary>
    public async Task<int> RunOnceAsync(int take, CancellationToken cancellationToken)
    {
        var sent = 0;
        foreach (var reminder in await ListDueAsync(take, cancellationToken))
        {
            try
            {
                if (await SendAsync(reminder, cancellationToken)) sent++;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // The exception text is not logged: it may echo an address. The type is enough to diagnose.
                _logger.LogError("A billing reminder could not be sent ({ExceptionType})", ex.GetType().Name);
            }
        }

        return sent;
    }

    private async Task<IReadOnlyList<Reminder>> ListDueAsync(int take, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        using var system = new SystemContextScope(_tenant, _logger, "billing-reminder.list", Reason);
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        await _rls.ApplyAsync(cancellationToken);
        var rows = await _context.Database
            .SqlQuery<Reminder>($"""
                SELECT d.subscription_id, d.account_id, d.key, d.overdue, d.at, d.billed_by_provider
                  FROM (
                       SELECT s.id AS subscription_id, s.account_id, true AS overdue, s.past_due_since AS at,
                              s.provider_subscription_id IS NOT NULL AS billed_by_provider,
                              'billing.overdue:' || s.id || ':' || floor(extract(epoch FROM s.past_due_since)) || ':'
                                  || CASE WHEN s.past_due_since <= {now.AddDays(-7)} THEN 7
                                          WHEN s.past_due_since <= {now.AddDays(-3)} THEN 3 ELSE 0 END AS key
                         FROM billing.subscriptions s
                        WHERE s.workspace_id IS NULL AND s.status = 'PastDue' AND s.past_due_since IS NOT NULL
                       UNION ALL
                       SELECT s.id, s.account_id, false, s.current_period_end, s.provider_subscription_id IS NOT NULL,
                              'billing.trial-ending:' || s.id || ':' || floor(extract(epoch FROM s.current_period_end))
                         FROM billing.subscriptions s
                        WHERE s.workspace_id IS NULL AND s.status = 'Trialing' AND NOT s.cancel_at_period_end
                          AND s.current_period_end > {now} AND s.current_period_end <= {now.AddDays(3)}
                       ) d
                  JOIN account.accounts a ON a.id = d.account_id AND a.status <> 'Closed' AND a.deleted_at IS NULL
                 WHERE NOT EXISTS (
                       SELECT 1 FROM notifications.email_outbox o WHERE starts_with(o.deduplication_key, d.key || ':'))
                 ORDER BY d.at, d.subscription_id
                 LIMIT {take}
                """)
            .ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return rows;
    }

    private async Task<bool> SendAsync(Reminder reminder, CancellationToken cancellationToken)
    {
        _context.ChangeTracker.Clear();
        using var system = new SystemContextScope(_tenant, _logger, "billing-reminder.send", Reason);
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        await _rls.ApplyAsync(cancellationToken);

        if (await BillingNoticeWorkspace.FindAsync(_context, reminder.AccountId, cancellationToken) is not { } workspaceId)
            return false;
        var managerIds = (await _managers.ListAsync(reminder.AccountId, workspaceId, cancellationToken)).Select(m => m.UserId).ToArray();
        var recipients = await _context.Database
            .SqlQuery<RecipientRow>($"""
                SELECT u.id AS user_id, u.email, u.name
                  FROM identity.users u
                 WHERE u.id = ANY({managerIds}) AND u.status = 'Active'
                 ORDER BY u.id
                """)
            .ToListAsync(cancellationToken);
        if (recipients.Count == 0) return false;

        var (headline, detail) = Describe(reminder);
        var link = (_frontend.AppBaseUrlOrNull() ?? string.Empty) + $"/workspaces/{workspaceId:D}/billing";
        var template = reminder.Overdue ? "billing.payment-overdue" : "billing.trial-ending";
        foreach (var recipient in recipients)
        {
            await _outbox.QueueRenderedEmailAsync(
                new QueueRenderedEmailRequest(
                    DeduplicationKey: $"{reminder.Key}:{recipient.UserId:N}",
                    RecipientEmail: recipient.Email,
                    RecipientName: recipient.Name,
                    Subject: $"{headline} — Notrelix",
                    BodyHtml: EmailTemplateService.BillingReminder(recipient.Name, headline, detail, link),
                    BodyText: null,
                    WorkspaceId: workspaceId,
                    RecipientUserId: recipient.UserId,
                    SourceContext: "billing",
                    TemplateKey: template),
                cancellationToken);
        }

        await _inbox.AddAsync(
            new BillingNotification(
                reminder.AccountId, workspaceId, reminder.SubscriptionId,
                reminder.Overdue ? NotificationTypes.BillingPaymentOverdueProducedType : NotificationTypes.BillingTrialEndingProducedType,
                reminder.Key, headline, $"{reminder.At.UtcDateTime:yyyy-MM-dd}", _clock.UtcNow),
            recipients.Select(r => r.UserId).ToList(),
            cancellationToken);

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Another worker queued this reminder first.
            return false;
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private static (string Headline, string Detail) Describe(Reminder reminder) => reminder switch
    {
        { Overdue: true } => (
            "A payment is overdue",
            $"A payment for your plan failed on {reminder.At.UtcDateTime:yyyy-MM-dd}. Pay the open invoice or change the card so the account is not restricted."),
        { BilledByProvider: true } => (
            "Your trial ends soon",
            $"Your trial ends on {reminder.At.UtcDateTime:yyyy-MM-dd}. Billing starts then."),
        _ => (
            "Your trial ends soon",
            $"Your trial ends on {reminder.At.UtcDateTime:yyyy-MM-dd}. After that the account is on the Free plan unless a paid plan is started."),
    };
}
