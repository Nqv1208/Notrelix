using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Identity.OAuth.Abstractions;
using Notrelix.Application.Features.Identity.OAuth.DTOs;
using Notrelix.Application.Features.Identity.OAuth.Native;
using Notrelix.Application.Common.Requests.Scoping;

namespace Notrelix.Application.Features.Identity.OAuth.Commands.StartOAuthLogin;

public sealed record StartOAuthLoginCommand
    : ICommand<Result<OAuthLoginStartResult>>,
      IAnonymousRequest, INoDataRequest,
      IGlobalRequest
{
    public required OAuthProvider Provider { get; init; }
    public string? ReturnUrl { get; init; }

    /// <summary>The random value the starting browser holds in a cookie; only its hash is kept with the state. Null for a native flow, which the PKCE challenge binds instead.</summary>
    public string? BrowserBinding { get; init; }

    /// <summary>Set when a native app started the flow: the callback hands a one-time code to it instead of setting cookies.</summary>
    public NativeLoginContext? Native { get; init; }
}

public sealed class StartOAuthLoginCommandHandler
    : IRequestHandler<StartOAuthLoginCommand, Result<OAuthLoginStartResult>>
{
    /// <summary>The provider is unknown, disabled or not configured: no redirect to it is made.</summary>
    public const string ProviderUnavailableCode = OAuthLoginErrorCodes.ProviderUnavailable;

    private readonly IOAuthOptionsProvider _optionsProvider;
    private readonly IOAuthProviderClient _providerClient;
    private readonly IOAuthStateStore _stateStore;
    private readonly IDateTimeProvider _dateTimeProvider;

    public StartOAuthLoginCommandHandler(
        IOAuthOptionsProvider optionsProvider,
        IOAuthProviderClient providerClient,
        IOAuthStateStore stateStore,
        IDateTimeProvider dateTimeProvider)
    {
        _optionsProvider = optionsProvider;
        _providerClient = providerClient;
        _stateStore = stateStore;
        _dateTimeProvider = dateTimeProvider;
    }

    public async Task<Result<OAuthLoginStartResult>> Handle(
        StartOAuthLoginCommand request,
        CancellationToken cancellationToken)
    {
        if (!_optionsProvider.IsProviderEnabled(request.Provider))
        {
            return Result<OAuthLoginStartResult>.Failure(new ApplicationError(
                ProviderUnavailableCode,
                $"OAuth provider {request.Provider} is not enabled.",
                ApplicationErrorType.NotFound));
        }

        var state = GenerateCryptographicValue();
        var nonce = GenerateCryptographicValue();

        string? codeVerifier = null;
        string? codeChallenge = null;

        if (OAuthPkce.IsUsedBy(request.Provider))
        {
            codeVerifier = GenerateCryptographicValue();
            codeChallenge = ComputeCodeChallenge(codeVerifier);
        }

        var redirectUri = _optionsProvider.GetRedirectUri(request.Provider);

        var authRequest = new OAuthAuthorizationRequest(
            redirectUri, state, nonce, codeChallenge, "S256");

        var urlResult = await _providerClient.BuildAuthorizationUrlAsync(
            request.Provider, authRequest, cancellationToken);

        var expiresAt = _dateTimeProvider.UtcNow.AddMinutes(10);
        var loginState = new OAuthLoginState(
            state, nonce, codeVerifier, request.Provider, SafeReturnPath.OrNull(request.ReturnUrl), expiresAt,
            BindingHash: request.BrowserBinding is null ? null : StateBinding.Hash(request.BrowserBinding),
            Native: request.Native);

        await _stateStore.StoreAsync(loginState, TimeSpan.FromMinutes(10), cancellationToken);

        return Result<OAuthLoginStartResult>.Success(
            new OAuthLoginStartResult(urlResult.AuthorizationUrl));
    }

    private static string GenerateCryptographicValue()
    {
        var bytes = new byte[32];
        System.Security.Cryptography.RandomNumberGenerator.Fill(bytes);
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    private static string ComputeCodeChallenge(string codeVerifier)
    {
        using var sha256 = System.Security.Cryptography.SHA256.Create();
        var bytes = sha256.ComputeHash(
            System.Text.Encoding.ASCII.GetBytes(codeVerifier));
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }
}
