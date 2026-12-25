using Notrelix.Application.Common.Exceptions;
using Notrelix.Application.Features.Billing.Public;
using Notrelix.Application.Features.Billing.Public.Storage;

namespace Notrelix.Testing.Application.Fakes;

/// <summary>
/// The storage decision of an account with <see cref="FreeBytes"/> left (null: unlimited). It records what it was asked, so a
/// test can prove which checks ran and on which size.
/// </summary>
public sealed class FakeBillingStorageGate : IBillingStorageGate
{
    public long? FreeBytes { get; set; }

    /// <summary>What a refusal says. The default is a plan with storage that is used up.</summary>
    public BillingRefusal Refusal { get; set; } = BillingRefusal.LimitReached;

    /// <summary>Billing cannot answer the commit-point check.</summary>
    public bool ReserveFails { get; set; }

    public List<long> Previewed { get; } = [];
    public List<long> Reserved { get; } = [];

    public Task<BillingDecision> PreviewAsync(Guid accountId, Guid workspaceId, long bytes, CancellationToken cancellationToken)
    {
        Previewed.Add(bytes);
        return Task.FromResult(Decide(bytes));
    }

    public Task<BillingDecision> ReserveAsync(Guid accountId, Guid workspaceId, long bytes, CancellationToken cancellationToken)
    {
        Reserved.Add(bytes);
        return ReserveFails
            ? Task.FromException<BillingDecision>(new BillingUnavailableException())
            : Task.FromResult(Decide(bytes));
    }

    private BillingDecision Decide(long bytes) =>
        FreeBytes is { } free && bytes > free ? BillingDecision.Refused(Refusal) : BillingDecision.Allowed;
}
