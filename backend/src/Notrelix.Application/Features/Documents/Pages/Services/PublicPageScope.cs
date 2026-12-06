using Notrelix.Application.Common.Data.Rls;
using Notrelix.Application.Features.Accounts.Public.Status;
using Notrelix.Application.Features.Documents.Abstractions;
using Notrelix.Application.Features.Governance.Public.ShareLinks;
using Notrelix.Application.Features.Workspaces.Public.Sharing;

namespace Notrelix.Application.Features.Documents.Pages.Services;

/// <summary>
/// Opens the page an anonymous visitor holds a public link token for, and makes that one page's tenant the
/// scope of the rest of the request. Where the host sets database session context the database derives the page
/// from the digest of the token and binds the request to it (the per-page principal: it can read that page and
/// its blocks, nothing else); a token that opens nothing returns null. Where it does not (in-memory hosts) the
/// same gate runs here. Every refusal is the same null, so a wrong, revoked, expired, trashed or switched-off
/// link is indistinguishable from an unknown token.
/// </summary>
public sealed class PublicPageScope
{
    private static readonly SystemOperationReason Reason =
        new("PublicPage", "an anonymous visitor opens a page by its public link token; the scope is bound to that one page");

    private readonly IDocumentDbContext _context;
    private readonly ICurrentTenantContext _tenant;
    private readonly IRlsSessionContext _rls;
    private readonly IPublicShareLinkFacts _links;
    private readonly IWorkspaceSharingFacts _sharing;
    private readonly IAccountStatusFacts _accountStatus;

    public PublicPageScope(
        IDocumentDbContext context,
        ICurrentTenantContext tenant,
        IRlsSessionContext rls,
        IPublicShareLinkFacts links,
        IWorkspaceSharingFacts sharing,
        IAccountStatusFacts accountStatus)
    {
        _context = context;
        _tenant = tenant;
        _rls = rls;
        _links = links;
        _sharing = sharing;
        _accountStatus = accountStatus;
    }

    /// <summary>The live page the token opens, or null when it opens nothing.</summary>
    public async Task<Page?> OpenAsync(string linkToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(linkToken) || linkToken.Length > PublicShareLinkToken.MaxLength) return null;
        var digest = PublicShareLinkToken.Hash(linkToken);

        Guid pageId, accountId, workspaceId;
        if (_rls.IsSessionContextEnabled)
        {
            if (await _rls.EnterPublicPageScopeAsync(digest, Reason, ct) is not { } binding) return null;
            (pageId, accountId, workspaceId) = (binding.PageId, binding.AccountId, binding.WorkspaceId);
        }
        else
        {
            if (await _links.FindOpenPageLinkAsync(digest, ct) is not { } link) return null;
            var facts = await _sharing.FindAsync(link.WorkspaceId, ct);
            if (facts is not { IsActive: true, AllowsPublicLinks: true }) return null;
            if (!(await _accountStatus.GetAsync(link.AccountId, ct)).IsOperating()) return null;
            (pageId, accountId, workspaceId) = (link.PageId, link.AccountId, link.WorkspaceId);
        }

        _tenant.SetWorkspace(accountId, workspaceId, null);
        return await _context.Pages.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == pageId && p.DeletedAt == null && p.Status == PageStatus.Active, ct);
    }
}
