using Notrelix.Application.Common.Models;
using Notrelix.Application.Common.Requests.Scoping;
using Notrelix.Application.Features.Identity.OAuth.Native;

namespace Notrelix.Application.Features.Identity.OAuth.Commands.StartNativeFlow;

/// <summary>
/// A native app asks to sign its person in with a provider or the company sign-in. Nothing leaves for a provider yet: the
/// answer is the id of a flow the person must confirm in the system browser first.
/// </summary>
public sealed record StartNativeFlowCommand
    : ICommand<Result<string>>, IAnonymousRequest, IGlobalRequest, INoDataRequest
{
    /// <summary>The kind the request's <c>X-Notrelix-Client</c> header names; null when it names none.</summary>
    public string? ClientKind { get; init; }

    /// <summary><c>github</c>, <c>google</c>, <c>microsoft</c> or <c>sso</c>.</summary>
    public string? Provider { get; init; }

    /// <summary>The work email, for <c>sso</c> only.</summary>
    public string? Email { get; init; }

    public string? CodeChallenge { get; init; }
    public string? ReturnUri { get; init; }
}

public sealed class StartNativeFlowCommandHandler(INativeFlowStore store)
    : IRequestHandler<StartNativeFlowCommand, Result<string>>
{
    public const string Sso = "sso";
    private static readonly string[] Providers = ["github", "google", "microsoft", Sso];

    public async Task<Result<string>> Handle(StartNativeFlowCommand request, CancellationToken cancellationToken)
    {
        var provider = request.Provider?.Trim().ToLowerInvariant();
        var email = request.Email?.Trim().ToLowerInvariant();
        if (NativeAuthHandoff.KindOf(request.ClientKind) is not { } kind
            || provider is null || !Providers.Contains(provider)
            || !NativeAuthHandoff.IsChallenge(request.CodeChallenge)
            || !string.Equals(request.ReturnUri, NativeAuthHandoff.ReturnUri, StringComparison.Ordinal)
            || (provider == Sso && (string.IsNullOrEmpty(email) || email.Length > 256 || !email.Contains('@'))))
        {
            return Result<string>.Failure(new ApplicationError(
                NativeAuthErrorCodes.InvalidRequest,
                "A native sign-in needs the X-Notrelix-Client header, a known provider, a PKCE S256 codeChallenge and the registered returnUri.",
                ApplicationErrorType.Validation));
        }

        var flowId = await store.CreateAsync(
            new NativeFlow(kind, request.CodeChallenge!, provider, provider == Sso ? email : null), cancellationToken);
        return Result<string>.Success(flowId);
    }
}
