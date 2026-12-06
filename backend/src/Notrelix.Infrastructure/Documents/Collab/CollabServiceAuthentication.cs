using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Net.Http.Headers;

namespace Notrelix.Infrastructure.Documents.Collab;

public static class CollabServiceAuthentication
{
    public const string SchemeName = "NotrelixCollabService";

    /// <summary>The bearer prefix that routes a request to this scheme instead of the user token schemes.</summary>
    public const string TokenPrefix = "ncs_";

    /// <summary>Names the person the collab server acts for on one call (its ticket's person).</summary>
    public const string ActingUserHeader = "X-Collab-User";

    public const string InternalServiceRole = "InternalService";
}

public sealed class CollabServiceAuthenticationOptions : AuthenticationSchemeOptions;

/// <summary>
/// Authenticates the collab server: <c>Authorization: Bearer ncs_&lt;secret&gt;</c>, compared in constant time
/// with <c>Collab:ServiceToken</c>. The principal carries the <c>InternalService</c> role and, when the call
/// names one in <c>X-Collab-User</c>, that person as <c>sub</c>, so the call then runs through the ordinary
/// request pipeline (membership, permission, resource scope, RLS) as that person and never with more. With live
/// editing off, nothing authenticates.
/// </summary>
public sealed class CollabServiceAuthenticationHandler : AuthenticationHandler<CollabServiceAuthenticationOptions>
{
    private readonly IOptionsMonitor<CollabOptions> _collab;

    public CollabServiceAuthenticationHandler(
        IOptionsMonitor<CollabServiceAuthenticationOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        IOptionsMonitor<CollabOptions> collab)
        : base(options, logger, encoder)
    {
        _collab = collab;
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var settings = _collab.CurrentValue;
        var header = Request.Headers[HeaderNames.Authorization].ToString();
        if (!settings.Enabled
            || !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            || header.Length > 512)
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var presented = Encoding.UTF8.GetBytes(header["Bearer ".Length..].Trim());
        var expected = Encoding.UTF8.GetBytes(settings.ServiceToken);
        // Hash both so the comparison length does not depend on the secret length.
        if (expected.Length == 0
            || !CryptographicOperations.FixedTimeEquals(SHA256.HashData(presented), SHA256.HashData(expected)))
        {
            return Task.FromResult(AuthenticateResult.Fail("The collab service token is not valid."));
        }

        var claims = new List<Claim> { new(ClaimTypes.Role, CollabServiceAuthentication.InternalServiceRole) };
        if (Guid.TryParse(Request.Headers[CollabServiceAuthentication.ActingUserHeader].ToString(), out var user) && user != Guid.Empty)
        {
            claims.Add(new Claim("sub", user.ToString("D")));
        }

        var identity = new ClaimsIdentity(claims, Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(
            new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
    }
}
