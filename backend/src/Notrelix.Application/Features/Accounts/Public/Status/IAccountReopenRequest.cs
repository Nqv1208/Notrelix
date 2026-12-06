namespace Notrelix.Application.Features.Accounts.Public.Status;

/// <summary>
/// Marks the one request that may write on a Closed Account: the Owner's reopen. The access policy lets it past the
/// closed-account write refusal only while the Account is still inside <see cref="AccountClosurePolicy.ReopenWindowDays"/>
/// days of its closure; every other write on a Closed Account stays refused.
/// </summary>
public interface IAccountReopenRequest;

public static class AccountClosurePolicy
{
    /// <summary>How long after closing an Owner may reopen the Account (the data is kept at least this long).</summary>
    public const int ReopenWindowDays = 30;
}
