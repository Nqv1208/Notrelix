using System.Text.Json;
using MassTransit;
using Notrelix.Application.Common.Realtime;
using Notrelix.Application.Common.Realtime.Gateway;
using Notrelix.Application.EventMappers.Integrations;
using Notrelix.Application.Events.Integrations;
using Notrelix.Application.Features.Workspaces.Public.Members;
using Notrelix.Domain.Common;
using Notrelix.Domain.Integrations.Connections.Events;
using Notrelix.Infrastructure.Messaging.Consumers.Integrations;
using Notrelix.Infrastructure.Realtime;

namespace Notrelix.Infrastructure.Tests.Messaging.Consumers;

/// <summary>UC-INT-K04: who hears that the integrations changed, and what the frame tells them.</summary>
public class IntegrationConnectionRealtimeConsumerTests
{
    private static readonly Guid Account = Guid.CreateVersion7();
    private static readonly Guid Workspace = Guid.CreateVersion7();
    private static readonly Guid Connection = Guid.CreateVersion7();
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task EachOwnerAndAdmin_GetsAFrameOnTheirOwnStream_ThatNamesNoConnection()
    {
        var owner = Guid.CreateVersion7();
        var admin = Guid.CreateVersion7();
        var members = new Mock<IWorkspaceMemberFacts>();
        members.Setup(m => m.ListActiveAdministratorIdsAsync(Workspace, It.IsAny<CancellationToken>())).ReturnsAsync([owner, admin]);
        var frames = new List<RealtimeResourceChangedV1>();
        var publisher = new Mock<IRealtimePublisher>();
        publisher.Setup(p => p.PublishAsync(It.IsAny<RealtimeResourceChangedV1>(), It.IsAny<CancellationToken>()))
            .Callback<RealtimeResourceChangedV1, CancellationToken>((frame, _) => frames.Add(frame))
            .Returns(Task.CompletedTask);
        var fact = Map(new IntegrationConnectionStateChangedDomainEvent(Account, Workspace, Connection, Now)).Should().ContainSingle().Subject;

        await new IntegrationConnectionRealtimeConsumer(members.Object, publisher.Object)
            .Consume(Mock.Of<ConsumeContext<IntegrationConnectionChangedV1>>(c => c.Message == fact));

        frames.Select(RealtimeFrameMapping.ScopeOf).Should().BeEquivalentTo(
            [new RealtimeScope(RealtimeScopeKind.User, owner), new RealtimeScope(RealtimeScopeKind.User, admin)],
            "the Workspace stream reaches every member and guest");
        frames.Should().OnlyContain(frame => frame.WorkspaceId == Workspace && RealtimeFrameMapping.EventTypeOf(frame) == "integration.changed");
        frames.Should().OnlyContain(frame => RealtimeFrameMapping.PayloadOf(frame)!.Value.GetRawText() == "{}");
        JsonSerializer.Serialize(frames).Should().NotContain(Connection.ToString());
    }

    [Fact]
    public void ARenewedToken_IsNotAnnounced_AndAnEndedGrantIs()
    {
        Map(new IntegrationSecretRotatedDomainEvent(Account, Workspace, Connection, "2", null, Now)).Should().BeEmpty();
        Map(new IntegrationConnectionExpiredDomainEvent(Account, Workspace, Connection, null, Now)).Should().ContainSingle();
    }

    private static List<IntegrationConnectionChangedV1> Map(IDomainEvent fact) =>
        new IntegrationConnectionChangedEventMapper().Map(fact).Select(m => (IntegrationConnectionChangedV1)m.IntegrationEvent).ToList();
}
