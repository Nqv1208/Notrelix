using Notrelix.Application.Common.Models;
using Notrelix.Application.Common.Requests.Scoping;
using Notrelix.Application.Features.Accounts.Public.Security;
using Notrelix.Domain.Identity.Mfa;
using Notrelix.Application.Features.Identity.Abstractions;
using Notrelix.Application.Features.Identity.Auth.Services;
using Notrelix.Application.Features.Identity.Security.Abstractions;
using Notrelix.Domain.Identity.Security;

namespace Notrelix.Application.Features.Identity.Auth.Commands.RefreshToken;

/// <summary>
/// Rotates the refresh credential of one session. The session keeps its id for its whole life, so a
/// step-up proof and the "this device" mark survive a refresh. The credential that was just replaced
/// answers with the new one for <see cref="SessionLifetimePolicy.RotationGrace"/> (two tabs refreshing
/// together, a lost response retried); after that, presenting it again is treated as theft and ends the
/// session. A session ends 30 days after its last refresh and 90 days after it began.
/// </summary>
public record RefreshTokenCommand : ICommand<Result<AuthResult>>, IWriteRequest, IGlobalRequest, IAnonymousRequest
{
    public required string RefreshToken { get; init; }
}

public class RefreshTokenCommandHandler : IRequestHandler<RefreshTokenCommand, Result<AuthResult>>
{
    private static readonly TimeSpan SessionRevocationMarkerTtl = TimeSpan.FromHours(24);
    private static readonly TimeSpan RacePoll = TimeSpan.FromMilliseconds(100);
    private const int RacePolls = 20;

    private readonly IIdentityDbContext _context;
    private readonly IAccountSecurityPolicyFacts _securityPolicy;
    private readonly IJwtService _jwtService;
    private readonly IJwtBlacklistService _jwtBlacklist;
    private readonly IRefreshRotationLedger _ledger;
    private readonly ISecurityActivityRecorder _activity;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly CredentialScope? _credentialScope;

    public RefreshTokenCommandHandler(
        IIdentityDbContext context,
        IAccountSecurityPolicyFacts securityPolicy,
        IJwtService jwtService,
        IJwtBlacklistService jwtBlacklist,
        IRefreshRotationLedger ledger,
        ISecurityActivityRecorder activity,
        IDateTimeProvider dateTimeProvider,
        CredentialScope? credentialScope = null)
    {
        _credentialScope = credentialScope;
        _context = context;
        _securityPolicy = securityPolicy;
        _jwtService = jwtService;
        _jwtBlacklist = jwtBlacklist;
        _ledger = ledger;
        _activity = activity;
        _dateTimeProvider = dateTimeProvider;
    }

    public async Task<Result<AuthResult>> Handle(RefreshTokenCommand request, CancellationToken cancellationToken)
    {
        var now = _dateTimeProvider.UtcNow;
        var presentedHash = RefreshTokenHash.Create(request.RefreshToken).Hash;

        // The credential scope is bound to the owner of the session this refresh token names, whether the
        // token is the session's current one or the one its last rotation replaced.
        if (_credentialScope is not null)
            await _credentialScope.EnterByRefreshTokenAsync(presentedHash, cancellationToken);

        var session = await _context.Sessions
            .FirstOrDefaultAsync(s =>
                s.RefreshTokenHash.Hash == presentedHash ||
                s.PreviousRefreshTokenHash == presentedHash,
                cancellationToken);

        if (session is null)
        {
            return Result<AuthResult>.Failure(InvalidRefreshTokenError);
        }

        if (session.RefreshTokenHash.Hash != presentedHash)
        {
            return await HandleReplacedCredentialAsync(session, request.RefreshToken, presentedHash, now, cancellationToken);
        }

        if (session.Status != SessionStatus.Active || session.ExpiresAt <= now)
        {
            return Result<AuthResult>.Failure(InvalidRefreshTokenError);
        }

        var user = await _context.Users
            .FirstOrDefaultAsync(u => u.Id == session.UserId, cancellationToken);

        if (user is null)
        {
            return Result<AuthResult>.Failure(InvalidRefreshTokenError);
        }

        if (user.Status is not UserStatus.Active)
        {
            session.Revoke(now);
            return Result<AuthResult>.Failure(InvalidRefreshTokenError);
        }

        // An Account that came to require MFA after this session began stops it at its next refresh.
        if (await MfaEnrollmentRequiredAsync(user.Id, cancellationToken))
        {
            return Result<AuthResult>.Failure(MfaEnrollmentRequiredError);
        }

        // Two requests presenting one credential at the same moment: one rotates, the other is served
        // the new credential once that rotation is committed.
        if (!await _ledger.TryClaimAsync(presentedHash, cancellationToken))
        {
            var served = await ServeRacedRotationAsync(request.RefreshToken, presentedHash, cancellationToken);
            if (served is not null)
            {
                return served;
            }

            // No rotation landed. When the session still holds this credential, the request that took the
            // claim failed before its commit (a version conflict, say), so the person's retry must not
            // wait on a claim nobody will complete: take it over. A late commit of the first request
            // loses on the session's version, so two rotations cannot both land.
            if (!await HoldsCredentialAsync(presentedHash, cancellationToken))
            {
                return Result<AuthResult>.Failure(InvalidRefreshTokenError);
            }

            await _ledger.ReleaseClaimAsync(presentedHash, cancellationToken);
            if (!await _ledger.TryClaimAsync(presentedHash, cancellationToken))
            {
                return await ServeRacedRotationAsync(request.RefreshToken, presentedHash, cancellationToken)
                    ?? Result<AuthResult>.Failure(InvalidRefreshTokenError);
            }
        }

        var newRefreshToken = _jwtService.GenerateRefreshToken();
        session.Rotate(RefreshTokenHash.Create(newRefreshToken), now);
        await _ledger.RecordSuccessorAsync(request.RefreshToken, newRefreshToken, cancellationToken);

        return Result<AuthResult>.Success(BuildResult(user, session.Id, newRefreshToken, session.ExpiresAt));
    }

    /// <summary>The presented credential is the one the session's last rotation replaced.</summary>
    private async Task<Result<AuthResult>> HandleReplacedCredentialAsync(
        UserSession session, string presentedToken, string presentedHash, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // A session that already ended has nothing left to protect.
        if (session.Status != SessionStatus.Active)
        {
            return Result<AuthResult>.Failure(InvalidRefreshTokenError);
        }

        if (session.IsWithinRotationGrace(presentedHash, now))
        {
            return await ServeGraceAsync(
                session.UserId, session.Id, session.RefreshTokenHash.Hash, session.ExpiresAt, presentedToken, cancellationToken);
        }

        // Outside the window a replaced credential can only be a copy someone kept: the person and the
        // presenter cannot both be its only holder, so the session ends for both.
        session.Revoke(now, SessionRevocationReasons.RefreshTokenReuse);
        await _jwtBlacklist.RevokeSessionBeforeAsync(session.Id, now, SessionRevocationMarkerTtl);
        _activity.Record(session.UserId, SecurityActivityType.SessionRevoked, now, session.Id);

        return Result<AuthResult>.Failure(InvalidRefreshTokenError);
    }

    /// <returns>The served credential, or <c>null</c> when no rotation of the presented one landed in time.</returns>
    private async Task<Result<AuthResult>?> ServeRacedRotationAsync(string presentedToken, string presentedHash, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < RacePolls; attempt++)
        {
            await Task.Delay(RacePoll, cancellationToken);

            // Not tracked: the session read above is cached by the context and would not show the commit.
            var rotated = await _context.Sessions
                .AsNoTracking()
                .Where(s => s.PreviousRefreshTokenHash == presentedHash && s.Status == SessionStatus.Active)
                .Select(s => new { s.Id, s.UserId, s.ExpiresAt, CurrentHash = s.RefreshTokenHash.Hash })
                .FirstOrDefaultAsync(cancellationToken);

            if (rotated is not null)
            {
                return await ServeGraceAsync(rotated.UserId, rotated.Id, rotated.CurrentHash, rotated.ExpiresAt, presentedToken, cancellationToken);
            }
        }

        return null;
    }

    private async Task<bool> HoldsCredentialAsync(string presentedHash, CancellationToken cancellationToken) =>
        await _context.Sessions
            .AsNoTracking()
            .AnyAsync(s => s.RefreshTokenHash.Hash == presentedHash && s.Status == SessionStatus.Active, cancellationToken);

    /// <summary>Answers a retry with the credential that replaced the presented one, if it is still the current one.</summary>
    private async Task<Result<AuthResult>> ServeGraceAsync(
        Guid userId, Guid sessionId, string currentHash, DateTimeOffset sessionExpiresAt, string presentedToken, CancellationToken cancellationToken)
    {
        var successor = await _ledger.RecallSuccessorAsync(presentedToken, cancellationToken);
        if (successor is null || RefreshTokenHash.Create(successor).Hash != currentHash)
        {
            return Result<AuthResult>.Failure(InvalidRefreshTokenError);
        }

        var user = await _context.Users
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

        if (user is null || user.Status is not UserStatus.Active)
        {
            return Result<AuthResult>.Failure(InvalidRefreshTokenError);
        }

        if (await MfaEnrollmentRequiredAsync(user.Id, cancellationToken))
        {
            return Result<AuthResult>.Failure(MfaEnrollmentRequiredError);
        }

        return Result<AuthResult>.Success(BuildResult(user, sessionId, successor, sessionExpiresAt));
    }

    /// <summary>The person is in an Account that requires MFA and holds no active factor.</summary>
    private async Task<bool> MfaEnrollmentRequiredAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (!await _securityPolicy.IsMfaRequiredForPersonAsync(userId, cancellationToken))
        {
            return false;
        }

        return !await _context.UserMfaMethods
            .AnyAsync(m => m.UserId == userId && m.Status == MfaMethodStatus.Active, cancellationToken);
    }

    private AuthResult BuildResult(User user, Guid sessionId, string refreshToken, DateTimeOffset sessionExpiresAt) => new()
    {
        AccessToken = _jwtService.GenerateAccessToken(user, sessionId),
        RefreshToken = refreshToken,
        ExpiresAt = _dateTimeProvider.UtcNow.UtcDateTime.AddHours(1),
        RefreshTokenExpiresAt = sessionExpiresAt.UtcDateTime,
        User = new UserDto
        {
            Id = user.Id,
            Email = user.Email.Value,
            Name = user.Name,
            AvatarUrl = user.AvatarUrl,
            EmailConfirmed = user.EmailConfirmed
        }
    };

    private static readonly ApplicationError MfaEnrollmentRequiredError = new(
        "identity.auth.mfa-enrollment-required",
        "Your account requires multi-factor authentication. Sign in again to set it up.",
        ApplicationErrorType.Authentication);

    private static readonly ApplicationError InvalidRefreshTokenError = new(
        "identity.auth.invalid-refresh-token",
        "Refresh token is invalid or expired",
        ApplicationErrorType.Authentication);
}
