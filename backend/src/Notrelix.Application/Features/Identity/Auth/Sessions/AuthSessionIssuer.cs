using Notrelix.Application.Features.Accounts.Public.Domains;
using Notrelix.Application.Features.Identity.Abstractions;
using Notrelix.Application.Features.Identity.Security.Abstractions;
using Notrelix.Domain.Identity.Security;

namespace Notrelix.Application.Features.Identity.Auth.Sessions;

public sealed class AuthSessionIssuer : IAuthSessionIssuer
{
    private readonly IJwtService _jwtService;
    private readonly IIdentityDbContext _identityContext;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly IClientMetadata _clientMetadata;
    private readonly ISecurityActivityRecorder _activity;
    private readonly IAccountDomainAutoJoin _autoJoin;
    private readonly ILogger<AuthSessionIssuer> _logger;

    public AuthSessionIssuer(
        IJwtService jwtService,
        IIdentityDbContext identityContext,
        IDateTimeProvider dateTimeProvider,
        IClientMetadata clientMetadata,
        ISecurityActivityRecorder activity,
        IAccountDomainAutoJoin autoJoin,
        ILogger<AuthSessionIssuer> logger)
    {
        _jwtService = jwtService;
        _identityContext = identityContext;
        _dateTimeProvider = dateTimeProvider;
        _clientMetadata = clientMetadata;
        _activity = activity;
        _autoJoin = autoJoin;
        _logger = logger;
    }

    public async Task<AuthResult> IssueAsync(User user, DateTimeOffset now, CancellationToken ct)
    {
        var refreshToken = _jwtService.GenerateRefreshToken();
        var tokenHash = RefreshTokenHash.Create(refreshToken);

        var session = UserSession.Create(user.Id, tokenHash, now + SessionLifetimePolicy.IdleLifetime, now,
            _clientMetadata.IpAddress, _clientMetadata.UserAgent,
            _clientMetadata.ClientKind, _clientMetadata.DeviceName);
        _identityContext.Sessions.Add(session);
        _activity.Record(user.Id, SecurityActivityType.SignInSucceeded, now, session.Id);

        var accessToken = _jwtService.GenerateAccessToken(user, session.Id);

        // After the sign-in succeeded: additive, never blocks or fails it. The hook logs its own errors; anything that still
        // escapes it (another hook implementation, a failing rollback) is dropped here so the sign-in goes on.
        try
        {
            await _autoJoin.TryJoinAsync(user.Id, now, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            // Only the user id and the exception type: the exception message could carry an address.
            _logger.LogWarning("Domain auto-join hook threw for user {UserId} ({ExceptionType}); the sign-in continues", user.Id, ex.GetType().Name);
        }

        return new AuthResult
        {
            AccessToken = accessToken,
            RefreshToken = refreshToken,
            ExpiresAt = _dateTimeProvider.UtcNow.AddHours(1).UtcDateTime,
            RefreshTokenExpiresAt = session.ExpiresAt.UtcDateTime,
            User = new UserDto
            {
                Id = user.Id,
                Email = user.Email.Value,
                Name = user.Name,
                AvatarUrl = user.AvatarUrl,
                EmailConfirmed = user.EmailConfirmed
            }
        };
    }
}