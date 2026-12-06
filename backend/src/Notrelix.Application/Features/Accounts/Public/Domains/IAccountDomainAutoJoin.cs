namespace Notrelix.Application.Features.Accounts.Public.Domains;

/// <summary>
/// Accounts-published reaction for Identity's sign-in completion. Never throws (an error is logged and swallowed), so it can
/// never fail a sign-in; only Accounts whose verified domain matches the person's confirmed email and that switched
/// auto-join on take part, and the person joins as a Member only.
/// </summary>
public interface IAccountDomainAutoJoin
{
    Task TryJoinAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken);
}
