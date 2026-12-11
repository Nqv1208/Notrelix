using Notrelix.Application.Common.Models;
using Notrelix.Application.Common.Requests.Scoping;

namespace Notrelix.Application.Features.Billing.Webhooks;

/// <summary>
/// A provider webhook delivery. It carries no user and no tenant: the only authority is the signature the provider put over the
/// raw body, checked by <see cref="IBillingWebhookVerifier"/> before anything is stored. Nothing in the request chooses an account.
/// </summary>
public record HandleBillingWebhookCommand(string RawBody, string? SignatureHeader)
    : ICommand<Result>, IWriteRequest, IAnonymousRequest, IGlobalRequest;

public class HandleBillingWebhookCommandHandler(IBillingWebhookVerifier verifier, IBillingWebhookReceiptStore receipts)
    : IRequestHandler<HandleBillingWebhookCommand, Result>
{
    public const string NotConfigured = "billing.webhook.not-configured";
    public const string Rejected = "billing.webhook.rejected";

    public async Task<Result> Handle(HandleBillingWebhookCommand request, CancellationToken cancellationToken)
    {
        var verification = verifier.Verify(request.RawBody, request.SignatureHeader);
        switch (verification.Status)
        {
            case BillingWebhookStatus.NotConfigured:
                return Result.Failure(NotConfigured);
            case BillingWebhookStatus.Verified when verification.Event is not null:
                await receipts.StoreAsync(verification.Event, cancellationToken);
                return Result.Success();
            default:
                return Result.Failure(Rejected);
        }
    }
}

public class HandleBillingWebhookCommandValidator : AbstractValidator<HandleBillingWebhookCommand>
{
    // An empty body is not a validation error here: it is refused by the verifier, after the not-configured check.
    public HandleBillingWebhookCommandValidator() => RuleFor(x => x.RawBody).NotNull();
}

public enum BillingWebhookStatus
{
    /// <summary>No webhook signing secret is configured: the endpoint cannot verify anything and answers 503.</summary>
    NotConfigured,

    /// <summary>Missing, malformed, stale or wrongly signed. Nothing is stored and nothing is said about why.</summary>
    Rejected,

    Verified
}

public sealed record BillingWebhookVerification(BillingWebhookStatus Status, VerifiedBillingEvent? Event);

/// <summary>A delivery whose signature and age were verified, with the fields every later step reads.</summary>
public sealed record VerifiedBillingEvent(
    string ProviderEventId,
    string ProviderEventType,
    DateTimeOffset ProviderCreatedAt,
    string? ObjectId,
    string RawBody);

/// <summary>Checks a delivery's signature over its raw body, and its age. Implemented by the provider adapter.</summary>
public interface IBillingWebhookVerifier
{
    BillingWebhookVerification Verify(string rawBody, string? signatureHeader);
}

/// <summary>Stores a verified delivery as a receipt. Runs under the background login, never under a tenant.</summary>
public interface IBillingWebhookReceiptStore
{
    Task<BillingReceiptOutcome> StoreAsync(VerifiedBillingEvent verifiedEvent, CancellationToken cancellationToken);
}

public enum BillingReceiptOutcome
{
    Stored,

    /// <summary>The provider event id was already stored: the delivery changed nothing.</summary>
    Duplicate
}
