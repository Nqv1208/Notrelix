namespace Notrelix.Application.Features.Billing.Public;

/// <summary>
/// Why Billing refuses one more unit of a capability. The one vocabulary of every commercial refusal: a consumer picks the
/// message and the next step from it and never reads a plan, a limit or a subscription. "Billing could not decide" is not a
/// refusal of the plan: it is a <see cref="BillingUnavailableException"/>, which refuses the request and asks for a retry.
/// </summary>
public enum BillingRefusal
{
    /// <summary>The plan of the account does not include the capability at all.</summary>
    NotIncluded,

    /// <summary>The plan includes the capability and all of it is in use.</summary>
    LimitReached,

    /// <summary>A payment of the account is overdue past its grace. New seats open again when it settles.</summary>
    PaymentOverdue
}

/// <summary>
/// The answer of a Billing gate: allowed, or refused with its reason. It is a class on purpose, so an answer that is missing
/// is a null that fails the request and never reads as "allowed".
/// </summary>
public sealed class BillingDecision
{
    private BillingDecision(BillingRefusal? refusal) => Refusal = refusal;

    public static BillingDecision Allowed { get; } = new(null);

    /// <summary>Null exactly when the request is allowed.</summary>
    public BillingRefusal? Refusal { get; }

    public bool IsAllowed => Refusal is null;

    public static BillingDecision Refused(BillingRefusal refusal) => new(refusal);
}

/// <summary>
/// The public word of a refusal: the <c>planReason</c> member of the problem response, the same on every route. An overdue
/// payment is <c>on_hold</c> for everyone, because an invited person must not learn that the account owes money.
/// </summary>
public static class BillingRefusalReasons
{
    public const string Member = "planReason";

    public const string NotIncluded = "not_included";
    public const string LimitReached = "limit_reached";
    public const string OnHold = "on_hold";
    public const string Unavailable = "unavailable";

    public static string Of(BillingRefusal refusal) => refusal switch
    {
        BillingRefusal.NotIncluded => NotIncluded,
        BillingRefusal.PaymentOverdue => OnHold,
        _ => LimitReached,
    };

    /// <summary>The problem member of a refusal, for an exception that carries extra facts.</summary>
    public static IReadOnlyDictionary<string, object?> Details(BillingRefusal refusal) =>
        new Dictionary<string, object?> { [Member] = Of(refusal) };
}
