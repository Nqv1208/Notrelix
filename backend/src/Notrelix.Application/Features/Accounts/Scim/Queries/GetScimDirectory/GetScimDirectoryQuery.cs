using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Accounts.Abstractions;
using Notrelix.Application.Features.Accounts.Audit;
using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Application.Features.Workspaces.Public.Lifecycle;
using Notrelix.Domain.Accounts.Audit;
using Notrelix.Domain.Accounts.Domains;
using Notrelix.Domain.Accounts.Scim;

namespace Notrelix.Application.Features.Accounts.Scim.Queries;

public sealed record GetScimDirectoryQuery
    : IQuery<Result<ScimDirectoryDto>>, IAuthenticatedRequest, IAccountRequest, IReadRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageAccountSecurity;
    public ResourceRef? Resource => null;
}

public sealed class GetScimDirectoryQueryHandler(
    IAccountDbContext context, ICurrentRequestContext request, IBillingCapabilityFacts billing, IAccountWorkspaceFacts workspaces)
    : IRequestHandler<GetScimDirectoryQuery, Result<ScimDirectoryDto>>
{
    public async Task<Result<ScimDirectoryDto>> Handle(GetScimDirectoryQuery query, CancellationToken ct)
    {
        var accountId = request.RequireAccountId();
        var directory = await context.ScimDirectories.AsNoTracking().FirstOrDefaultAsync(d => d.AccountId == accountId, ct);
        bool? included;
        try { included = await AccountScimPlan.IsIncludedAsync(billing, accountId, ct); }
        catch (BillingUnavailableException) { included = null; }

        var verified = await context.AccountDomains.AsNoTracking()
            .AnyAsync(d => d.AccountId == accountId && d.VerificationStatus == DomainVerificationStatus.Verified, ct);
        var live = (await workspaces.ListAsync(accountId, ct))
            .Where(w => w.Status == "Active")
            .Select(w => new ScimWorkspaceDto(w.Id, w.Name)).ToList();
        var failures = directory is null
            ? []
            : await context.ScimSyncRuns.AsNoTracking()
                .Where(r => r.AccountId == accountId && r.DirectoryId == directory.Id && r.Status == "Failed")
                .OrderByDescending(r => r.FinishedAt).Take(10)
                .Select(r => new ScimFailureDto(r.FinishedAt!.Value, r.ErrorMessage!))
                .ToListAsync(ct);

        return Result<ScimDirectoryDto>.Success(new ScimDirectoryDto(
            directory is { Status: "Active", BearerTokenHash: not null },
            included,
            verified,
            directory?.LastSyncAt,
            directory?.DefaultWorkspaceIds.Where(id => live.Any(w => w.Id == id)).ToList() ?? [],
            directory?.DefaultWorkspaceRole ?? "Member",
            live,
            failures));
    }
}

