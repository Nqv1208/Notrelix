
namespace Notrelix.Application.Features.Governance.Public.ShareLinks;

/// <summary>
/// Governance-published facts about public share links, for the contexts that serve a resource to a visitor with
/// no sign-in. Used where the host sets no database session context; where it does, the database derives the
/// same facts itself (RLS 037) and this is never asked.
/// </summary>
public interface IPublicShareLinkFacts
{
    /// <summary>
    /// The page an open public link opens: Active, access mode Public, unexpired, for a documents page. Null for a
    /// wrong, revoked, expired or non-page link. Looked up by the token digest across tenants.
    /// </summary>
    Task<PublicPageLinkFact?> FindOpenPageLinkAsync(string tokenHash, CancellationToken cancellationToken);
}

public sealed record PublicPageLinkFact(Guid AccountId, Guid WorkspaceId, Guid PageId);

/// <summary>The one way a presented link token becomes the digest every lookup uses; the raw token is never stored or logged.</summary>
public static class PublicShareLinkToken
{
    /// <summary>A real token is 64 characters; this bound only keeps absurd input away from the hash.</summary>
    public const int MaxLength = 128;

    public static string Hash(string rawToken) => ShareLinkTokenHash.Create(rawToken).Hash;
}
