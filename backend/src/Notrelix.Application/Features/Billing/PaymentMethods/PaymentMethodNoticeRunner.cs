using Notrelix.Domain.Billing.Payments;

namespace Notrelix.Application.Features.Billing.PaymentMethods;

/// <summary>A default card that may need a notice, as the worker reads it.</summary>
public sealed record PaymentMethodNoticeCandidate(
    Guid Id, Guid AccountId, Guid WorkspaceId, string Brand, string Last4, int ExpiryMonth, int ExpiryYear,
    DateTimeOffset? DeclinedAt, string? NoticeKey);

public interface IPaymentMethodNoticeStore
{
    /// <summary>
    /// The active default cards that are inside the warning window or declined, in id order after <paramref name="after"/>. A
    /// card already noticed for its period is still listed; the runner skips it.
    /// </summary>
    Task<IReadOnlyList<PaymentMethodNoticeCandidate>> ListCandidatesAsync(
        DateTimeOffset now, Guid? after, int take, CancellationToken cancellationToken);

    /// <summary>
    /// Sends the notice once: claims the period on the card and queues one email to each billing manager of the card's workspace, in one
    /// commit. Returns false when the period was already claimed, the card is no longer an active default, or nobody could be
    /// told (then nothing is claimed and a later pass tries again).
    /// </summary>
    Task<bool> SendAsync(
        PaymentMethodNoticeCandidate card, PaymentMethodWarning warning, string noticeKey, DateTimeOffset now,
        CancellationToken cancellationToken);
}

public sealed record PaymentMethodNoticeSummary(int Sent, int Failed)
{
    public int Total => Sent + Failed;
}

/// <summary>
/// Sends the warning about a default card that is about to expire, has expired or was declined: one notice per card and period
/// (an expiry month, or one failed charge), however often the worker runs. The same rule the page uses decides who is warned
/// (<see cref="PaymentMethodWarnings"/>). A failing card never stops the rest.
/// </summary>
public sealed class PaymentMethodNoticeRunner(IPaymentMethodNoticeStore store, IDateTimeProvider clock, ILogger<PaymentMethodNoticeRunner> logger)
{
    public async Task<PaymentMethodNoticeSummary> RunOnceAsync(int pageSize, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var sent = 0;
        var failed = 0;
        Guid? after = null;
        while (true)
        {
            var page = await store.ListCandidatesAsync(now, after, pageSize, cancellationToken);
            foreach (var card in page)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var warning = PaymentMethodWarnings.Evaluate(card.ExpiryMonth, card.ExpiryYear, card.DeclinedAt, now);
                if (warning == PaymentMethodWarning.None) continue;
                var key = PaymentMethodWarnings.NoticeKey(warning, card.ExpiryMonth, card.ExpiryYear, card.DeclinedAt);
                if (key == card.NoticeKey) continue;

                try
                {
                    if (await store.SendAsync(card, warning, key, now, cancellationToken)) sent++;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    // The exception text is not logged: it may echo an address. The type is enough to diagnose.
                    logger.LogError("A payment method notice could not be sent ({ExceptionType})", ex.GetType().Name);
                    failed++;
                }
            }

            if (page.Count < pageSize) break;
            after = page[^1].Id;
        }

        return new PaymentMethodNoticeSummary(sent, failed);
    }
}
