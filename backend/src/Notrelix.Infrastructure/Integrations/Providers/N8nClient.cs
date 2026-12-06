using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.Json;
using Notrelix.Application.Features.Integrations.Connections;
using Notrelix.Application.Features.Integrations.N8n.Configuration;
using Notrelix.Application.Features.Integrations.Public.Commands;
using Notrelix.Infrastructure.Options;

namespace Notrelix.Infrastructure.Integrations.Providers;

/// <summary>
/// Infrastructure n8n webhook adapter. Implements the Integrations provider
/// port and translates transport results/exceptions into the provider-semantic
/// outcome classification — business callers never see transport types.
/// </summary>
public sealed class N8nClient : IN8nClient
{
    private readonly HttpClient _httpClient;
    private readonly N8nOptions _options;

    public N8nClient(HttpClient httpClient, IOptions<N8nOptions> options)
    {
        _httpClient = httpClient;
        _options = options.Value;
    }

    public async Task<N8nWebhookDispatchResult> TriggerWebhookAsync(
        string webhookPath,
        string payload,
        CancellationToken cancellationToken = default)
    {
        // AUT-028: the path is appended to the internal n8n address, so it is
        // re-validated here independently of every upstream check. Anything
        // outside the allow-list fails closed before any request is built.
        if (!N8nWebhookPath.IsValid(webhookPath))
        {
            return new N8nWebhookDispatchResult(
                N8nWebhookOutcome.TerminalFailure,
                "n8n webhook path rejected: it is outside the allowed form.");
        }

        var basePath = _options.WebhookBasePath.TrimEnd('/');
        var requestUri = $"{basePath}/{webhookPath}";

        using var content = new StringContent(payload, Encoding.UTF8, "application/json");
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        using var request = new HttpRequestMessage(HttpMethod.Post, requestUri) { Content = content };
        Describe(request, payload);

        try
        {
            using var response = await _httpClient.SendAsync(request, cancellationToken);

            if (response.IsSuccessStatusCode)
                return new N8nWebhookDispatchResult(N8nWebhookOutcome.Succeeded, null);

            // AUT-019: the provider response body is never read, stored or
            // returned; the evidence is the status code and a fixed category.
            var statusCode = (int)response.StatusCode;
            var error = $"n8n returned HTTP {statusCode} ({DescribeStatus(statusCode)}).";
            return new N8nWebhookDispatchResult(ClassifyHttpFailure(statusCode), error);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (TaskCanceledException)
        {
            // Network timeout / provider did not respond: indeterminate whether
            // the provider processed the call. The durable delivery mechanism
            // must NOT auto re-fire; reconciliation is required.
            return new N8nWebhookDispatchResult(
                N8nWebhookOutcome.UnknownOutcome,
                "n8n webhook call timed out before a response arrived.");
        }
        catch (HttpRequestException ex) when (ex.InnerException is SocketException se
            && se.SocketErrorCode is SocketError.ConnectionRefused
                or SocketError.HostNotFound)
        {
            // Unambiguous connection-phase failure: the connection to the
            // provider was never established, so the request did not reach it.
            // Safe to retry.
            return new N8nWebhookDispatchResult(
                N8nWebhookOutcome.RetryableFailure,
                "n8n webhook call failed: connection could not be established.");
        }
        catch (HttpRequestException ex)
        {
            // Ambiguous failure: post-send / connection-reset / unknown HTTP
            // error. Indeterminate whether the provider processed the call.
            return new N8nWebhookDispatchResult(
                N8nWebhookOutcome.UnknownOutcome,
                "n8n webhook call failed (indeterminate): transport error.");
        }
    }

    /// <summary>
    /// INT-027: the operation identity is the execution id the payload carries, so every retry of one operation
    /// shows n8n the same id and it can drop a repeat. The call is signed like an outgoing webhook
    /// (HMAC-SHA256 over timestamp.body); the secret itself is never sent.
    /// </summary>
    private void Describe(HttpRequestMessage request, string payload)
    {
        if (OperationId(payload) is { } operation)
            request.Headers.TryAddWithoutValidation(WebhookSignature.OperationHeader, operation);
        if (string.IsNullOrEmpty(_options.WebhookSecret)) return;
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
        request.Headers.TryAddWithoutValidation(WebhookSignature.TimestampHeader, timestamp);
        request.Headers.TryAddWithoutValidation(
            WebhookSignature.SignatureHeader, WebhookSignature.Compute(_options.WebhookSecret, timestamp, payload));
    }

    private static string? OperationId(string payload)
    {
        try
        {
            using var document = JsonDocument.Parse(payload);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("executionId", out var id)
                && id.ValueKind is JsonValueKind.String or JsonValueKind.Number
                    ? id.ToString()
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string DescribeStatus(int statusCode) =>
        statusCode switch
        {
            408 or 429 => "provider throttled or timed out",
            >= 500 => "provider server error",
            >= 400 => "provider rejected the request",
            _ => "unexpected response",
        };

    private static N8nWebhookOutcome ClassifyHttpFailure(int statusCode) =>
        statusCode switch
        {
            // 429 rate-limit: retryable ONLY when the provider/gateway contract
            // guarantees rejection before execution. Without such a guarantee
            // (the common case), treat as unknown — the provider may have
            // accepted the call before returning 429.
            408 or 429 or >= 500 => N8nWebhookOutcome.UnknownOutcome,
            _ => N8nWebhookOutcome.TerminalFailure,
        };
}
