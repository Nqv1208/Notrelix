using FluentAssertions;
using Notrelix.Domain.Integrations;
using Notrelix.Domain.Integrations.Calendar;
using Notrelix.Domain.Integrations.Calendar.Events;
using Notrelix.Domain.Integrations.Sync;

namespace Notrelix.Domain.Tests.Integrations.Calendar;

public class CalendarSyncStateTests
{
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly TimeSpan Stale = TimeSpan.FromMinutes(10);

    private static CalendarIntegration NewBinding(CalendarSyncDirection direction = CalendarSyncDirection.Both) =>
        CalendarIntegration.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "path", CalendarProvider.Google, direction, Actor, Now, "primary");

    [Fact]
    public void TryBeginSync_StartsARun_AndASecondPressWhileItRunsIsANoOp()
    {
        var binding = NewBinding();
        var first = Guid.NewGuid();

        binding.TryBeginSync(first, Now, Stale).Should().BeTrue();
        binding.TryBeginSync(Guid.NewGuid(), Now.AddMinutes(1), Stale).Should().BeFalse("a run is in progress");

        binding.SyncStatus.Should().Be(SyncStatus.InProgress);
        binding.SyncRunId.Should().Be(first, "the press answers with the run that holds the binding");
    }

    [Fact]
    public void TryBeginSync_AStaleRunIsReplaced()
    {
        var binding = NewBinding();
        binding.TryBeginSync(Guid.NewGuid(), Now, Stale);
        var next = Guid.NewGuid();

        binding.TryBeginSync(next, Now.Add(Stale).AddSeconds(1), Stale).Should().BeTrue();

        binding.SyncRunId.Should().Be(next);
    }

    [Fact]
    public void FailSync_WithAWait_RefusesARunUntilTheWaitPasses()
    {
        var binding = NewBinding();
        var run = Guid.NewGuid();
        binding.TryBeginSync(run, Now, Stale);

        binding.FailSync(run, "rate_limited", Now.AddMinutes(2));

        binding.SyncStatus.Should().Be(SyncStatus.Failed);
        binding.LastSyncErrorCode.Should().Be("rate_limited");
        binding.TryBeginSync(Guid.NewGuid(), Now.AddMinutes(1), Stale).Should().BeFalse("the provider asked to wait");
        binding.TryBeginSync(Guid.NewGuid(), Now.AddMinutes(3), Stale).Should().BeTrue();
        binding.LastSyncErrorCode.Should().BeNull("a new run clears the last failure");
    }

    [Fact]
    public void CompleteSync_OfAnotherRun_ChangesNothing()
    {
        var binding = NewBinding();
        var run = Guid.NewGuid();
        binding.TryBeginSync(run, Now, Stale);

        binding.CompleteSync(Guid.NewGuid(), 5, Now);
        binding.SyncStatus.Should().Be(SyncStatus.InProgress);

        binding.CompleteSync(run, 5, Now);
        binding.SyncStatus.Should().Be(SyncStatus.Completed);
        binding.LastSyncedAt.Should().Be(Now);
        binding.LastSyncEventCount.Should().Be(5);
        binding.DomainEvents.Should().ContainSingle(e => e is CalendarSyncedDomainEvent);
    }

    [Fact]
    public void TryBeginSync_OnADeactivatedBinding_Refuses()
    {
        var binding = NewBinding();
        binding.Deactivate(Actor, Now);

        binding.TryBeginSync(Guid.NewGuid(), Now, Stale).Should().BeFalse();
    }

    [Fact]
    public void RecordEventConflict_IsRecordedOnce_AndIdenticalContentIsNotAConflict()
    {
        var binding = NewBinding();
        binding.LinkEvent(Guid.NewGuid(), "ext-1", "etag-1");
        var due = new DateTime(2026, 11, 20, 0, 0, 0, DateTimeKind.Utc);

        binding.RecordEventConflict("ext-1", "Provider title", due, Now).Should().BeTrue();
        binding.RecordEventConflict("ext-1", "Provider title", due, Now.AddMinutes(1)).Should().BeFalse("the same difference is not a new conflict");

        binding.DomainEvents.OfType<CalendarConflictDetectedDomainEvent>().Should().ContainSingle();
        var link = binding.EventLinks.Single();
        link.ConflictProviderTitle.Should().Be("Provider title");
        link.ConflictProviderDueDate.Should().Be(due);

        link.ClearConflict();
        link.ConflictDetectedAt.Should().BeNull();
    }

    [Fact]
    public void MarkEventProviderDeleted_MarksTheLinkOnce_AndKeepsIt()
    {
        var binding = NewBinding();
        binding.LinkEvent(Guid.NewGuid(), "ext-1");

        binding.MarkEventProviderDeleted("ext-1", Now).Should().BeTrue();
        binding.MarkEventProviderDeleted("ext-1", Now.AddMinutes(1)).Should().BeFalse();
        binding.MarkEventProviderDeleted("unknown", Now).Should().BeFalse();

        binding.EventLinks.Should().ContainSingle().Which.ProviderDeletedAt.Should().Be(Now);
    }

    [Fact]
    public void ChangeCalendar_AppliesAnotherCalendar()
    {
        var binding = NewBinding();

        binding.ChangeCalendar("  other@example.com ", Actor, Now);

        binding.ExternalCalendarId.Should().Be("other@example.com");
    }
}
