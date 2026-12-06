using Notrelix.Application.Common.Context;
using Notrelix.Application.Common.Realtime;
using Notrelix.Application.Common.Realtime.Gateway;
using Notrelix.Application.Features.Documents.Collab.Services;
using Notrelix.Infrastructure.Documents.Collab;

namespace Notrelix.Infrastructure.Tests.Documents;

public class HmacCollabTicketServiceTests
{
    private const string Key = "unit-test-ticket-key-0123456789abcdef";
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Value { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Value;
    }

    private static HmacCollabTicketService Service(string key, FixedClock clock) =>
        new(Microsoft.Extensions.Options.Options.Create(new CollabOptions { TicketKey = key }), clock);

    private static CollabTicket Ticket(DateTimeOffset expires) => new(
        "jti-1", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "edit", 3, 1, "Ada", expires);

    [Fact]
    public void ATicket_RoundTrips_WithEveryFactItWasIssuedWith()
    {
        var clock = new FixedClock(Now);
        var sut = Service(Key, clock);
        var ticket = Ticket(Now.AddSeconds(60));

        var verified = sut.Verify(sut.Issue(ticket));

        verified.Should().BeEquivalentTo(ticket);
    }

    [Fact]
    public void AnExpiredTicket_IsRefused()
    {
        var clock = new FixedClock(Now);
        var sut = Service(Key, clock);
        var token = sut.Issue(Ticket(Now.AddSeconds(60)));

        clock.Value = Now.AddSeconds(61);

        sut.Verify(token).Should().BeNull();
    }

    [Fact]
    public void ATicketSignedWithAnotherKey_OrWithAChangedPayload_IsRefused()
    {
        var clock = new FixedClock(Now);
        var token = Service(Key, clock).Issue(Ticket(Now.AddSeconds(60)));
        var other = Service("another-ticket-key-0123456789abcdefgh", clock);
        var parts = token.Split('.');
        var changedPayload = Convert.ToBase64String("{\"jti\":\"x\"}"u8.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_') + "." + parts[1];

        other.Verify(token).Should().BeNull();
        Service(Key, clock).Verify(changedPayload).Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("no-dot")]
    [InlineData(".")]
    [InlineData("a.b")]
    [InlineData("!!!.???")]
    public void Garbage_IsRefused_WithoutThrowing(string token)
    {
        Service(Key, new FixedClock(Now)).Verify(token).Should().BeNull();
    }

    [Fact]
    public void WithNoKeyConfigured_NothingIsIssuedOrAccepted()
    {
        var sut = Service(string.Empty, new FixedClock(Now));

        var act = () => sut.Issue(Ticket(Now.AddSeconds(60)));

        act.Should().Throw<InvalidOperationException>();
        sut.Verify("a.b").Should().BeNull();
    }
}

public class CollabOptionsValidatorTests
{
    private static readonly CollabOptionsValidator Sut = new();

    [Fact]
    public void WhenOff_NoSecretIsNeeded()
    {
        Sut.Validate(null, new CollabOptions()).Succeeded.Should().BeTrue();
    }

    [Fact]
    public void WhenOn_BothSecretsMustBeStrong_AndTheServiceTokenCarriesItsPrefix()
    {
        Sut.Validate(null, new CollabOptions { Enabled = true }).Failed.Should().BeTrue();
        Sut.Validate(null, new CollabOptions { Enabled = true, TicketKey = new string('k', 32), ServiceToken = new string('s', 40) })
            .Failed.Should().BeTrue("the service token must start with ncs_");
        Sut.Validate(null, new CollabOptions { Enabled = true, TicketKey = new string('k', 32), ServiceToken = "ncs_" + new string('s', 40) })
            .Succeeded.Should().BeTrue();
    }
}

public class AccessSignalPageScopeTests
{
    [Fact]
    public void ThePageSignals_AreAccessSignalsOnThePageResource_WithTheSubjectInThePayload()
    {
        var events = new List<RealtimeResourceChangedV1>();
        var collector = new Mock<IIntegrationEventCollector>();
        collector.Setup(c => c.Add(It.IsAny<IIntegrationEvent>())).Callback<IIntegrationEvent>(e => events.Add((RealtimeResourceChangedV1)e));
        var workspace = Guid.NewGuid();
        var context = new Mock<IExecutionContextReader>();
        context.SetupGet(c => c.WorkspaceId).Returns(workspace);
        context.SetupGet(c => c.AccountId).Returns(Guid.NewGuid());
        var time = new Mock<IDateTimeProvider>();
        time.SetupGet(t => t.UtcNow).Returns(DateTimeOffset.UtcNow);
        var sut = new AccessChangeSignal(collector.Object, context.Object, time.Object);
        var page = Guid.NewGuid();
        var person = Guid.NewGuid();

        sut.Page(page);
        sut.PagePerson(page, person);

        events.Should().HaveCount(2);
        events.Should().OnlyContain(e => e.TopicNamespace == RealtimeAccessSignal.TopicNamespace
            && e.ResourceKind == RealtimeAccessSignal.PageResource && e.ResourceId == page && e.WorkspaceId == workspace);
        events[0].Payload.TryGetProperty("userId", out _).Should().BeFalse("a page-wide signal names nobody");
        events[1].Payload.GetProperty("userId").GetGuid().Should().Be(person);
    }
}
