namespace Notrelix.Application.Features.Identity.OAuth.Native;

/// <summary>
/// A native sign-in the app started and the person has not yet confirmed in the system browser. Held server-side only;
/// <see cref="ConfirmHash"/> and <see cref="BindingHash"/> are SHA-256 of the two values only the browser that showed the
/// confirmation page holds (a form field and a cookie).
/// </summary>
public sealed record NativeFlow(
    string Kind,
    string CodeChallenge,
    string Provider,
    string? Email,
    bool Rendered = false,
    string? ConfirmHash = null,
    string? BindingHash = null);

public interface INativeFlowStore
{
    /// <summary>Keeps the flow under a random id (256 bits, only its hash is a key) and returns the id.</summary>
    Task<string> CreateAsync(NativeFlow flow, CancellationToken cancellationToken);

    /// <summary>
    /// Atomically turns an unshown flow into a shown one with the browser's proofs. A flow that is unknown, expired or already
    /// shown gives null: a flow is shown once, so a copied link cannot take it over.
    /// </summary>
    Task<NativeFlow?> ShowAsync(string flowId, string confirmHash, string bindingHash, CancellationToken cancellationToken);

    /// <summary>One atomic read-and-remove: whatever the person or anyone else does next, the flow is used up.</summary>
    Task<NativeFlow?> ConsumeAsync(string flowId, CancellationToken cancellationToken);
}
