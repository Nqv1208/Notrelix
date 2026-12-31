using Notrelix.Application.Common.SystemOperations;
using Notrelix.Application.Features.Collaboration.Public.Notifications;
using Notrelix.Domain.Collaboration.Preferences;
using Notrelix.Application.Features.Billing.PaymentMethods;
using Notrelix.Application.Features.Billing.Subscriptions;
using Notrelix.Domain.Billing.Payments;
using Notrelix.Infrastructure.Configuration;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>
/// Reads the default cards that need a notice and sends one, under the background login. Sending is one unit of work: the
/// period is claimed on the card with a conditional update (a concurrent worker finds it claimed and sends nothing) and one email
/// per billing manager of the card's workspace is queued in the same commit, so a notice is queued once or not at all. The email names the
/// card by brand and last four digits only.
/// </summary>
internal sealed class PaymentMethodNoticeStore(
    ApplicationDbContext context,
    ICurrentTenantContext tenant,
    IRlsSessionContext rls,
    IEmailOutboxWriter outbox,
    IOptions<FrontendOptions> frontend,
    BillingManagerReader managers,
    ILogger<PaymentMethodNoticeStore> logger, IBillingNotificationIntents inbox) : IPaymentMethodNoticeStore
{
    private static readonly SystemOperationReason NoticeReason =
        new("Billing", "Warn the billing managers about a payment method that expires or was declined");

    private sealed record CandidateRow(
        Guid Id, Guid AccountId, Guid WorkspaceId, string Brand, string Last4, int ExpiryMonth, int ExpiryYear,
        DateTimeOffset? DeclinedAt, string? NoticeKey);

    private sealed record RecipientRow(Guid UserId, string Email, string Name);

    public async Task<IReadOnlyList<PaymentMethodNoticeCandidate>> ListCandidatesAsync(
        DateTimeOffset now, Guid? after, int take, CancellationToken cancellationToken)
    {
        using var system = new SystemContextScope(tenant, logger, "payment-method-notice.list", NoticeReason);
        await using var read = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);
        // A month index is year * 12 + month. The warning starts in the month before the expiry month (see PaymentMethodWarnings),
        // so a card is a candidate when its expiry month index minus one has been reached; a declined card always is.
        var monthIndex = now.UtcDateTime.Year * 12 + now.UtcDateTime.Month;
        var afterId = after ?? Guid.Empty;
        var rows = await context.Database
            .SqlQuery<CandidateRow>($"""
                SELECT id, account_id, workspace_id, brand, last4, expiry_month, expiry_year, declined_at, notice_key
                  FROM billing.payment_methods
                 WHERE is_default AND status = 'Active' AND id > {afterId}
                   AND (declined_at IS NOT NULL OR expiry_year * 12 + expiry_month - 1 <= {monthIndex})
                 ORDER BY id
                 LIMIT {take}
                """)
            .ToListAsync(cancellationToken);
        await read.CommitAsync(cancellationToken);
        return rows
            .Select(r => new PaymentMethodNoticeCandidate(
                r.Id, r.AccountId, r.WorkspaceId, r.Brand, r.Last4, r.ExpiryMonth, r.ExpiryYear, r.DeclinedAt, r.NoticeKey))
            .ToList();
    }

    public async Task<bool> SendAsync(
        PaymentMethodNoticeCandidate card, PaymentMethodWarning warning, string noticeKey, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        context.ChangeTracker.Clear();
        using var system = new SystemContextScope(tenant, logger, "payment-method-notice.send", NoticeReason);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);

        var managerIds = (await managers.ListAsync(card.AccountId, card.WorkspaceId, cancellationToken)).Select(m => m.UserId).ToArray();
        var recipients = await context.Database
            .SqlQuery<RecipientRow>($"""
                SELECT u.id AS user_id, u.email, u.name
                  FROM identity.users u
                 WHERE u.id = ANY({managerIds}) AND u.status = 'Active'
                 ORDER BY u.id
                """)
            .ToListAsync(cancellationToken);
        if (recipients.Count == 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        var claimed = await context.Database.ExecuteSqlAsync($"""
            UPDATE billing.payment_methods
               SET notice_key = {noticeKey}, updated_at = {now}, version = version + 1
             WHERE id = {card.Id} AND is_default AND status = 'Active' AND notice_key IS DISTINCT FROM {noticeKey}
            """, cancellationToken);
        if (claimed == 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        var (headline, detail) = Describe(warning, card.ExpiryMonth, card.ExpiryYear);
        var label = $"{BrandName(card.Brand)} ending {card.Last4}";
        var link = (frontend.AppBaseUrlOrNull() ?? string.Empty) + $"/workspaces/{card.WorkspaceId:D}/billing";
        var html = (string name) => EmailTemplateService.PaymentMethodNotice(name, headline, detail, label, link);
        foreach (var recipient in recipients)
        {
            await outbox.QueueRenderedEmailAsync(
                new QueueRenderedEmailRequest(
                    DeduplicationKey: $"billing.payment-method-notice:{card.Id:N}:{noticeKey}:{recipient.UserId:N}",
                    RecipientEmail: recipient.Email,
                    RecipientName: recipient.Name,
                    Subject: $"{headline} — Notrelix",
                    BodyHtml: html(recipient.Name),
                    BodyText: null,
                    WorkspaceId: card.WorkspaceId,
                    RecipientUserId: recipient.UserId,
                    SourceContext: "billing",
                    TemplateKey: "billing.payment-method-notice"),
                cancellationToken);
        }

        await inbox.AddAsync(
            new BillingNotification(
                card.AccountId, card.WorkspaceId, card.Id, NotificationTypes.BillingCardAttentionProducedType,
                $"{card.Id:N}:{noticeKey}", headline, $"{BrandName(card.Brand)} •{card.Last4}", now),
            recipients.Select(r => r.UserId).ToList(),
            cancellationToken);

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private static (string Headline, string Detail) Describe(PaymentMethodWarning warning, int month, int year) => warning switch
    {
        PaymentMethodWarning.Declined => (
            "A payment was declined",
            "The last charge on the card on file was declined. Add or choose another card so billing can continue."),
        PaymentMethodWarning.Expired => (
            "The card on file has expired",
            $"The card on file expired in {month:D2}/{year}. Add a new card so billing can continue."),
        _ => (
            "The card on file expires soon",
            $"The card on file expires in {month:D2}/{year}. Add a new card before then so billing can continue."),
    };

    private static string BrandName(string brand) => brand switch
    {
        "visa" => "Visa",
        "mastercard" => "Mastercard",
        "amex" => "American Express",
        "discover" => "Discover",
        "diners" => "Diners Club",
        "jcb" => "JCB",
        "unionpay" => "UnionPay",
        _ => "Card",
    };
}
