using System.Net;
using Notrelix.Application.Features.Integrations.Connections;
using Notrelix.Application.Features.Integrations.Public.Commands;
using Notrelix.Domain.Integrations.Webhooks;
using Notrelix.Infrastructure.Integrations.Connections;

namespace Notrelix.Infrastructure.Tests.Integrations.Connections;

/// <summary>One taxonomy for every adapter: Success, Retryable, Terminal, RateLimited, AuthorizationFailed, UnknownOutcome.</summary>
public class ProviderOutcomeTests
{
    [Theory]
    [InlineData(200, ProviderOutcome.Success)]
    [InlineData(204, ProviderOutcome.Success)]
    [InlineData(404, ProviderOutcome.Terminal)]
    [InlineData(400, ProviderOutcome.Terminal)]
    [InlineData(302, ProviderOutcome.Terminal)]
    [InlineData(503, ProviderOutcome.Retryable)]
    [InlineData(500, ProviderOutcome.Retryable)]
    [InlineData(408, ProviderOutcome.Retryable)]
    [InlineData(429, ProviderOutcome.RateLimited)]
    [InlineData(425, ProviderOutcome.RateLimited)]
    [InlineData(401, ProviderOutcome.AuthorizationFailed)]
    [InlineData(403, ProviderOutcome.AuthorizationFailed)]
    public void AnHttpStatus_MapsToOneOutcome(int status, ProviderOutcome expected)
        => ProviderOutcomes.FromHttpStatus(status).Should().Be(expected);

    [Theory]
    [InlineData(ProviderOutcome.Retryable, true)]
    [InlineData(ProviderOutcome.RateLimited, true)]
    [InlineData(ProviderOutcome.Terminal, false)]
    [InlineData(ProviderOutcome.AuthorizationFailed, false)]
    [InlineData(ProviderOutcome.UnknownOutcome, false)]
    [InlineData(ProviderOutcome.Success, false)]
    public void OnlyRetryableAndRateLimited_MayBeTriedAgain(ProviderOutcome outcome, bool mayRetry)
        => outcome.MayRetry().Should().Be(mayRetry);

    [Theory]
    [InlineData(N8nWebhookOutcome.Succeeded, ProviderOutcome.Success)]
    [InlineData(N8nWebhookOutcome.RetryableFailure, ProviderOutcome.Retryable)]
    [InlineData(N8nWebhookOutcome.TerminalFailure, ProviderOutcome.Terminal)]
    [InlineData(N8nWebhookOutcome.UnknownOutcome, ProviderOutcome.UnknownOutcome)]
    public void AnN8nResult_MapsToOneOutcome(N8nWebhookOutcome n8n, ProviderOutcome expected)
        => ProviderOutcomes.FromN8n(n8n).Should().Be(expected);

    [Fact]
    public async Task AWebhookReceiver_Answering404_IsTerminal_And503_IsRetryable()
    {
        (await Send(HttpStatusCode.NotFound)).Provider.Should().Be(ProviderOutcome.Terminal);
        (await Send(HttpStatusCode.ServiceUnavailable)).Provider.Should().Be(ProviderOutcome.Retryable);
        (await Send(HttpStatusCode.TooManyRequests)).Provider.Should().Be(ProviderOutcome.RateLimited);
        (await Send(HttpStatusCode.Unauthorized)).Provider.Should().Be(ProviderOutcome.AuthorizationFailed);
        (await Send(HttpStatusCode.NoContent)).Provider.Should().Be(ProviderOutcome.Success);
    }

    [Fact]
    public void ARefusedAddress_IsTerminal_AndATimeoutIsRetryable()
    {
        new WebhookSendResult(WebhookSendOutcome.Permanent, "refused", null, OutboundDeliveryFailureClass.AddressRefused)
            .Provider.Should().Be(ProviderOutcome.Terminal);
        new WebhookSendResult(WebhookSendOutcome.Transient, "timeout", null, OutboundDeliveryFailureClass.Timeout)
            .Provider.Should().Be(ProviderOutcome.Retryable);
    }

    private static Task<WebhookSendResult> Send(HttpStatusCode code)
        => new OutboundWebhookSender(new Factory(new Handler(code))).SendAsync(
            "https://hooks.example.test/in", "secret", Guid.NewGuid(), "item.created", "{}", DateTimeOffset.UnixEpoch, CancellationToken.None);

    private sealed class Handler(HttpStatusCode code) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(code));
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }
}
