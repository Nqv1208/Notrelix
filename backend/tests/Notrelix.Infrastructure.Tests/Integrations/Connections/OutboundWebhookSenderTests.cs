using System.Net;
using System.Security.Cryptography;
using System.Text;
using Notrelix.Domain.Integrations.Webhooks;
using Notrelix.Infrastructure.Integrations.Connections;

namespace Notrelix.Infrastructure.Tests.Integrations.Connections;

/// <summary>
/// One outbound delivery: how it is signed and how each answer of the receiver is classified. The receiver's
/// body and headers never reach the result, and the signing secret never leaves the signature header.
/// </summary>
public class OutboundWebhookSenderTests
{
    private const string Secret = "whsec_test-signing-secret";
    private const string Body = "{\"id\":\"d1\",\"type\":\"item.created\"}";
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid DeliveryId = Guid.Parse("0f0f0f0f-1111-2222-3333-444444444444");

    private static async Task<(WebhookSendResult Result, HttpRequestMessage Sent, string SentBody)> Send(
        Func<HttpRequestMessage, HttpResponseMessage>? answer = null,
        Func<HttpRequestMessage, Exception>? fail = null,
        CancellationToken cancellationToken = default)
    {
        HttpRequestMessage? sent = null;
        string? sentBody = null;
        var handler = new StubHandler(request =>
        {
            sent = request;
            sentBody = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            if (fail is not null) throw fail(request);
            return answer!(request);
        });
        var sender = new OutboundWebhookSender(new StubFactory(handler));

        var result = await sender.SendAsync(
            "https://hooks.example.test/inbox", Secret, DeliveryId, "item.created", Body, Now, cancellationToken);
        return (result, sent!, sentBody!);
    }

    private static HttpResponseMessage Status(HttpStatusCode code) => new(code)
    {
        Content = new StringContent("receiver-private-body"),
    };

    [Fact]
    public async Task ADelivery_IsPostedWithTheDocumentedHeaders_AndTheExactBody()
    {
        var (result, sent, sentBody) = await Send(_ => Status(HttpStatusCode.OK));

        result.Outcome.Should().Be(WebhookSendOutcome.Delivered);
        result.StatusCode.Should().Be(200);
        sent.Method.Should().Be(HttpMethod.Post);
        sent.RequestUri!.ToString().Should().Be("https://hooks.example.test/inbox");
        sentBody.Should().Be(Body);
        sent.Headers.GetValues("X-Notrelix-Delivery").Should().ContainSingle().Which.Should().Be(DeliveryId.ToString());
        sent.Headers.GetValues("X-Notrelix-Event").Should().ContainSingle().Which.Should().Be("item.created");
        sent.Headers.GetValues("X-Notrelix-Timestamp").Should().ContainSingle().Which.Should().Be(Now.ToUnixTimeSeconds().ToString());
    }

    [Fact]
    public async Task TheSignature_IsAnHmacOverTimestampDotBody_ThatTheReceiverCanRecompute()
    {
        var (_, sent, sentBody) = await Send(_ => Status(HttpStatusCode.OK));

        var timestamp = sent.Headers.GetValues("X-Notrelix-Timestamp").Single();
        var recomputed = "sha256=" + Convert.ToHexStringLower(
            HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), Encoding.UTF8.GetBytes($"{timestamp}.{sentBody}")));
        sent.Headers.GetValues("X-Notrelix-Signature").Should().ContainSingle().Which.Should().Be(recomputed);
    }

    [Fact]
    public async Task TheSigningSecret_IsNeverSentInTheClear()
    {
        var (_, sent, sentBody) = await Send(_ => Status(HttpStatusCode.OK));

        var everyHeader = string.Join('\n', sent.Headers.Select(h => $"{h.Key}: {string.Join(',', h.Value)}"));
        everyHeader.Should().NotContain(Secret);
        sentBody.Should().NotContain(Secret);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, OutboundDeliveryFailureClass.ReceiverError)]
    [InlineData(HttpStatusCode.BadGateway, OutboundDeliveryFailureClass.ReceiverError)]
    [InlineData(HttpStatusCode.ServiceUnavailable, OutboundDeliveryFailureClass.ReceiverError)]
    [InlineData(HttpStatusCode.RequestTimeout, OutboundDeliveryFailureClass.Timeout)]
    [InlineData(HttpStatusCode.TooManyRequests, OutboundDeliveryFailureClass.RateLimited)]
    public async Task ATransientAnswer_IsClassified_AndMayBeRedelivered(HttpStatusCode status, OutboundDeliveryFailureClass expected)
    {
        var (result, _, _) = await Send(_ => Status(status));

        result.Outcome.Should().Be(WebhookSendOutcome.Transient);
        result.FailureClass.Should().Be(expected);
        result.StatusCode.Should().Be((int)status);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Gone)]
    [InlineData(HttpStatusCode.MovedPermanently)]
    [InlineData(HttpStatusCode.Redirect)]
    public async Task APermanentAnswer_IsNotRedelivered_ARedirectIncluded(HttpStatusCode status)
    {
        var (result, _, _) = await Send(_ => Status(status));

        result.Outcome.Should().Be(WebhookSendOutcome.Permanent);
        result.FailureClass.Should().Be(OutboundDeliveryFailureClass.ReceiverRejected);
    }

    [Fact]
    public async Task ARetryAfterHeader_IsCarriedOnATooManyRequestsAnswer()
    {
        var (result, _, _) = await Send(_ =>
        {
            var response = Status(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(42));
            return response;
        });

        result.RetryAfter.Should().Be(TimeSpan.FromSeconds(42));
    }

    [Fact]
    public async Task TheReceiversBodyAndHeaders_NeverReachTheResult()
    {
        var (result, _, _) = await Send(_ =>
        {
            var response = Status(HttpStatusCode.InternalServerError);
            response.Headers.TryAddWithoutValidation("X-Private", "receiver-private-header");
            return response;
        });

        result.Description.Should().Be("HTTP 500");
        result.Description.Should().NotContain("receiver-private");
    }

    [Fact]
    public async Task AnAddressThatResolvesInward_IsRefusedAtOnce_NotRetried()
    {
        var (result, _, _) = await Send(fail: _ => new HttpRequestException("blocked", new BlockedWebhookAddressException()));

        result.Outcome.Should().Be(WebhookSendOutcome.Permanent);
        result.FailureClass.Should().Be(OutboundDeliveryFailureClass.AddressRefused);
        result.StatusCode.Should().BeNull();
    }

    [Fact]
    public async Task ABlockedAddressRaisedDirectly_IsRefusedAtOnce_NotRetried()
    {
        var (result, _, _) = await Send(fail: _ => new BlockedWebhookAddressException());

        result.Outcome.Should().Be(WebhookSendOutcome.Permanent);
        result.FailureClass.Should().Be(OutboundDeliveryFailureClass.AddressRefused);
    }

    [Fact]
    public async Task AnUnreachableReceiver_IsTransient()
    {
        var (result, _, _) = await Send(fail: _ => new HttpRequestException("connection refused 10.0.0.1"));

        result.Outcome.Should().Be(WebhookSendOutcome.Transient);
        result.FailureClass.Should().Be(OutboundDeliveryFailureClass.Unreachable);
        result.Description.Should().NotContain("10.0.0.1", "a network detail of the receiver side is not reported");
    }

    [Fact]
    public async Task AReceiverThatDoesNotAnswerInTime_IsATransientTimeout()
    {
        var (result, _, _) = await Send(fail: _ => new TaskCanceledException("timed out"));

        result.Outcome.Should().Be(WebhookSendOutcome.Transient);
        result.FailureClass.Should().Be(OutboundDeliveryFailureClass.Timeout);
    }

    [Fact]
    public async Task ACancelledSend_IsNotReportedAsATimeout()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var act = () => Send(fail: _ => new OperationCanceledException(cts.Token), cancellationToken: cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(respond(request));
    }

    private sealed class StubFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }
}
