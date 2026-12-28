using Notrelix.Application.Features.Billing.PaymentMethods;
using Notrelix.Domain.Billing.Subscriptions;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.Billing.PaymentMethods;

/// <summary>
/// Reads and writes payment methods through the owner-defined functions of migration 050, on the application connection. Each
/// call runs with the request's session context applied first, so the function sees the account and person of the request and
/// refuses any other. The application login has no write on the table. Inside the request's transaction the call joins it;
/// outside one it runs in its own short transaction.
/// </summary>
internal sealed class BoundedPaymentMethodStore(ApplicationDbContext context, IRlsSessionContext rls) : IPaymentMethodStore
{
    private sealed record MethodRow(
        Guid Id, string Brand, string Last4, int ExpiryMonth, int ExpiryYear, bool IsDefault, DateTimeOffset? DeclinedAt, long Version);

    private sealed record RecordedRow(Guid Id, bool Created, bool IsDefault);

    private sealed record DefaultRow(string Outcome, string? ProviderMethodId);

    private sealed record RemoveRow(string Outcome, string? ProviderMethodId, string? NewDefaultProviderMethodId);

    public async Task<IReadOnlyList<StoredPaymentMethod>> ListAsync(
        Guid accountId, Guid workspaceId, CancellationToken cancellationToken)
    {
        var rows = await InScopeAsync(async ct => await context.Database
            .SqlQuery<MethodRow>($"""
                SELECT id, brand, last4, expiry_month, expiry_year, is_default, declined_at, version
                  FROM ops.list_payment_methods({accountId}, {workspaceId})
                """)
            .ToListAsync(ct), cancellationToken);
        return rows
            .Select(r => new StoredPaymentMethod(r.Id, r.Brand, r.Last4, r.ExpiryMonth, r.ExpiryYear, r.IsDefault, r.DeclinedAt, r.Version))
            .ToList();
    }

    public async Task<RecordedPaymentMethod> RecordAsync(
        Guid accountId, Guid workspaceId, Guid userId, ProviderCard card, DateTimeOffset at, CancellationToken cancellationToken)
    {
        const string provider = "Stripe";
        var row = await InScopeAsync(async ct => await context.Database
            .SqlQuery<RecordedRow>($"""
                SELECT id, created, is_default
                  FROM ops.record_payment_method(
                       {accountId}, {workspaceId}, {userId}, {provider}, {card.MethodId}, {card.Brand}, {card.Last4},
                       {card.ExpiryMonth}, {card.ExpiryYear}, {at})
                """)
            .SingleAsync(ct), cancellationToken);
        return new RecordedPaymentMethod(row.Id, row.Created, row.IsDefault);
    }

    public async Task<PaymentMethodDefaultResult> SetDefaultAsync(
        Guid accountId, Guid workspaceId, Guid userId, Guid methodId, long? expectedVersion, DateTimeOffset at,
        CancellationToken cancellationToken)
    {
        var row = await InScopeAsync(async ct => await context.Database
            .SqlQuery<DefaultRow>($"""
                SELECT outcome, provider_method_id
                  FROM ops.set_default_payment_method({accountId}, {workspaceId}, {userId}, {methodId}, {expectedVersion}, {at})
                """)
            .SingleAsync(ct), cancellationToken);
        return new PaymentMethodDefaultResult(Enum.Parse<PaymentMethodDefaultOutcome>(row.Outcome), row.ProviderMethodId);
    }

    public async Task<PaymentMethodRemoveResult> RemoveAsync(
        Guid accountId, Guid workspaceId, Guid userId, Guid methodId, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var row = await InScopeAsync(async ct => await context.Database
            .SqlQuery<RemoveRow>($"""
                SELECT outcome, provider_method_id, new_default_provider_method_id
                  FROM ops.remove_payment_method({accountId}, {workspaceId}, {userId}, {methodId}, {at})
                """)
            .SingleAsync(ct), cancellationToken);
        return new PaymentMethodRemoveResult(Enum.Parse<PaymentMethodRemoveOutcome>(row.Outcome), row.ProviderMethodId, row.NewDefaultProviderMethodId);
    }

    /// <summary>
    /// The statuses in which the provider still takes a payment and accepts a card change. An Incomplete subscription refuses it.
    /// </summary>
    internal static readonly SubscriptionStatus[] ChargedStatuses =
        [SubscriptionStatus.Trialing, SubscriptionStatus.Active, SubscriptionStatus.PastDue, SubscriptionStatus.Unpaid];

    public Task<string?> FindChargedSubscriptionAsync(Guid accountId, CancellationToken cancellationToken) =>
        InScopeAsync(ct => context.Subscriptions.AsNoTracking()
            .Where(s => s.AccountId == accountId && s.WorkspaceId == null
                && s.ProviderSubscriptionId != null && ChargedStatuses.Contains(s.Status))
            .OrderByDescending(s => s.CreatedAt)
            .Select(s => s.ProviderSubscriptionId)
            .FirstOrDefaultAsync(ct), cancellationToken);

    private async Task<T> InScopeAsync<T>(Func<CancellationToken, Task<T>> call, CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is not null)
        {
            await rls.ApplyAsync(cancellationToken);
            return await call(cancellationToken);
        }

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);
        var result = await call(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }
}
