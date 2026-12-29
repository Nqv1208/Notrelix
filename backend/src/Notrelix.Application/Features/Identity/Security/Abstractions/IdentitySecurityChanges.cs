using Notrelix.Domain.Identity.Security;

namespace Notrelix.Application.Features.Identity.Security.Abstractions;

/// <summary>
/// The kinds of identity security change the platform operator can audit. The names are persisted (with
/// <see cref="EventTypePrefix"/>) and exposed to the operator: add values, never rename.
/// </summary>
public static class IdentitySecurityChanges
{
    public const string EventTypePrefix = "Identity.";

    /// <summary>The one change with no line in the person's own feed.</summary>
    public const string RecoveryCodesRegenerated = "RecoveryCodesRegenerated";

    /// <summary>Every feed type except the sign-ins, which change nothing, plus the changes the feed does not show.</summary>
    public static readonly IReadOnlySet<string> All = Enum.GetValues<SecurityActivityType>()
        .Where(t => t is not (SecurityActivityType.SignInSucceeded or SecurityActivityType.SignInFailed))
        .Select(t => t.ToString())
        .Append(RecoveryCodesRegenerated)
        .ToHashSet(StringComparer.Ordinal);
}
