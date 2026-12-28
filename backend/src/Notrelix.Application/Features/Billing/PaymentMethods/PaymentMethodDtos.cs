using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Billing.Provider;
using Notrelix.Domain.Billing.Payments;

namespace Notrelix.Application.Features.Billing.PaymentMethods;

/// <summary>
/// A card on file: the provider's brand name, the last four digits and the expiry, never more. <see cref="Warning"/> is
/// <c>None</c>, <c>ExpiringSoon</c>, <c>Expired</c> or <c>Declined</c> (see <see cref="PaymentMethodWarnings"/>).
/// </summary>
public sealed record PaymentMethodDto(
    Guid Id, string Brand, string Last4, int ExpiryMonth, int ExpiryYear, bool IsDefault, string Warning, long Version);

/// <summary>The cards on file. <see cref="CanManage"/> is false for a person who may read billing and not change it.</summary>
public sealed record PaymentMethodsDto(IReadOnlyList<PaymentMethodDto> Items, bool CanManage);

/// <summary>The provider's hosted page where the card is entered; the person leaves for it and returns to the billing page.</summary>
public sealed record PaymentMethodSetupDto(string Url);

internal static class PaymentMethodMapper
{
    public static PaymentMethodsDto ToDto(IReadOnlyList<StoredPaymentMethod> methods, DateTimeOffset now, bool canManage) =>
        new(methods
            .Select(m => new PaymentMethodDto(
                m.Id, m.Brand, m.Last4, m.ExpiryMonth, m.ExpiryYear, m.IsDefault,
                PaymentMethodWarnings.Evaluate(m.ExpiryMonth, m.ExpiryYear, m.DeclinedAt, now).ToString(), m.Version))
            .ToList(), canManage);

    /// <summary>
    /// What a failed provider call is called to the person. A call that may succeed on retry is a "try again" (429 with a
    /// delay); the rest are named business rules, so the page can say what is wrong without the provider's own words.
    /// </summary>
    public static ApplicationError FromProvider(string code, bool retryable) => code switch
    {
        BillingProviderErrors.NotConfigured => new ApplicationError(
            "billing.payments.not-configured", "Payments are not set up for this environment.", ApplicationErrorType.BusinessRule),
        _ when retryable => new ApplicationError(
            "billing.payments.unavailable", "The payment provider is busy. Try again in a moment.",
            ApplicationErrorType.TooManyRequests, RetryAfter: TimeSpan.FromSeconds(5)),
        _ => new ApplicationError(
            "billing.payments.provider-rejected", "The payment provider did not accept the request.", ApplicationErrorType.BusinessRule),
    };

    /// <summary>
    /// The same refusal as an exception, for a step that follows a local change: a returned failure would commit that change, an
    /// exception rolls it back. The public answer (status, <c>ruleCode</c>, the delay) is the one <see cref="FromProvider"/> gives.
    /// </summary>
    public static Exception RollBack(string code, bool retryable)
    {
        var refusal = FromProvider(code, retryable);
        return refusal.RetryAfter is { } wait
            ? new TooManyRequestsException(refusal.Message, refusal.Code, wait)
            : new Notrelix.Domain.Common.Exceptions.BusinessRuleException(refusal.Code, refusal.Message);
    }
}
