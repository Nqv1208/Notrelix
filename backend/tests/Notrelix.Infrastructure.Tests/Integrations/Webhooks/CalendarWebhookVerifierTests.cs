using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Notrelix.Infrastructure.Integrations.Webhooks;
using Notrelix.Infrastructure.Options;

namespace Notrelix.Infrastructure.Tests.Integrations.Webhooks;

/// <summary>
/// The inbound calendar webhook guard: a delivery is trusted only with a fresh timestamp and a matching
/// HMAC over "{timestamp}.{rawBody}". Each refusal must hold on its own, and no refusal may echo a secret.
/// </summary>
public class CalendarWebhookVerifierTests
{
    private const string Provider = "google";
    private const string Secret = "calendar-google-webhook-secret";
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);

    private static CalendarWebhookVerifier Verifier(bool enabled = true, string? secret = Secret) => new(
        new FixedClock(Now),
        Microsoft.Extensions.Options.Options.Create(new CalendarWebhookOptions
        {
            Providers = new Dictionary<string, CalendarWebhookOptions.CalendarWebhookProviderOptions>
            {
                [Provider] = new() { Enabled = enabled, SharedSecret = secret },
            },
        }));

    private static string Body(string? eventId = "evt-1") =>
        eventId is null ? "{\"kind\":\"calendar#event\"}" : $"{{\"eventId\":\"{eventId}\",\"kind\":\"calendar#event\"}}";

    private static string Sign(string timestamp, string body, string secret = Secret) =>
        Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{body}")));

    private static string Stamp(TimeSpan offset) => Now.Add(offset).ToUnixTimeSeconds().ToString();

    [Fact]
    public async Task ACorrectlySignedFreshDelivery_IsVerified_AndYieldsTheEventId()
    {
        var timestamp = Stamp(TimeSpan.Zero);
        var body = Body();

        var result = await Verifier().VerifyAsync(Provider, Sign(timestamp, body), timestamp, body, default);

        result.IsValid.Should().BeTrue();
        result.ExternalEventId.Should().Be("evt-1");
    }

    [Fact]
    public async Task TheSha256Prefix_IsAccepted()
    {
        var timestamp = Stamp(TimeSpan.Zero);
        var body = Body();

        var result = await Verifier().VerifyAsync(Provider, "sha256=" + Sign(timestamp, body), timestamp, body, default);

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task ALowercaseHexSignature_OfTheSameMac_IsAccepted()
    {
        // Hex has no case: the same MAC in lowercase (what Notrelix's own signer emits) must verify.
        var timestamp = Stamp(TimeSpan.Zero);
        var body = Body();

        var result = await Verifier().VerifyAsync(
            Provider, "sha256=" + Sign(timestamp, body).ToLowerInvariant(), timestamp, body, default);

        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("", "1700000000")]
    [InlineData("   ", "1700000000")]
    [InlineData("deadbeef", "")]
    [InlineData("deadbeef", "   ")]
    public async Task AMissingSignatureOrTimestamp_IsRefused(string signature, string timestamp)
    {
        var result = await Verifier().VerifyAsync(Provider, signature, timestamp, Body(), default);

        result.IsValid.Should().BeFalse();
        result.FailureReason.Should().Be("Missing signature or timestamp header.");
        result.ExternalEventId.Should().BeNull("no event id is read from an unverified payload");
    }

    [Fact]
    public async Task AWrongSignature_IsRefused_AndNoEventIdIsReleased()
    {
        var timestamp = Stamp(TimeSpan.Zero);
        var body = Body();

        var result = await Verifier().VerifyAsync(Provider, Sign(timestamp, body, "another-secret"), timestamp, body, default);

        result.IsValid.Should().BeFalse();
        result.FailureReason.Should().Be("Signature mismatch.");
        result.ExternalEventId.Should().BeNull();
    }

    [Fact]
    public async Task ASignatureOfAnotherBody_IsRefused()
    {
        var timestamp = Stamp(TimeSpan.Zero);

        var result = await Verifier().VerifyAsync(
            Provider, Sign(timestamp, Body("evt-1")), timestamp, Body("evt-2"), default);

        result.IsValid.Should().BeFalse("the MAC covers the exact body");
    }

    [Fact]
    public async Task ASignatureOfAnotherTimestamp_IsRefused()
    {
        var signedAt = Stamp(TimeSpan.Zero);
        var sentAt = Stamp(TimeSpan.FromSeconds(1));
        var body = Body();

        var result = await Verifier().VerifyAsync(Provider, Sign(signedAt, body), sentAt, body, default);

        result.IsValid.Should().BeFalse("the MAC covers the timestamp, so it cannot be refreshed without the secret");
    }

    [Fact]
    public async Task AStaleTimestamp_IsRefused_EvenWithAValidSignature()
    {
        var timestamp = Stamp(TimeSpan.FromMinutes(-(CalendarWebhookVerifier.MaxTimestampAgeMinutes + 1)));
        var body = Body();

        var result = await Verifier().VerifyAsync(Provider, Sign(timestamp, body), timestamp, body, default);

        result.IsValid.Should().BeFalse();
        result.FailureReason.Should().Be("Timestamp outside the replay window.");
    }

    [Fact]
    public async Task ATimestampFromTheFarFuture_IsRefused_EvenWithAValidSignature()
    {
        var timestamp = Stamp(TimeSpan.FromMinutes(CalendarWebhookVerifier.MaxTimestampAgeMinutes + 1));
        var body = Body();

        var result = await Verifier().VerifyAsync(Provider, Sign(timestamp, body), timestamp, body, default);

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task ATimestampJustInsideTheWindow_IsAccepted()
    {
        var timestamp = Stamp(TimeSpan.FromMinutes(-(CalendarWebhookVerifier.MaxTimestampAgeMinutes - 1)));
        var body = Body();

        var result = await Verifier().VerifyAsync(Provider, Sign(timestamp, body), timestamp, body, default);

        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("not-a-number")]
    [InlineData("1.5")]
    [InlineData("99999999999999999")]
    [InlineData("-99999999999999999")]
    public async Task AnUnusableTimestamp_IsRefused_NeverThrown(string timestamp)
    {
        var body = Body();

        var result = await Verifier().VerifyAsync(Provider, Sign(timestamp, body), timestamp, body, default);

        result.IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData(false, Secret)]
    [InlineData(true, null)]
    [InlineData(true, "")]
    public async Task ADisabledOrSecretlessProvider_VerifiesNothing(bool enabled, string? secret)
    {
        var timestamp = Stamp(TimeSpan.Zero);
        var body = Body();

        var result = await Verifier(enabled, secret).VerifyAsync(
            Provider, Sign(timestamp, body, secret ?? string.Empty), timestamp, body, default);

        result.IsValid.Should().BeFalse("an unconfigured provider is never implicitly trusted");
    }

    [Fact]
    public async Task AnUnknownProvider_VerifiesNothing()
    {
        var timestamp = Stamp(TimeSpan.Zero);
        var body = Body();

        var result = await Verifier().VerifyAsync("outlook", Sign(timestamp, body), timestamp, body, default);

        result.IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"kind\":\"calendar#event\"}")]
    [InlineData("{\"eventId\":\"\"}")]
    public async Task ASignedBodyWithoutAUsableEventId_IsRefused(string body)
    {
        var timestamp = Stamp(TimeSpan.Zero);

        var result = await Verifier().VerifyAsync(Provider, Sign(timestamp, body), timestamp, body, default);

        result.IsValid.Should().BeFalse();
        result.ExternalEventId.Should().BeNull();
    }

    [Fact]
    public async Task NoRefusalReason_EchoesTheSecretTheSignatureOrTheBody()
    {
        var timestamp = Stamp(TimeSpan.FromMinutes(-30));
        var body = Body("evt-private-4711");
        var signature = Sign(timestamp, body, "another-secret");
        var reasons = new List<string?>();

        reasons.Add((await Verifier().VerifyAsync(Provider, signature, timestamp, body, default)).FailureReason);
        reasons.Add((await Verifier().VerifyAsync(Provider, signature, Stamp(TimeSpan.Zero), body, default)).FailureReason);
        reasons.Add((await Verifier(secret: null).VerifyAsync(Provider, signature, Stamp(TimeSpan.Zero), body, default)).FailureReason);

        foreach (var reason in reasons)
        {
            reason.Should().NotBeNullOrEmpty();
            reason.Should().NotContain(Secret).And.NotContain("another-secret")
                .And.NotContain(signature).And.NotContain("evt-private-4711");
        }
    }

    [Fact]
    public async Task ARejectedCallback_IsLogged_WithoutTheBodyTheSignatureOrAnySecret()
    {
        var logger = new CapturingLogger<CalendarWebhookIntake>();
        // RecordRejectedAsync touches neither the database nor the encryptor.
        var intake = new CalendarWebhookIntake(null!, null!, logger);
        var body = Body("evt-private-4711");

        await intake.RecordRejectedAsync(Provider, body, "Signature mismatch.", Now, default);

        var line = logger.Lines.Should().ContainSingle().Subject;
        line.Should().Contain("Signature mismatch.").And.Contain(Provider);
        line.Should().NotContain("evt-private-4711").And.NotContain(Secret);
    }

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Lines.Add(formatter(state, exception));
    }

    private sealed class FixedClock(DateTimeOffset now) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow => now;
    }
}
