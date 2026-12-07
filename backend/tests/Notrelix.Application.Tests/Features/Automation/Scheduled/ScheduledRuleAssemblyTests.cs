using Notrelix.Application.Features.Automation.Rules.Services;

namespace Notrelix.Application.Tests.Features.Automation.Scheduled;

/// <summary>UC-AUT-B05: a schedule is saved only when the runtime can run it, and a board never carries one.</summary>
public class ScheduledRuleAssemblyTests
{
    private const string Daily = """{"repeat":"daily","time":"09:00","timeZone":"Asia/Ho_Chi_Minh"}""";
    private static readonly IReadOnlyList<RuleActionInput> Webhook = [new("Webhook", """{"webhookPath":"digest"}""")];

    [Fact]
    public void AWorkspaceWebhookRule_OnADailySchedule_IsAccepted()
    {
        var config = AutomationRuleAssembler.Assemble("ScheduleTrigger", Daily, null, Webhook, null);

        config.Trigger.Type.Should().Be("ScheduleTrigger");
        config.Trigger.Configuration.Should().Be(Daily, "a schedule keeps its own trigger configuration");
    }

    [Fact]
    public void AWeeklySchedule_IsAccepted()
    {
        var weekly = """{"repeat":"weekly","time":"08:30","timeZone":"UTC","days":[1,5]}""";

        AutomationRuleAssembler.Assemble("ScheduleTrigger", weekly, null, Webhook, null).Trigger.Configuration.Should().Be(weekly);
    }

    [Theory]
    [InlineData("""{"cron":"0 9 * * 1-5"}""")]
    [InlineData("""{"interval":"PT1H"}""")]
    [InlineData("""{"repeat":"date","time":"09:00","timeZone":"UTC"}""")]
    public void CronIntervalOrOneTime_IsRefusedAtSave(string configuration)
    {
        var act = () => AutomationRuleAssembler.Assemble("ScheduleTrigger", configuration, null, Webhook, null);

        act.Should().Throw<Notrelix.Domain.Common.Exceptions.BusinessRuleException>();
    }

    [Fact]
    public void AScheduleOnABoard_IsRefused()
    {
        var act = () => AutomationRuleAssembler.Assemble("ScheduleTrigger", Daily, Guid.NewGuid(), Webhook, null);

        act.Should().Throw<Notrelix.Domain.Common.Exceptions.BusinessRuleException>()
            .Which.Message.Should().Contain("cannot belong to a board");
    }

    [Fact]
    public void AScheduleWithAnItemAction_IsRefused_BecauseNoItemIsThere()
    {
        IReadOnlyList<RuleActionInput> move = [new("MoveItem", """{"groupId":"00000000-0000-0000-0000-000000000001"}""")];

        var act = () => AutomationRuleAssembler.Assemble("ScheduleTrigger", Daily, null, move, null);

        act.Should().Throw<Notrelix.Domain.Common.Exceptions.BusinessRuleException>()
            .Which.Message.Should().Contain("item actions need an item");
    }

    [Fact]
    public void AScheduleWithConditions_IsRefused()
    {
        var act = () => AutomationRuleAssembler.Assemble("ScheduleTrigger", Daily, null, Webhook,
            """[{"kind":"status","value":"x"}]""");

        act.Should().Throw<Notrelix.Domain.Common.Exceptions.BusinessRuleException>();
    }
}
