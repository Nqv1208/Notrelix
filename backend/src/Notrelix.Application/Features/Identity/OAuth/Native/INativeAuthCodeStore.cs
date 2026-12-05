
namespace Notrelix.Application.Features.Identity.OAuth.Native;

/// <summary>What a one-time code stands for: the sign-in outcome and who may collect it.</summary>
public sealed record NativeAuthCodeGrant(string Kind, string CodeChallenge, AuthResult Auth);

public interface INativeAuthCodeStore
{
    /// <summary>Keeps the outcome for <see cref="NativeAuthHandoff.CodeLifetime"/> under a random code and returns the code. Only its hash is stored.</summary>
    Task<string> IssueAsync(NativeAuthCodeGrant grant, CancellationToken cancellationToken);

    /// <summary>One atomic read-and-remove: a code works once, whatever the caller then does with it.</summary>
    Task<NativeAuthCodeGrant?> ConsumeAsync(string code, CancellationToken cancellationToken);
}
