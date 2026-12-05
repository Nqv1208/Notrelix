using Notrelix.Application.Common.Models;
using Notrelix.Application.Common.Requests.Scoping;

using Notrelix.Application.Features.Identity.OAuth.Native;

namespace Notrelix.Application.Features.Identity.OAuth.Commands.ExchangeNativeAuthCode;

/// <summary>The app trades its one-time code and PKCE verifier for what a native password sign-in answers.</summary>
public sealed record ExchangeNativeAuthCodeCommand
    : ICommand<Result<AuthResult>>, IAnonymousRequest, IGlobalRequest, INoDataRequest
{
    public required string Code { get; init; }
    public required string CodeVerifier { get; init; }

    /// <summary>The kind the request's <c>X-Notrelix-Client</c> header names; null when it names none.</summary>
    public string? ClientKind { get; init; }
}

public sealed class ExchangeNativeAuthCodeCommandHandler(
    INativeAuthCodeStore store,
    ILogger<ExchangeNativeAuthCodeCommandHandler> logger)
    : IRequestHandler<ExchangeNativeAuthCodeCommand, Result<AuthResult>>
{
    public async Task<Result<AuthResult>> Handle(ExchangeNativeAuthCodeCommand request, CancellationToken cancellationToken)
    {
        // The code is used up first, whatever the caller got wrong: one guess per code.
        var grant = await store.ConsumeAsync(request.Code, cancellationToken);
        if (grant is null)
        {
            logger.LogWarning("Native exchange with an unknown, used or expired code");
            return Fail(NativeAuthErrorCodes.CodeInvalid);
        }

        if (!string.Equals(grant.Kind, request.ClientKind, StringComparison.Ordinal))
        {
            logger.LogWarning("Native exchange refused: code was issued to {Issued}, asked by {Asked}", grant.Kind, request.ClientKind ?? "none");
            return Fail(NativeAuthErrorCodes.ClientMismatch);
        }

        if (!NativeAuthHandoff.VerifierMatches(request.CodeVerifier, grant.CodeChallenge))
        {
            logger.LogWarning("Native exchange refused: the verifier does not answer the challenge");
            return Fail(NativeAuthErrorCodes.VerifierInvalid);
        }

        logger.LogInformation("Native exchange completed for a {Kind} client", grant.Kind);
        return Result<AuthResult>.Success(grant.Auth);
    }

    private static Result<AuthResult> Fail(string code) =>
        Result<AuthResult>.Failure(new ApplicationError(code, "The sign-in code cannot be exchanged.", ApplicationErrorType.Authentication));
}

public sealed class ExchangeNativeAuthCodeCommandValidator : AbstractValidator<ExchangeNativeAuthCodeCommand>
{
    public ExchangeNativeAuthCodeCommandValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(256);
        RuleFor(x => x.CodeVerifier).Must(NativeAuthHandoff.IsVerifier).WithMessage("CodeVerifier must be 43 to 128 base64url characters.");
        RuleFor(x => x.ClientKind).NotNull().WithMessage("The X-Notrelix-Client header must be mobile or desktop.");
    }
}
