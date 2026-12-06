using Notrelix.Application.Common.Integrations.N8n;

namespace Notrelix.Application.Tests.Common.Integrations;

/// <summary>
/// An inbound n8n signature check answers true or false for any input. A timestamp that cannot be a date is a
/// refusal (the caller answers 401), never an exception (a 500).
/// </summary>
public class N8nSignatureServiceTests
{
    private const string Secret = "n8n-shared-secret";
    private const string Payload = "{\"event\":\"x\"}";
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Tolerance = TimeSpan.FromMinutes(5);

    private readonly N8nSignatureService _service = new();

    [Fact]
    public void ASignatureInsideTheWindow_Verifies()
    {
        var timestamp = Now.ToUnixTimeSeconds();
        var signature = _service.CreateSignature(Payload, timestamp, Secret);

        _service.VerifySignature(Payload, timestamp, signature, Secret, Tolerance, Now).Should().BeTrue();
    }

    [Theory]
    [InlineData(long.MaxValue)]
    [InlineData(long.MinValue)]
    [InlineData(-1L)]
    [InlineData(253402300800L)] // one second past 9999-12-31, the last date a DateTimeOffset holds
    public void ATimestampThatIsNotADate_IsRefused_NotThrown(long timestamp)
    {
        var signature = _service.CreateSignature(Payload, timestamp, Secret);

        var verify = () => _service.VerifySignature(Payload, timestamp, signature, Secret, Tolerance, Now);

        verify.Should().NotThrow();
        verify().Should().BeFalse();
    }

    [Fact]
    public void ATimestampOutsideTheWindow_IsRefused()
    {
        var stale = Now.AddMinutes(-6).ToUnixTimeSeconds();
        var signature = _service.CreateSignature(Payload, stale, Secret);

        _service.VerifySignature(Payload, stale, signature, Secret, Tolerance, Now).Should().BeFalse();
    }
}
