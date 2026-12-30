using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Notrelix.Application.Features.Billing.Webhooks;
using Notrelix.Infrastructure.Billing.Stripe;

namespace Notrelix.Infrastructure.Tests.Billing.Stripe;

/// <summary>
/// Stripe's documented signature scheme: a <c>v1</c> HMAC-SHA256 over "{t}.{rawBody}" keyed with the endpoint secret, a timestamp
/// within five minutes, and any matching <c>v1</c>. The signatures here are computed in the test, never by calling Stripe.
/// </summary>
public class StripeWebhookVerifierTests
{
    private const string Secret = "whsec_test_fake";
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);

    private const string Body =
        "{\"id\":\"evt_test_1\",\"type\":\"invoice.paid\",\"created\":1799683190,\"data\":{\"object\":{\"id\":\"in_test_1\"}}}";

    private static StripeWebhookVerifier Verifier(string? secret = Secret) => new(
        new Monitor(new StripeBillingOptions { WebhookSecret = secret }), new FixedClock(Now));

    private static string Sign(long timestamp, string body, string secret = Secret) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{body}")));

    private static long Stamp(TimeSpan offset) => Now.Add(offset).ToUnixTimeSeconds();

    private static string Header(long timestamp, params string[] signatures) =>
        $"t={timestamp}," + string.Join(",", signatures.Select(s => $"v1={s}"));

    [Fact]
    public void ACorrectlySignedFreshDelivery_IsVerified_AndCarriesTheEventFields()
    {
        var timestamp = Stamp(TimeSpan.Zero);

        var result = Verifier().Verify(Body, Header(timestamp, Sign(timestamp, Body)));

        result.Status.Should().Be(BillingWebhookStatus.Verified);
        result.Event.Should().NotBeNull();
        result.Event!.ProviderEventId.Should().Be("evt_test_1");
        result.Event.ProviderEventType.Should().Be("invoice.paid");
        result.Event.ObjectId.Should().Be("in_test_1");
        result.Event.ProviderCreatedAt.Should().Be(DateTimeOffset.FromUnixTimeSeconds(1799683190));
        result.Event.RawBody.Should().Be(Body);
    }

    [Fact]
    public void AnyMatchingV1_IsAccepted_WhenOthersDoNotMatch()
    {
        var timestamp = Stamp(TimeSpan.Zero);
        var header = $"t={timestamp},v1={new string('0', 64)},v1={Sign(timestamp, Body)},v0=ignored";

        Verifier().Verify(Body, header).Status.Should().Be(BillingWebhookStatus.Verified);
    }

    [Fact]
    public void ASignatureFromAnotherSecret_IsRejected()
    {
        var timestamp = Stamp(TimeSpan.Zero);

        Verifier().Verify(Body, Header(timestamp, Sign(timestamp, Body, "whsec_other_fake"))).Status
            .Should().Be(BillingWebhookStatus.Rejected);
    }

    [Fact]
    public void ATamperedBody_IsRejected()
    {
        var timestamp = Stamp(TimeSpan.Zero);
        var signature = Sign(timestamp, Body);

        Verifier().Verify(Body.Replace("invoice.paid", "invoice.voided"), Header(timestamp, signature)).Status
            .Should().Be(BillingWebhookStatus.Rejected);
    }

    [Fact]
    public void ATimestampMoreThanFiveMinutesOld_IsRejected_EvenWithAValidSignature()
    {
        var timestamp = Stamp(TimeSpan.FromMinutes(-6));

        Verifier().Verify(Body, Header(timestamp, Sign(timestamp, Body))).Status.Should().Be(BillingWebhookStatus.Rejected);
    }

    [Fact]
    public void ATimestampFourMinutesOld_IsStillAccepted()
    {
        var timestamp = Stamp(TimeSpan.FromMinutes(-4));

        Verifier().Verify(Body, Header(timestamp, Sign(timestamp, Body))).Status.Should().Be(BillingWebhookStatus.Verified);
    }

    [Fact]
    public void ATimestampFarInTheFuture_IsRejected()
    {
        var timestamp = Stamp(TimeSpan.FromMinutes(6));

        Verifier().Verify(Body, Header(timestamp, Sign(timestamp, Body))).Status.Should().Be(BillingWebhookStatus.Rejected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("v1=abc")]
    [InlineData("t=notanumber,v1=abc")]
    [InlineData("t=1799683190")]
    public void AMissingOrMalformedHeader_IsRejected(string? header)
    {
        Verifier().Verify(Body, header).Status.Should().Be(BillingWebhookStatus.Rejected);
    }

    [Fact]
    public void AnEmptyBody_IsRejected()
    {
        var timestamp = Stamp(TimeSpan.Zero);

        Verifier().Verify(string.Empty, Header(timestamp, Sign(timestamp, string.Empty))).Status
            .Should().Be(BillingWebhookStatus.Rejected);
    }

    [Fact]
    public void AValidSignatureOverANonEventBody_IsRejected()
    {
        const string notAnEvent = "{\"kind\":\"something\"}";
        var timestamp = Stamp(TimeSpan.Zero);

        Verifier().Verify(notAnEvent, Header(timestamp, Sign(timestamp, notAnEvent))).Status
            .Should().Be(BillingWebhookStatus.Rejected);
    }

    [Fact]
    public void WithNoSecretConfigured_EveryDeliveryIsNotConfigured()
    {
        var timestamp = Stamp(TimeSpan.Zero);

        Verifier(secret: null).Verify(Body, Header(timestamp, Sign(timestamp, Body))).Status
            .Should().Be(BillingWebhookStatus.NotConfigured);
    }

    private sealed class Monitor(StripeBillingOptions value) : IOptionsMonitor<StripeBillingOptions>
    {
        public StripeBillingOptions CurrentValue => value;
        public StripeBillingOptions Get(string? name) => value;
        public IDisposable? OnChange(Action<StripeBillingOptions, string?> listener) => null;
    }

    private sealed class FixedClock(DateTimeOffset now) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow => now;
    }
}
