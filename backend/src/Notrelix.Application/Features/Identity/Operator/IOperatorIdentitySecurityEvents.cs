namespace Notrelix.Application.Features.Identity.Operator;

/// <summary>One identity security change. It holds no secret, provider subject or email.</summary>
/// <param name="UserId">The person whose security changed.</param>
/// <param name="ActorUserId">Who made the change: the person, or another one (a workspace Owner resetting MFA).</param>
/// <param name="Kind">One of <c>IdentitySecurityChanges</c>.</param>
public sealed record OperatorIdentitySecurityEventDto(
    Guid Id,
    Guid UserId,
    Guid ActorUserId,
    string Kind,
    string Result,
    DateTimeOffset OccurredAt,
    string? IpAddress,
    string? UserAgent,
    Guid? SessionId);

/// <summary>
/// Identity security changes for the platform operator, newest first. <paramref name="before"/> and
/// <paramref name="beforeId"/> are the last row of the previous page. Each call writes an operator audit entry.
/// </summary>
public interface IOperatorIdentitySecurityEvents
{
    Task<IReadOnlyList<OperatorIdentitySecurityEventDto>> ListAsync(
        Guid? userId, string? kind, DateTimeOffset? before, Guid? beforeId, int take, CancellationToken cancellationToken);
}
