using FluentAssertions;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Automation.RulesEngine;

namespace Notrelix.Domain.Tests.Automation.Rules;

/// <summary>UC-AUT-E06: the board archive pauses a rule with its own reason, and only that reason resumes on unarchive.</summary>
public class AutomationBoardPauseTests
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid Owner = Guid.NewGuid();

    private static AutomationRule ActiveRule(Guid? boardId = null)
    {
        var rule = AutomationRule.Create(
            Guid.NewGuid(), Guid.NewGuid(), "rule",
            AutomationConfiguration.Create(
                AutomationTriggerDefinition.Create("ItemCreated"),
                AutomationActionDefinition.Create("Webhook", """{"webhookPath":"hook"}""")),
            Owner, T0, boardId);
        rule.Enable(Owner, T0);
        return rule;
    }

    [Fact]
    public void BoardArchive_PausesAnActiveRule_WithTheBoardArchivedReason()
    {
        var rule = ActiveRule(Guid.NewGuid());

        rule.DisableAutomatically(AutomationRule.BoardArchivedReason, T0.AddHours(1));

        rule.Status.Should().Be(AutomationRuleStatus.Disabled);
        rule.DisabledReason.Should().Be(AutomationRule.BoardArchivedReason);
    }

    [Fact]
    public void Unarchive_ResumesARuleThePauseStopped()
    {
        var rule = ActiveRule(Guid.NewGuid());
        rule.DisableAutomatically(AutomationRule.BoardArchivedReason, T0.AddHours(1));

        var resumed = rule.ResumeAfterBoardRestore(T0.AddHours(2));

        resumed.Should().BeTrue();
        rule.Status.Should().Be(AutomationRuleStatus.Active);
        rule.DisabledReason.Should().BeNull();
    }

    [Fact]
    public void Unarchive_LeavesARuleStoppedForAnotherReasonAlone()
    {
        var rule = ActiveRule(Guid.NewGuid());
        rule.DisableAutomatically("Disabled after 3 consecutive failed executions.", T0.AddHours(1));

        rule.ResumeAfterBoardRestore(T0.AddHours(2)).Should().BeFalse();
        rule.Status.Should().Be(AutomationRuleStatus.Disabled);
    }

    [Fact]
    public void Unarchive_LeavesARuleAPersonDisabledAlone()
    {
        var rule = ActiveRule(Guid.NewGuid());
        rule.Disable(Owner, T0.AddHours(1));

        rule.ResumeAfterBoardRestore(T0.AddHours(2)).Should().BeFalse();
        rule.Status.Should().Be(AutomationRuleStatus.Disabled);
    }

    [Fact]
    public void Unarchive_AgainOnARuleAlreadyResumed_IsANoOp()
    {
        var rule = ActiveRule(Guid.NewGuid());
        rule.DisableAutomatically(AutomationRule.BoardArchivedReason, T0.AddHours(1));
        rule.ResumeAfterBoardRestore(T0.AddHours(2));
        var version = rule.ConfigurationVersion;

        rule.ResumeAfterBoardRestore(T0.AddHours(3)).Should().BeFalse();
        rule.ConfigurationVersion.Should().Be(version);
    }

    [Fact]
    public void Pause_AgainOnARuleAlreadyPaused_IsANoOp()
    {
        var rule = ActiveRule(Guid.NewGuid());
        rule.DisableAutomatically(AutomationRule.BoardArchivedReason, T0.AddHours(1));
        var version = rule.ConfigurationVersion;

        rule.DisableAutomatically(AutomationRule.BoardArchivedReason, T0.AddHours(2));
        rule.ConfigurationVersion.Should().Be(version);
    }
}
