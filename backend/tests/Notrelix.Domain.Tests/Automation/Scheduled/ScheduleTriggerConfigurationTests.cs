using FluentAssertions;
using Notrelix.Domain.Automation.Scheduled;

namespace Notrelix.Domain.Tests.Automation.Scheduled;

public class ScheduleTriggerConfigurationTests
{
    [Fact]
    public void Daily_AtAFixedTimeInAZone_Parses()
    {
        var schedule = ScheduleTriggerConfiguration.Parse("""{"repeat":"daily","time":"09:00","timeZone":"Asia/Ho_Chi_Minh"}""");

        schedule.Repeat.Should().Be(ScheduleRepeat.Daily);
        schedule.Time.Should().Be(new TimeOnly(9, 0));
        schedule.TimeZoneId.Should().Be("Asia/Ho_Chi_Minh");
        schedule.Missed.Should().Be(ScheduleMissedPolicy.CatchUp, "a missed run defaults to one catch-up");
        schedule.Canonical.Should().Be("daily@09:00");
    }

    [Fact]
    public void Weekly_SortsAndDeduplicatesIsoWeekdays()
    {
        var schedule = ScheduleTriggerConfiguration.Parse(
            """{"repeat":"weekly","time":"17:30","timeZone":"UTC","days":[5,1,3,1],"missed":"skip"}""");

        schedule.Days.Should().Equal(1, 3, 5);
        schedule.Missed.Should().Be(ScheduleMissedPolicy.Skip);
        schedule.Canonical.Should().Be("weekly:1,3,5@17:30");
    }

    [Theory]
    [InlineData("""{"cron":"0 9 * * 1-5"}""", "Cron")]
    [InlineData("""{"interval":"PT1H"}""", "Cron and interval")]
    [InlineData("""{"repeat":"date","time":"09:00","timeZone":"UTC"}""", "One-time")]
    [InlineData("""{"repeat":"hourly","time":"09:00","timeZone":"UTC"}""", "daily or weekly")]
    [InlineData("""{"repeat":"daily","time":"9am","timeZone":"UTC"}""", "HH:mm")]
    [InlineData("""{"repeat":"daily","time":"24:00","timeZone":"UTC"}""", "HH:mm")]
    [InlineData("""{"repeat":"daily","time":"09:00","timeZone":"Mars/Olympus"}""", "IANA")]
    [InlineData("""{"repeat":"daily","time":"09:00"}""", "IANA")]
    [InlineData("""{"repeat":"weekly","time":"09:00","timeZone":"UTC"}""", "days")]
    [InlineData("""{"repeat":"weekly","time":"09:00","timeZone":"UTC","days":[]}""", "at least one day")]
    [InlineData("""{"repeat":"weekly","time":"09:00","timeZone":"UTC","days":[0]}""", "1 to 7")]
    [InlineData("""{"repeat":"weekly","time":"09:00","timeZone":"UTC","days":[8]}""", "1 to 7")]
    [InlineData("""{"repeat":"daily","time":"09:00","timeZone":"UTC","missed":"burst"}""", "catch-up or skip")]
    [InlineData("""["daily"]""", "JSON object")]
    [InlineData("not json", "Invalid ScheduleTrigger")]
    public void AnythingTheRuntimeCannotRun_IsRefused(string configuration, string reasonFragment)
    {
        ScheduleTriggerConfiguration.TryParse(configuration, out var parsed, out var reason).Should().BeFalse();
        parsed.Should().BeNull();
        reason.Should().Contain(reasonFragment);

        var act = () => ScheduleTriggerConfiguration.Parse(configuration);
        act.Should().Throw<BusinessRuleException>();
    }

    [Fact]
    public void MissingConfiguration_IsRefused()
    {
        ScheduleTriggerConfiguration.TryParse(null, out _, out var reason).Should().BeFalse();
        reason.Should().Contain("requires a configuration");
    }
}
