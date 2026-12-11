using System.Text;
using Notrelix.API.Middleware;
using Notrelix.API.RateLimiting;
using Notrelix.Application.Features.Billing.Webhooks;

namespace Notrelix.API.Endpoints.Billing.Webhooks;

/// <summary>
/// The payment provider's webhook. Anonymous and outside the user pipeline: the only authority is the signature over the raw body,
/// verified by the command. Every refusal is an empty response with no reason, so a probe learns nothing. A missing signing secret is
/// 503 (the endpoint is not usable yet). The body is read as bytes, bounded at 1 MiB; a larger one is 413 before it is verified.
/// </summary>
public static class MapStripeWebhookEndpoint
{
    public const string Route = "/api/v1/billing/webhooks/stripe";
    public const string SignatureHeader = "Stripe-Signature";
    public const int MaxBodyBytes = 1024 * 1024;

    public static IEndpointRouteBuilder MapStripeWebhookRoute(this IEndpointRouteBuilder app)
    {
        app.MapPublicPost(Route, HandleAsync)
            .WithTags("Billing")
            .WithName("Billing.Webhooks.Stripe")
            .WithSummary("Receives a signed payment provider event")
            .WithDescription("Called by the payment provider only. Stored once per provider event id; anything unverified is refused without a reason.")
            .ExcludeFromDescription()
            .AllowAnonymous()
            .WithMetadata(new SignatureAuthenticatedWebhookAttribute())
            .WithMetadata(new RateLimitPolicyAttribute("StripeWebhookByIp"));
        return app;
    }

    private static async Task<IResult> HandleAsync(HttpRequest request, ISender sender, CancellationToken cancellationToken)
    {
        byte[]? raw;
        try
        {
            raw = await WebhookBoundedBodyReader.ReadAsync(request, MaxBodyBytes, cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Results.StatusCode(StatusCodes.Status408RequestTimeout);
        }

        if (raw is null) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);

        string body;
        try
        {
            body = new UTF8Encoding(false, true).GetString(raw);
        }
        catch (DecoderFallbackException)
        {
            return Results.BadRequest();
        }

        var signature = request.Headers[SignatureHeader].ToString();
        var result = await sender.Send(new HandleBillingWebhookCommand(body, signature), cancellationToken);
        if (result.Succeeded) return Results.Ok();

        return result.Errors.Contains(HandleBillingWebhookCommandHandler.NotConfigured)
            ? Results.StatusCode(StatusCodes.Status503ServiceUnavailable)
            : Results.BadRequest();
    }
}
