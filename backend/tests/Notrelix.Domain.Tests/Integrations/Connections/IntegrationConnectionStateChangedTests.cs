using FluentAssertions;
using Notrelix.Domain.Common;
using Notrelix.Domain.Integrations;
using Notrelix.Domain.Integrations.Calendar;
using Notrelix.Domain.Integrations.Calendar.Events;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Domain.Integrations.Connections.Events;

namespace Notrelix.Domain.Tests.Integrations.Connections;

/// <summary>
/// UC-INT-K04: a connection says once that what it shows changed. A webhook that delivers all day must not raise a fact for
/// each delivery, because each one ends as a refetch on the page of every Owner and Admin.
/// </summary>
public class IntegrationConnectionStateChangedTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Actor = Guid.CreateVersion7();

    private static IntegrationConnection Connection() => IntegrationConnection.Create(
        Guid.CreateVersion7(), Guid.CreateVersion7(), IntegrationProvider.Webhook, Actor, Now, targetUrl: "https://a.example/in");

    private static int Changes(IntegrationConnection connection, Action act)
    {
        ((IHasDomainEvents)connection).ClearDomainEvents();
        act();
        return connection.DomainEvents.OfType<IntegrationConnectionStateChangedDomainEvent>().Count();
    }

    [Fact]
    public void PausingResumingAndANewAddress_EachSayItOnce_AndARepeatSaysNothing()
    {
        var c = Connection();

        Changes(c, () => c.Pause(Actor, Now)).Should().Be(1);
        Changes(c, () => c.Pause(Actor, Now)).Should().Be(0);
        Changes(c, () => c.Resume(Actor, Now)).Should().Be(1);
        Changes(c, () => c.Resume(Actor, Now)).Should().Be(0);
        Changes(c, () => c.ChangeTargetUrl("https://b.example/in", Actor, Now)).Should().Be(1);
        Changes(c, () => c.ChangeTargetUrl("https://b.example/in", Actor, Now)).Should().Be(0);
    }

    [Fact]
    public void OnlyTheDeliveryThatChangesTheHealth_SaysIt()
    {
        var c = Connection();

        Changes(c, () => c.RecordSuccess(Now.AddMinutes(1))).Should().Be(1, "the first delivery replaces 'never'");
        Changes(c, () => c.RecordSuccess(Now.AddMinutes(2))).Should().Be(0, "it was healthy already");
        Changes(c, () => c.RecordFailure("HTTP 500", Now.AddMinutes(3))).Should().Be(1);
        Changes(c, () => c.RecordFailure("HTTP 500", Now.AddMinutes(4))).Should().Be(0, "it is the same failure");
        Changes(c, () => c.RecordFailure("HTTP 404", Now.AddMinutes(5))).Should().Be(1, "the page shows the reason");
        Changes(c, () => c.RecordSuccess(Now.AddMinutes(6))).Should().Be(1, "it recovered");
        Changes(c, () => c.RecordRateLimited(Now.AddMinutes(10), Now.AddMinutes(7))).Should().Be(1);
        Changes(c, () => c.RecordRateLimited(Now.AddMinutes(12), Now.AddMinutes(8))).Should().Be(0, "it still waits");
        Changes(c, () => c.RecordSuccess(Now.AddMinutes(12))).Should().Be(1, "the wait is over");
    }

    [Fact]
    public void ACalendarSync_SaysThatItStartedAndThatItFailed()
    {
        var binding = CalendarIntegration.Create(
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), "hook", CalendarProvider.Google, CalendarSyncDirection.Pull,
            Actor, Now, "primary");
        var run = Guid.CreateVersion7();

        binding.TryBeginSync(run, Now, TimeSpan.FromMinutes(10)).Should().BeTrue();
        binding.TryBeginSync(Guid.CreateVersion7(), Now, TimeSpan.FromMinutes(10)).Should().BeFalse();
        binding.DomainEvents.OfType<CalendarSyncStateChangedDomainEvent>().Should().ContainSingle();

        binding.FailSync(run, "provider_unavailable", null, Now.AddMinutes(1));
        binding.DomainEvents.OfType<CalendarSyncStateChangedDomainEvent>().Should().HaveCount(2);
    }
}
