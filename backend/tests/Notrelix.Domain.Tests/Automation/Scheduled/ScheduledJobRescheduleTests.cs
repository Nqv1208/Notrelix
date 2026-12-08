using FluentAssertions;
using Notrelix.Domain.Automation.Scheduled;

namespace Notrelix.Domain.Tests.Automation.Scheduled;

public class ScheduledJobRescheduleTests
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 11, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_WithAFirstRun_IsDueThen_NotNow()
    {
        var first = T0.AddHours(18);
        var job = ScheduledJob.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            ScheduleDefinition.Create("daily@09:00", "Asia/Ho_Chi_Minh"), T0, first);

        job.NextRunAt.Should().Be(first);
    }

    [Fact]
    public void Reschedule_MovesTheScheduleAndNextRun_KeepingTheLastRun()
    {
        var job = ScheduledJob.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            ScheduleDefinition.Create("daily@09:00", "UTC"), T0);
        job.MarkRunCompleted(T0.AddDays(1), T0);

        job.Reschedule(ScheduleDefinition.Create("weekly:1@10:00", "UTC"), T0.AddDays(3), T0.AddHours(1));

        job.Schedule.CronExpression.Should().Be("weekly:1@10:00");
        job.NextRunAt.Should().Be(T0.AddDays(3));
        job.LastRunAt.Should().Be(T0);
    }
}
