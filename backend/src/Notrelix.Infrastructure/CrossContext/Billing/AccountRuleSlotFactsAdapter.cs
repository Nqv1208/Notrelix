using Notrelix.Application.Features.Automation.Public.RuleSlots;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.CrossContext.Billing;

/// <summary>Automation-owned implementation of the rule slot order, over the definer function of 061_billing_over_limit.sql.</summary>
public sealed class AccountRuleSlotFactsAdapter(ApplicationDbContext context) : IAccountRuleSlotFacts
{
    public async Task<IReadOnlyList<string?>> ListAsync(Guid accountId, Guid workspaceId, CancellationToken cancellationToken) =>
        await context.Database
            .SqlQuery<string?>($"SELECT name AS \"Value\" FROM ops.billing_rule_slot_order({accountId}, {workspaceId})")
            .ToListAsync(cancellationToken);
}
