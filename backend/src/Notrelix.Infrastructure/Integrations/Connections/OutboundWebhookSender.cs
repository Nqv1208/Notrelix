using System.Net;
using System.Net.Sockets;
using Notrelix.Application.Features.Integrations.Connections;
using Notrelix.Domain.Integrations.Webhooks;

namespace Notrelix.Infrastructure.Integrations.Connections;

public enum WebhookSendOutcome
{
    /// <summary>The receiver answered 2xx.</summary>
    Delivered,

    /// <summary>The receiver or the network failed in a way another attempt may fix (5xx, 408, 429, timeout, refused).</summary>
    Transient,

    /// <summary>Another attempt cannot help (4xx, a refused address).</summary>
    Permanent,
}

/// <summary>
/// The answer of one attempt. The status code and the failure class go to the delivery log; the description
/// may name the status and is never a receiver body or a header value.
/// </summary>
public sealed record WebhookSendResult(
    WebhookSendOutcome Outcome,
    string Description,
    int? StatusCode = null,
    OutboundDeliveryFailureClass? FailureClass = null,
    TimeSpan? RetryAfter = null)
{
    public static WebhookSendResult Delivered(int statusCode) => new(WebhookSendOutcome.Delivered, $"HTTP {statusCode}", statusCode);

    /// <summary>The attempt in the shared provider taxonomy (UC-INT-J01).</summary>
    public ProviderOutcome Provider => Outcome switch
    {
        WebhookSendOutcome.Delivered => ProviderOutcome.Success,
        WebhookSendOutcome.Transient => FailureClass == OutboundDeliveryFailureClass.RateLimited
            ? ProviderOutcome.RateLimited
            : ProviderOutcome.Retryable,
        _ => StatusCode is 401 or 403 ? ProviderOutcome.AuthorizationFailed : ProviderOutcome.Terminal,
    };
}

/// <summary>
/// Posts one signed delivery. The address is checked again when the connection is made, against the
/// addresses the name resolved to (so a name that later points inward is refused), redirects are not
/// followed, and the answer's body is never read.
/// </summary>
public sealed class OutboundWebhookSender
{
    public const string HttpClientName = "integrations-outbound-webhook";

    private readonly IHttpClientFactory _factory;

    public OutboundWebhookSender(IHttpClientFactory factory) => _factory = factory;

    public async Task<WebhookSendResult> SendAsync(
        string url, string secret, Guid deliveryId, string eventType, string body, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var timestamp = now.ToUnixTimeSeconds().ToString();
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("User-Agent", "Notrelix-Webhooks/1");
        request.Headers.TryAddWithoutValidation(WebhookSignature.DeliveryHeader, deliveryId.ToString());
        request.Headers.TryAddWithoutValidation(WebhookSignature.EventHeader, eventType);
        request.Headers.TryAddWithoutValidation(WebhookSignature.TimestampHeader, timestamp);
        request.Headers.TryAddWithoutValidation(
            WebhookSignature.SignatureHeader, WebhookSignature.Compute(secret, timestamp, body));

        try
        {
            using var client = _factory.CreateClient(HttpClientName);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            var status = (int)response.StatusCode;
            if (response.IsSuccessStatusCode) return WebhookSendResult.Delivered(status);
            var failure = status switch
            {
                429 or 425 => OutboundDeliveryFailureClass.RateLimited,
                408 => OutboundDeliveryFailureClass.Timeout,
                >= 500 => OutboundDeliveryFailureClass.ReceiverError,
                _ => OutboundDeliveryFailureClass.ReceiverRejected,
            };
            var transient = ProviderOutcomes.FromHttpStatus(status).MayRetry();
            var retryAfter = WebhookRetryAfter.Capped(
                response.Headers.RetryAfter?.Delta,
                response.Headers.RetryAfter?.Date,
                DateTimeOffset.UtcNow);
            return new(transient ? WebhookSendOutcome.Transient : WebhookSendOutcome.Permanent, $"HTTP {status}", status, failure, retryAfter);
        }
        catch (BlockedWebhookAddressException)
        {
            return new(WebhookSendOutcome.Permanent, "The address points to a network the webhook may not reach.", null, OutboundDeliveryFailureClass.AddressRefused);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(WebhookSendOutcome.Transient, "The receiver did not answer in time.", null, OutboundDeliveryFailureClass.Timeout);
        }
        catch (HttpRequestException ex) when (ex.InnerException is BlockedWebhookAddressException)
        {
            return new(WebhookSendOutcome.Permanent, "The address points to a network the webhook may not reach.", null, OutboundDeliveryFailureClass.AddressRefused);
        }
        catch (HttpRequestException)
        {
            return new(WebhookSendOutcome.Transient, "The receiver could not be reached.", null, OutboundDeliveryFailureClass.Unreachable);
        }
    }

    /// <summary>
    /// Resolves the host and refuses the whole answer when any address is not allowed (a name that answers with one public
    /// and one internal address is refused), so the socket never connects to an address the policy forbids.
    /// </summary>
    internal static async Task<IPAddress[]> ResolveAllowedAsync(
        string host, bool allowPrivate, Func<string, CancellationToken, Task<IPAddress[]>> resolve, CancellationToken cancellationToken)
    {
        var addresses = IPAddress.TryParse(host, out var literal) ? [literal] : await resolve(host, cancellationToken);
        if (addresses.Length == 0 || addresses.Any(address => !WebhookAddressPolicy.IsAllowed(address, allowPrivate)))
        {
            throw new BlockedWebhookAddressException();
        }

        return addresses;
    }

    /// <summary>The connect step: resolves the host and refuses any address the policy does not allow.</summary>
    internal static async ValueTask<Stream> ConnectAsync(
        SocketsHttpConnectionContext context, bool allowPrivate, CancellationToken cancellationToken)
    {
        var addresses = await ResolveAllowedAsync(
            context.DnsEndPoint.Host, allowPrivate, (name, ct) => Dns.GetHostAddressesAsync(name, ct), cancellationToken);

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}

public sealed class BlockedWebhookAddressException : Exception
{
    public BlockedWebhookAddressException() : base("The webhook address resolves to a network it may not reach.") { }
}
