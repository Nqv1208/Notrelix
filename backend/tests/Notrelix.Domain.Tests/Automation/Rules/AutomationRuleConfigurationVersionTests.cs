using FluentAssertions;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Automation.RulesEngine;

namespace Notrelix.Domain.Tests.Automation.Rules;

/// <summary>
/// A configuration change bumps ConfigurationVersion, so an execution started on the older configuration no longer
/// matches the rule. An unchanged configuration leaves the version alone.
/// </summary>
public class AutomationRuleConfigurationVersionTests
{
    private static AutomationConfiguration Configuration(string path) =>
        AutomationConfiguration.Create(
            AutomationTriggerDefinition.Create("ItemCreated"),
            AutomationActionDefinition.Create("Webhook", $$"""{"webhookPath":"{{path}}"}"""));

    private static AutomationRule NewRule() => AutomationRule.Create(
        Guid.NewGuid(), Guid.NewGuid(), "Rule", Configuration("example/hook"), Guid.NewGuid(), DateTimeOffset.UtcNow);

    [Fact]
    public void UpdateConfiguration_WithADifferentConfiguration_BumpsTheConfigurationVersion()
    {
        var rule = NewRule();
        var before = rule.ConfigurationVersion;

        rule.UpdateConfiguration(Configuration("other/hook"), Guid.NewGuid(), DateTimeOffset.UtcNow);

        rule.ConfigurationVersion.Should().Be(before + 1);
    }

    [Fact]
    public void UpdateConfiguration_WithAnUnchangedConfiguration_DoesNotBumpTheConfigurationVersion()
    {
        var rule = NewRule();
        var before = rule.ConfigurationVersion;

        rule.UpdateConfiguration(Configuration("example/hook"), Guid.NewGuid(), DateTimeOffset.UtcNow);

        rule.ConfigurationVersion.Should().Be(before);
    }
}
