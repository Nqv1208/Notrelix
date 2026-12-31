using System.Security.Cryptography;
using System.Text;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Events.Integrations;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Public.Webhooks;

using Notrelix.Application.Common.Requests.Scoping;

namespace Notrelix.Application.Features.Integrations.Repositories.Commands.ReceiveRepositoryWebhook;

/// <summary>A GitHub delivery as it arrived: signature over the exact bytes, stored once, handled after commit.</summary>
public record ReceiveRepositoryWebhookCommand(string WebhookPath, string EventName, string Signature, string RawBody)
    : ICommand<Result>, IWriteRequest, IAnonymousRequest, IGlobalRequest;

public sealed class ReceiveRepositoryWebhookCommandHandler(
    IRepositoryWebhookSecrets secrets,
    IRepositoryWebhookBinding binding,
    ICalendarWebhookIntake intake,
    IIntegrationEventCollector events,
    IDateTimeProvider clock) : IRequestHandler<ReceiveRepositoryWebhookCommand, Result>
{
    public const string Provider = "github";

    public async Task<Result> Handle(ReceiveRepositoryWebhookCommand request, CancellationToken cancellationToken)
    {
        // The signature is checked before the database is asked anything.
        if (secrets.SecretFor(request.WebhookPath) is not { } secret || !IsSignedBy(secret, request.RawBody, request.Signature))
            return Result.Failure("integrations.webhook.rejected");

        var target = await binding.EnterAsync(request.WebhookPath, cancellationToken);
        if (target is null) return Result.Failure("integrations.webhook.rejected");

        // The delivery header is not signed, so identity is the signed body: a replay under a new header changes nothing.
        var identity = $"{target.RepositoryId:N}:{request.EventName}:"
            + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(request.RawBody)));
        var now = clock.UtcNow;
        var claim = await intake.AcceptAsync(
            new CalendarWebhookReceiptClaim(
                target.AccountId, target.WorkspaceId, target.ConnectionId, Provider, identity, request.RawBody, now),
            cancellationToken);
        if (claim.Outcome == CalendarWebhookIntakeOutcome.Accepted)
        {
            events.Add(new RepositoryWebhookReceivedV1(
                Guid.CreateVersion7(), claim.ReceiptId!.Value, target.RepositoryId, request.EventName,
                target.AccountId, target.WorkspaceId, now, Guid.CreateVersion7()));
        }

        return Result.Success();
    }

    /// <summary>GitHub's <c>X-Hub-Signature-256: sha256=&lt;hex of HMAC over the raw body&gt;</c>.</summary>
    public static bool IsSignedBy(string secret, string rawBody, string signature)
    {
        var expected = "sha256=" + Convert.ToHexStringLower(
            HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(rawBody)));
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.UTF8.GetBytes(signature));
    }
}
