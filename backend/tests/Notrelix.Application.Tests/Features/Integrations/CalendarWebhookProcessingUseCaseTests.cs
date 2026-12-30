using System.Text.Json;
using Notrelix.Application.Common.Messaging;
using Notrelix.Application.Features.Integrations.Calendar.Processing;

namespace Notrelix.Application.Tests.Features.Integrations;

/// <summary>
/// The verified-payload gate of the calendar webhook processing seam: a payload that is malformed, names another
/// event than the verified receipt, or names a resource kind Notrelix does not map is closed before any
/// calendar data is read or written. The database is never touched on these paths, so none is supplied.
/// </summary>
public class CalendarWebhookProcessingUseCaseTests
{
    private const string EventId = "evt-1";

    private static CalendarWebhookProcessingInput Input(string payload) => new(
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Google", EventId, "hash", DateTimeOffset.UtcNow, payload);

    private static string Payload(string? kind = "work-management.board-item", string eventId = EventId, string? resourceId = null) =>
        JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["eventId"] = eventId,
            ["resourceKind"] = kind,
            ["resourceId"] = resourceId ?? Guid.NewGuid().ToString(),
        });

    private static Task<CalendarWebhookProcessingOutcome> Process(string payload) =>
        new CalendarWebhookProcessingUseCase(null!, new IntegrationEventCollector()).ProcessAsync(Input(payload), default);

    [Theory]
    [InlineData("documents.page")]
    [InlineData("chat.message")]
    [InlineData("workspaces.workspace")]
    [InlineData("identity.user")]
    public async Task AVerifiedPayloadOfAnUnsupportedKind_IsMarkedAndSkipped(string kind)
    {
        (await Process(Payload(kind))).Should().Be(CalendarWebhookProcessingOutcome.UnsupportedKind);
    }

    [Fact]
    public void TheSupportedKinds_AreExactlyTheDatedWorkItem()
    {
        CalendarWebhookProcessingUseCase.SupportedResourceKinds.Should().BeEquivalentTo(["work-management.board-item"]);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("{\"eventId\":\"evt-1\"}")]
    [InlineData("{\"eventId\":\"evt-1\",\"resourceKind\":\"NOT A KIND\",\"resourceId\":\"6f1e8f0e-7d0c-4d52-a3b1-0a9d3f2d9a11\"}")]
    [InlineData("{\"eventId\":\"evt-1\",\"resourceKind\":\"work-management.board-item\",\"resourceId\":\"nope\"}")]
    [InlineData("{\"eventId\":\"evt-1\",\"resourceKind\":\"work-management.board-item\",\"resourceId\":\"00000000-0000-0000-0000-000000000000\"}")]
    public async Task AMalformedPayload_IsATerminalFailure_NeverAThrow(string payload)
    {
        (await Process(payload)).Should().Be(CalendarWebhookProcessingOutcome.TerminalFailure);
    }

    [Fact]
    public async Task APayloadNamingAnotherEventThanTheVerifiedReceipt_IsATerminalFailure()
    {
        (await Process(Payload(eventId: "evt-other"))).Should().Be(CalendarWebhookProcessingOutcome.TerminalFailure);
    }
}
