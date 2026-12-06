using Notrelix.Domain.Accounts.Members;

namespace Notrelix.Application.Features.Accounts.Admin;

/// <summary>The Account administration writes that sit outside the tenant tables' own policies: each is a bounded database function.</summary>
public interface IAccountAdminStore
{
    /// <summary>Names and emails of the Account's people. Only an administrator of the request's Account gets rows.</summary>
    Task<IReadOnlyDictionary<Guid, (string Name, string Email)>> MemberDirectoryAsync(Guid accountId, CancellationToken ct);

    /// <summary>Serialises owner-affecting writes of one Account: held until the request transaction ends.</summary>
    Task LockOwnersAsync(Guid accountId, CancellationToken ct);

    /// <summary>Projects a member's role or standing ("Active", "Suspended", "Removed") onto the Account-level grant.</summary>
    Task SetMemberGrantAsync(Guid accountId, Guid userId, AccountRole role, string state, DateTimeOffset now, CancellationToken ct);

    /// <summary>Claims the invitation behind a token digest for the person. Always the same answer when it cannot.</summary>
    Task<AcceptedAccountInvitation?> AcceptInvitationAsync(string tokenHash, Guid userId, DateTimeOffset now, CancellationToken ct);

    /// <summary>Joins the person to the Accounts that auto-join their verified, confirmed email domain. Returns how many.</summary>
    Task<int> JoinByVerifiedDomainAsync(Guid userId, DateTimeOffset now, CancellationToken ct);

    /// <summary>Marks the Account's Pending invitations past their expiry as Expired. Refuses an empty Account id.</summary>
    Task<int> ExpireInvitationsAsync(Guid accountId, DateTimeOffset now, CancellationToken ct);
}

public sealed record AcceptedAccountInvitation(Guid AccountId, bool AlreadyMember);

public static class AccountAdminErrors
{
    public const string InvitationInvalid = "accounts.invitation.invalid";
    public const string AlreadyMember = "accounts.invitation.already-member";
    public const string StepUpRequired = "identity.security.step-up-required";
    public const string NameMismatch = "accounts.close.name-mismatch";
    public const string RegionUnsupported = "accounts.region.unsupported";
    public const string RouteSlugTaken = "accounts.route.slug-taken";
    public const string RouteWorkspaceForeign = "accounts.route.workspace-foreign";
    public const string OwnerOnly = "accounts.owner-only";
}

internal static class AccountAdminSupport
{
    public static void RequireVersion(long actual, long expected)
    {
        if (actual != expected)
            throw new PreconditionFailedException(
                "The resource was modified by another request. Reload and retry.", "common.precondition-failed", expected, actual);
    }

    public static AccountRole ParseRole(string role) =>
        Enum.TryParse<AccountRole>(role, ignoreCase: false, out var parsed) && Enum.IsDefined(parsed)
            ? parsed
            : throw new Notrelix.Application.Common.Exceptions.ValidationException("Choose Owner, Admin, Member, BillingAdmin or SecurityAdmin.");

    /// <summary>An Admin never creates, changes or removes an Owner; only an Owner does.</summary>
    public static void RequireOwnerForOwnerChange(AccountRole actor, params AccountRole[] touched)
    {
        if (actor != AccountRole.Owner && touched.Contains(AccountRole.Owner))
            throw new ForbiddenException("Only an Owner can change an Owner.", AccountAdminErrors.OwnerOnly);
    }
}
