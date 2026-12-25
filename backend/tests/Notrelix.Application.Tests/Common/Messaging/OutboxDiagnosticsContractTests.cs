using Notrelix.Application.Common.Messaging;

namespace Notrelix.Application.Tests.Common.Messaging;

public class OutboxDiagnosticsContractTests
{
    [Theory]
    [InlineData(5000, 200)]
    [InlineData(201, 200)]
    [InlineData(200, 200)]
    [InlineData(50, 50)]
    [InlineData(1, 1)]
    [InlineData(0, 1)]
    [InlineData(-3, 1)]
    public void Clamp_KeepsEveryOperatorReadWithinOneToTwoHundredRows(int requested, int expected)
    {
        OutboxDiagnosticsLimits.Clamp(requested).Should().Be(expected);
    }

    [Fact]
    public void DetailResult_CarriesNoPayloadField()
    {
        var names = typeof(OutboxMessageDetailResult).GetProperties().Select(p => p.Name).ToList();

        names.Should().NotContain(n => n.Contains("Payload", StringComparison.OrdinalIgnoreCase),
            "operator reads return no payload (Lead decision L9)");
    }

    [Fact]
    public void DetailResult_SerializesWithoutAnyPayloadKey()
    {
        var detail = new OutboxMessageDetailResult(
            Guid.CreateVersion7(), Guid.CreateVersion7(), null, "Board.Created", 1, "ctx.source", null,
            "Failed", 3, 5, DateTimeOffset.UtcNow, null, null, null, "boom", null, null, null, null);

        var json = System.Text.Json.JsonSerializer.Serialize(detail);

        json.ToLowerInvariant().Should().NotContain("payload");
    }

    [Theory]
    [InlineData("send failed: 401 Bearer abc.DEF-123_x", "send failed: 401 Bearer [redacted]")]
    [InlineData("GET https://x.test/hook?token=s3cr3t&id=7 failed", "GET https://x.test/hook?token=[redacted]&id=7 failed")]
    [InlineData("password: hunter2 rejected", "password: [redacted] rejected")]
    [InlineData("client_secret=abc123;next", "client_secret=[redacted];next")]
    [InlineData("api-key = K-1 and apikey=K-2", "api-key = [redacted] and apikey=[redacted]")]
    [InlineData("Authorization: Bearer abc.def", "Authorization: [redacted] [redacted]")]
    [InlineData("secret: secret: x", "secret: [redacted] [redacted]")]
    [InlineData("password=token= abc", "password=[redacted] [redacted]")]
    [InlineData("401 {\"password\":\"hunter2\",\"id\":7}", "401 {\"password\":\"[redacted]\",\"id\":7}")]
    [InlineData("401 { \"access_token\" : \"two words\" }", "401 { \"access_token\" : \"[redacted]\" }")]
    [InlineData("body was {\\\"secret\\\":\\\"s3cr3t\\\"}", "body was {\\\"secret\\\":\\\"[redacted]\"}")]
    [InlineData("401 {\"accessToken\":\"abc\",\"clientSecret\":\"a\\\"b\"}", "401 {\"accessToken\":\"[redacted]\",\"clientSecret\":\"[redacted]\"}")]
    // An empty value hides a little of what follows. Reading the quotes the other way would show the value below it.
    [InlineData("{\"token\":\"\",\"id\":7}", "{\"token\":\"\"[redacted]\"id\":7}")]
    [InlineData("password=''two words'' rejected", "password=''[redacted]'' rejected")]
    [InlineData("password='two words' rejected", "password='[redacted]' rejected")]
    [InlineData("password=\"never closed", "password=\"[redacted]")]
    [InlineData("Authorization: Basic dXNlcjpwYXNz", "Authorization: Basic [redacted]")]
    [InlineData("cannot reach amqp://app:pa55@broker:5672/", "cannot reach amqp://[redacted]@broker:5672/")]
    [InlineData("cannot reach amqp://app:p@55@broker:5672/", "cannot reach amqp://[redacted]@broker:5672/")]
    [InlineData("cannot reach https://x.test:8443/a@b", "cannot reach https://x.test:8443/a@b")]
    public void ForOperator_MasksTheSecretsAProducerPutIntoTheFailureText(string stored, string shown)
    {
        OutboxErrorText.ForOperator(stored).Should().Be(shown);
    }

    [Fact]
    public void ForOperator_KeepsAPlainMessage_AndNullAndEmpty()
    {
        OutboxErrorText.ForOperator("Consumer timed out after 30 s").Should().Be("Consumer timed out after 30 s");
        OutboxErrorText.ForOperator(null).Should().BeNull();
        OutboxErrorText.ForOperator("").Should().BeEmpty();
    }

    [Fact]
    public void ForOperator_AnswersForATextWithALongRunOfSpaces()
    {
        // The time to mask must grow with the text only: a time limit here once failed the whole page.
        var stored = "password: hunter2" + new string(' ', 200_000) + "token=abc";

        var shown = OutboxErrorText.ForOperator(stored)!;

        shown.Should().StartWith("password: [redacted] ").And.NotContain("hunter2");
    }

    [Fact]
    public void ForOperator_CutsALongTextToTheBound_AndStillMasksWhatIsInsideIt()
    {
        var stored = "token=abc " + new string('x', 2000);

        var shown = OutboxErrorText.ForOperator(stored)!;

        shown.Length.Should().BeLessThanOrEqualTo(OutboxErrorText.MaxLength + 1);
        shown.Should().StartWith("token=[redacted]").And.EndWith("…");
    }
}
