using Notrelix.Domain.Automation.RulesEngine;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Infrastructure.CrossContext.Integrations.Automation;

namespace Notrelix.Infrastructure.Tests.CrossContext.Integrations;

/// <summary>
/// Which rules count as using a connection: an action whose configuration carries that connection's identity under
/// <c>connectionId</c>. Another connection's id, a field with another name, or a configuration that is not an object never match.
/// </summary>
public sealed class AutomationConnectionUsageAdapterTests
{
    private static readonly Guid Connection = Guid.Parse("0f0f0f0f-1111-2222-3333-444444444444");
    private static readonly Guid Other = Guid.Parse("9f9f9f9f-1111-2222-3333-444444444444");

    private static AutomationRule RuleWithAction(string? configuration, string type = "Webhook")
    {
        var rule = AutomationRule.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Rule",
            AutomationConfiguration.Create(
                AutomationTriggerDefinition.Create("ItemCreated"),
                AutomationActionDefinition.Create(type, configuration)),
            Guid.NewGuid(),
            DateTimeOffset.UnixEpoch);
        return rule;
    }

    [Fact]
    public void ARuleWhoseActionNamesTheConnection_UsesIt()
    {
        var rule = RuleWithAction($$"""{"connectionId":"{{Connection}}"}""");

        AutomationConnectionUsageAdapter.ReferencesConnection(rule, Connection).Should().BeTrue();
    }

    [Fact]
    public void ASlackRuleAsTheEditorWritesIt_UsesItsConnection()
    {
        var rule = RuleWithAction(
            $$"""{"connectionId":"{{Connection}}","channel":"#general","text":"Done"}""", "SlackMessage");

        AutomationConnectionUsageAdapter.ReferencesConnection(rule, Connection).Should().BeTrue();
    }

    [Fact]
    public void TheIdentityIsMatchedCaseInsensitively()
    {
        var rule = RuleWithAction($$"""{"connectionId":"{{Connection.ToString().ToUpperInvariant()}}"}""");

        AutomationConnectionUsageAdapter.ReferencesConnection(rule, Connection).Should().BeTrue();
    }

    [Fact]
    public void AnotherConnectionsIdentity_DoesNotMatch()
    {
        var rule = RuleWithAction($$"""{"connectionId":"{{Other}}"}""");

        AutomationConnectionUsageAdapter.ReferencesConnection(rule, Connection).Should().BeFalse();
    }

    [Fact]
    public void AFieldWithAnotherName_DoesNotMatch()
    {
        var rule = RuleWithAction($$"""{"webhookPath":"{{Connection}}"}""");

        AutomationConnectionUsageAdapter.ReferencesConnection(rule, Connection).Should().BeFalse();
    }

    [Fact]
    public void AConfigurationThatIsNotAnObject_NeverMatches_AndDoesNotThrow()
    {
        var rule = RuleWithAction($$"""["{{Connection}}"]""");

        AutomationConnectionUsageAdapter.ReferencesConnection(rule, Connection).Should().BeFalse();
    }

    [Fact]
    public void ARuleWithNoActionConfiguration_DoesNotMatch()
    {
        var rule = RuleWithAction(null, "SendEmail");

        AutomationConnectionUsageAdapter.ReferencesConnection(rule, Connection).Should().BeFalse();
    }
}
