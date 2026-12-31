using Notrelix.Application.Features.Billing.InvoiceProfiles;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.Billing.InvoiceProfiles;

/// <summary>Reads under the account's scoped policy; writes only through <c>ops.save_invoice_profile</c> (065).</summary>
internal sealed class BoundedInvoiceProfileStore(ApplicationDbContext context, IRlsSessionContext rls) : IInvoiceProfileStore
{
    private sealed record SavedRow(string Outcome, long Version);

    public async Task<StoredInvoiceProfile?> FindAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var row = await context.InvoiceProfiles.AsNoTracking()
            .SingleOrDefaultAsync(p => p.AccountId == accountId, cancellationToken);
        return row is null
            ? null
            : new StoredInvoiceProfile(
                new InvoiceProfileFields(row.Company, row.TaxId, row.AddressLine, row.City, row.Country, row.BillingEmail),
                row.Version);
    }

    public async Task<InvoiceProfileSaveResult> SaveAsync(
        Guid accountId, Guid workspaceId, Guid userId, InvoiceProfileFields fields, long expectedVersion, DateTimeOffset at,
        CancellationToken cancellationToken)
    {
        async Task<SavedRow> CallAsync(CancellationToken ct)
        {
            await rls.ApplyAsync(ct);
            return await context.Database
                .SqlQuery<SavedRow>($"""
                    SELECT outcome, version
                      FROM ops.save_invoice_profile(
                           {accountId}, {workspaceId}, {userId}, {fields.Company}, {fields.TaxId}, {fields.AddressLine},
                           {fields.City}, {fields.Country}, {fields.BillingEmail}, {expectedVersion}, {at})
                    """)
                .SingleAsync(ct);
        }

        SavedRow row;
        if (context.Database.CurrentTransaction is not null)
        {
            row = await CallAsync(cancellationToken);
        }
        else
        {
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
            row = await CallAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return new InvoiceProfileSaveResult(Enum.Parse<InvoiceProfileSaveOutcome>(row.Outcome), row.Version);
    }
}

/// <summary>The worker's side: it reads unsent details and records what the provider took.</summary>
internal sealed class InvoiceProfileSyncStore(ApplicationDbContext context) : IInvoiceProfileSyncStore
{
    private sealed class Row
    {
        public Guid AccountId { get; init; }
        public string ProviderCustomerId { get; init; } = null!;
        public string Company { get; init; } = null!;
        public string? TaxId { get; init; }
        public string AddressLine { get; init; } = null!;
        public string City { get; init; } = null!;
        public string Country { get; init; } = null!;
        public string BillingEmail { get; init; } = null!;
        public long Version { get; init; }
    }

    public async Task<IReadOnlyList<UnsentInvoiceProfile>> ListUnsentAsync(int take, CancellationToken cancellationToken) =>
        (await Unsent().OrderBy(_ => EF.Functions.Random()).Take(take).ToListAsync(cancellationToken)).Select(ToUnsent).ToList();

    public async Task<UnsentInvoiceProfile?> FindUnsentAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var rows = await Unsent().Where(r => r.AccountId == accountId).Take(1).ToListAsync(cancellationToken);
        return rows.Count == 0 ? null : ToUnsent(rows[0]);
    }

    public Task MarkSentAsync(Guid accountId, long version, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync(
            $"UPDATE billing.invoice_profiles SET synced_version = CASE WHEN version = {version} THEN version END WHERE account_id = {accountId}",
            cancellationToken);

    private IQueryable<Row> Unsent() =>
        from p in context.InvoiceProfiles.AsNoTracking()
        join c in context.BillingCustomers.AsNoTracking() on p.AccountId equals c.AccountId
        where p.SyncedVersion == null || p.SyncedVersion < p.Version
        select new Row
        {
            AccountId = p.AccountId,
            ProviderCustomerId = c.ProviderCustomerId,
            Company = p.Company,
            TaxId = p.TaxId,
            AddressLine = p.AddressLine,
            City = p.City,
            Country = p.Country,
            BillingEmail = p.BillingEmail,
            Version = p.Version,
        };

    private static UnsentInvoiceProfile ToUnsent(Row r) => new(
        r.AccountId, r.ProviderCustomerId,
        new InvoiceProfileFields(r.Company, r.TaxId, r.AddressLine, r.City, r.Country, r.BillingEmail), r.Version);
}
