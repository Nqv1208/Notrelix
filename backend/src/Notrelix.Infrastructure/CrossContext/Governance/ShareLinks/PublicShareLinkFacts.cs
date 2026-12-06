using Notrelix.Application.Features.Governance.Public.ShareLinks;
using Notrelix.Domain.Governance.ShareLinks;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.CrossContext.Governance.ShareLinks;

public sealed class PublicShareLinkFactsReader : IPublicShareLinkFacts
{
    private readonly ApplicationDbContext _context;
    private readonly IDateTimeProvider _clock;

    public PublicShareLinkFactsReader(ApplicationDbContext context, IDateTimeProvider clock)
    {
        _context = context;
        _clock = clock;
    }

    public async Task<PublicPageLinkFact?> FindOpenPageLinkAsync(string tokenHash, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var pageKind = ResourceKind.Create("documents.page");
        // The digest is the only locator, so the tenant filter cannot apply before the tenant is known.
        return await _context.ShareLinks.IgnoreQueryFilters().AsNoTracking()
            .Where(l => l.TokenHash.Hash == tokenHash
                        && l.ResourceKind == pageKind
                        && l.AccessMode == ShareLinkAccessMode.Public
                        && l.Status == ShareLinkStatus.Active
                        && l.ExpiresAt != null && l.ExpiresAt > now)
            .Select(l => new PublicPageLinkFact(l.AccountId, l.WorkspaceId, l.ResourceId))
            .FirstOrDefaultAsync(cancellationToken);
    }
}
