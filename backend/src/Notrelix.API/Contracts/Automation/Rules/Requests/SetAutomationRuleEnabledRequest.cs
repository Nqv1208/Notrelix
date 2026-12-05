namespace Notrelix.API.Contracts.Automation.Rules.Requests;

/// <param name="ExpectedVersion">The rule <c>version</c> the caller read; required, a stale one is a conflict.</param>
public sealed record SetAutomationRuleEnabledRequest(bool IsEnabled, long? ExpectedVersion = null, Guid? BoardId = null);
