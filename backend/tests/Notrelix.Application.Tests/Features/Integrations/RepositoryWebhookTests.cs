using System.Security.Cryptography;
using System.Text;
using Notrelix.Application.Features.Automation.Rules.Services;
using Notrelix.Application.Features.Integrations.Repositories;
using Notrelix.Application.Features.Integrations.Repositories.Commands.ReceiveRepositoryWebhook;
using Notrelix.Domain.Automation.RulesEngine;
using Notrelix.Domain.Common.Exceptions;

namespace Notrelix.Application.Tests.Features.Integrations;

public sealed class RepositoryWebhookTests
{
    [Fact]
    public void OnlyTheSignatureOfTheExactBodyUnderTheSecretPasses()
    {
        var signature = "sha256=" + Convert.ToHexStringLower(
            HMACSHA256.HashData(Encoding.UTF8.GetBytes("s"), Encoding.UTF8.GetBytes("{}")));
        ReceiveRepositoryWebhookCommandHandler.IsSignedBy("s", "{}", signature).Should().BeTrue();
        ReceiveRepositoryWebhookCommandHandler.IsSignedBy("s", "{ }", signature).Should().BeFalse();
        ReceiveRepositoryWebhookCommandHandler.IsSignedBy("other", "{}", signature).Should().BeFalse();
        ReceiveRepositoryWebhookCommandHandler.IsSignedBy("s", "{}", "").Should().BeFalse();
    }

    [Fact]
    public void TheEventsOfferedAreTheOnesTheTriggerAccepts()
        => ProviderEventTrigger.Events.Should().Equal(RepositoryEventKinds.All);

    [Theory]
    [InlineData("issues", """{"action":"opened","issue":{}}""", "issue.opened")]
    [InlineData("issue_comment", """{"action":"created","issue":{}}""", "comment.created")]
    [InlineData("issue_comment", """{"action":"created","issue":{"pull_request":{}}}""", null)]
    [InlineData("issues", """{"action":"labeled","issue":{}}""", null)]
    [InlineData("ping", """{"zen":"x"}""", null)]
    [InlineData("issues", "[]", null)]
    public void OnlyOfferedEventsBecomeFacts(string name, string body, string? kind)
        => RepositoryEventKinds.Of(name, body).Should().Be(kind);

    [Fact]
    public void AProviderEventRuleIsAWorkspaceRuleWithoutItemActions()
    {
        const string Trigger = """{"repositoryId":"0198c0de-0000-7000-8000-000000000001","event":"issue.opened"}""";
        var webhook = new[] { new RuleActionInput("Webhook", """{"webhookPath":"issues"}""") };

        AutomationRuleAssembler.Assemble("ProviderEvent", Trigger, null, webhook, null)
            .Trigger.Configuration.Should().Be(Trigger);

        var onBoard = () => AutomationRuleAssembler.Assemble("ProviderEvent", Trigger, Guid.NewGuid(), webhook, null);
        onBoard.Should().Throw<Notrelix.Domain.Common.Exceptions.BusinessRuleException>();
        // The domain refuses it when the rule is saved (AutomationRuleValidator).
        ProviderEventTrigger.TryParse(Trigger.Replace("issue.opened", "push"), out _, out _).Should().BeFalse();
    }
}
