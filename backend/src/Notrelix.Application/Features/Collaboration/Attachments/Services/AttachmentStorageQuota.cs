using Notrelix.Application.Features.Billing.Public;
using Notrelix.Application.Features.Billing.Public.Storage;

namespace Notrelix.Application.Features.Collaboration.Attachments.Services;

/// <summary>
/// Refuses new file bytes the account's plan has no room for. Billing decides; this only names the refusal of a file. It is
/// asked by the streamed and the pre-signed upload, the only two places that add a stored file, and by nothing that reads or
/// deletes one.
/// </summary>
internal static class AttachmentStorageQuota
{
    public const string ErrorCode = "attachment.storage_limit_reached";

    /// <summary>Refuses early, before any byte is stored, when the file cannot fit. The commit point asks again.</summary>
    public static async Task RequireRoomAsync(
        IBillingStorageGate gate, Guid accountId, Guid workspaceId, long bytes, CancellationToken cancellationToken) =>
        Ensure(await gate.PreviewAsync(accountId, workspaceId, bytes, cancellationToken));

    /// <summary>The check that counts, at the commit point, on the bytes that were really stored.</summary>
    public static async Task TakeAsync(
        IBillingStorageGate gate, Guid accountId, Guid workspaceId, long bytes, CancellationToken cancellationToken) =>
        Ensure(await gate.ReserveAsync(accountId, workspaceId, bytes, cancellationToken));

    private static void Ensure(BillingDecision decision)
    {
        if (decision.Refusal is not { } refusal)
            return;

        // No numbers: whoever uploads may not be allowed to read the account's plan.
        throw new UnprocessableException(
            refusal == BillingRefusal.NotIncluded
                ? "This account's plan does not include file storage. Nothing was added. An account owner can upgrade the plan."
                : "There is not enough storage left in this account's plan for this file. Nothing was added and the files you have stay as they are. An account owner can upgrade the plan.",
            ErrorCode)
        {
            Extensions = BillingRefusalReasons.Details(refusal),
        };
    }
}
