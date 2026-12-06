namespace Notrelix.API.Contracts.Automation.Rules.Requests;

public sealed record SetAutomationRuleRunnerRequest(Guid RunnerUserId, long? ExpectedVersion = null, Guid? BoardId = null);
