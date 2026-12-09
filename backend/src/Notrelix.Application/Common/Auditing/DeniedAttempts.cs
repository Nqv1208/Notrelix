
namespace Notrelix.Application.Common.Auditing;

/// <summary>
/// A refused attempt at a governed action by a person who is an active member of the workspace (the pipeline answers
/// a non-member with NotFound before any permission check, so a non-member never reaches this record).
/// Carries identifiers and the decision code only: never the request body, a token or a secret.
/// </summary>
public sealed record DeniedAttempt(
    Guid AccountId,
    Guid WorkspaceId,
    Guid ActorUserId,
    string Action,
    ResourceRef? Resource,
    string? DecisionCode)
{
    /// <summary>The audit action name of a denial row; its outcome column carries "Denied".</summary>
    public const string AuditActionName = "AccessDenied";
}

/// <summary>
/// Writes the durable row for a denied attempt. Called from the access pipeline at the moment it refuses, in a transaction
/// of its own, because the refused command's transaction is rolled back. Implementations never throw: the original
/// refusal is what the caller receives, whatever happens to the audit write.
/// </summary>
public interface IDeniedAttemptRecorder
{
    Task RecordAsync(DeniedAttempt attempt, CancellationToken cancellationToken);
}

/// <summary>
/// The governed set of denied attempts (Lead decision L4): permission management, share-link management, API-token
/// actions, audit reads and role changes. Ordinary denials are not recorded. Declared here, once, so a new sensitive
/// action is added in one place and reviewed with its audit consequence.
/// </summary>
internal static class DeniedAttemptPolicy
{
    public static bool IsGoverned(PermissionAction action) => action is
        PermissionAction.ManageApiTokens
        or PermissionAction.ManageBoardPermission
        or PermissionAction.ManagePagePermission
        or PermissionAction.SharePage
        or PermissionAction.ShareBoardView
        or PermissionAction.ChangeMemberRole
        or PermissionAction.ReadAudit;
}
