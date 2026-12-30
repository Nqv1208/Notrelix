using Notrelix.Application.Events.Chat;
using Notrelix.Infrastructure.Messaging;

namespace Notrelix.Infrastructure.Tests.Messaging;

public sealed class OrderedStreamResolverTests
{
    private static ChatCallParticipantPermissionChangedIntegrationEvent Event(Guid callId, Guid? account, Guid? workspace) => new(
        Guid.NewGuid(), account, workspace, Guid.NewGuid(), callId, Guid.NewGuid(), "room", true, false, Guid.NewGuid());

    [Fact]
    public void AnOrderedEvent_ResolvesToItsAggregatesStream()
    {
        var callId = Guid.NewGuid();

        OrderedStreamResolver.TryResolve(Event(callId, Guid.NewGuid(), Guid.NewGuid()), out var type, out var id).Should().BeTrue();

        type.Should().Be("Call");
        id.Should().Be(callId);
        OrderedStreamResolver.StreamKey(type, id).Should().Be($"Call:{callId:N}");
    }

    [Fact]
    public void AnOrderedEventWithoutWorkspaceScope_IsPublishedUnordered()
    {
        OrderedStreamResolver.TryResolve(Event(Guid.NewGuid(), Guid.NewGuid(), null), out _, out _).Should().BeFalse();
        OrderedStreamResolver.TryResolve(Event(Guid.NewGuid(), null, Guid.NewGuid()), out _, out _).Should().BeFalse();
    }

    [Fact]
    public void AnEventWithoutTheAttribute_IsNotOnAStream()
    {
        var plain = new Notrelix.Application.Events.Chat.ChatCallParticipantRevokedIntegrationEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "room", Guid.NewGuid());

        OrderedStreamResolver.TryResolve(plain, out _, out _).Should().BeFalse();
    }
}
