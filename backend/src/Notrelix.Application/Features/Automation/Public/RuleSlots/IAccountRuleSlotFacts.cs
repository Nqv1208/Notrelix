namespace Notrelix.Application.Features.Automation.Public.RuleSlots;

/// <summary>Automation-published fact for Billing: the rules that hold the Account's rule slots, oldest first.</summary>
public interface IAccountRuleSlotFacts
{
    /// <summary>
    /// One entry per slot held. The name is null unless the caller owns the rule's Workspace. Empty when the caller does
    /// not hold <paramref name="workspaceId"/>.
    /// </summary>
    Task<IReadOnlyList<string?>> ListAsync(Guid accountId, Guid workspaceId, CancellationToken cancellationToken);
}
