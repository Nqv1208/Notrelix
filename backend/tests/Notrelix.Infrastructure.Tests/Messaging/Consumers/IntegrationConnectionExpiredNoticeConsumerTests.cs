using Notrelix.Infrastructure.Messaging.Consumers.Collaboration;

namespace Notrelix.Infrastructure.Tests.Messaging.Consumers;

/// <summary>UC-INT-I04: who is told, and that one outage tells each person once.</summary>
public class IntegrationConnectionExpiredNoticeConsumerTests
{
    [Fact]
    public void TheAdminsAndTheConnector_AreToldOnce_EvenWhenTheConnectorIsAnAdmin()
    {
        var admin = Guid.NewGuid();
        var other = Guid.NewGuid();

        var audience = IntegrationConnectionExpiredNoticeConsumer.Audience([admin, other, admin], admin);

        audience.Should().BeEquivalentTo([admin, other]);
    }

    [Fact]
    public void ANoticeIsNotSentToNobodyOrToAnEmptyId()
    {
        IntegrationConnectionExpiredNoticeConsumer.Audience([], null).Should().BeEmpty();
        IntegrationConnectionExpiredNoticeConsumer.Audience([Guid.Empty], Guid.Empty).Should().BeEmpty();
    }

    [Fact]
    public void ARedeliveryOfOneOutage_HasOneKey_AndANewOutageHasAnother()
    {
        var connection = Guid.NewGuid();
        var outage = Guid.NewGuid();
        var person = Guid.NewGuid();

        IntegrationConnectionExpiredNoticeConsumer.DeduplicationKey(connection, outage, person)
            .Should().Be(IntegrationConnectionExpiredNoticeConsumer.DeduplicationKey(connection, outage, person));
        IntegrationConnectionExpiredNoticeConsumer.DeduplicationKey(connection, Guid.NewGuid(), person)
            .Should().NotBe(IntegrationConnectionExpiredNoticeConsumer.DeduplicationKey(connection, outage, person));
    }
}
