namespace Notrelix.Application.Features.Workspaces.Audit;

/// <summary>
/// The workspace audit rows of membership, role and lifecycle changes. Each row is added to the unit of work of the change
/// it describes, so it commits with that change or not at all. A caller records only after the aggregate has actually
/// changed: a refused command or a no-op writes no row. The facts are ids, role and status names; a row never carries a
/// token, a secret or an address.
/// </summary>
public static class WorkspaceChangeAudit
{
    public const string WorkspaceKind = "workspaces.workspace";
    public const string SpaceKind = "workspaces.space";
    public const string TeamKind = "workspaces.team";

    public const string MemberRoleChanged = "WorkspaceMemberRoleChanged";
    public const string MemberAdded = "WorkspaceMemberAdded";
    public const string MemberRemoved = "WorkspaceMemberRemoved";
    public const string MemberSuspended = "WorkspaceMemberSuspended";
    public const string MemberActivated = "WorkspaceMemberActivated";
    public const string MemberLeft = "WorkspaceMemberLeft";
    public const string InvitationRoleChanged = "WorkspaceInvitationRoleChanged";
    public const string InvitationCreated = "WorkspaceInvitationCreated";
    public const string InvitationCancelled = "WorkspaceInvitationCancelled";
    public const string InvitationAccepted = "WorkspaceInvitationAccepted";
    public const string OwnershipTransferred = "WorkspaceOwnershipTransferred";
    public const string SpaceMemberRoleChanged = "SpaceMemberRoleChanged";
    public const string SpaceMemberAdded = "SpaceMemberAdded";
    public const string SpaceMemberRemoved = "SpaceMemberRemoved";
    public const string TeamMemberRoleChanged = "TeamMemberRoleChanged";
    public const string TeamMemberAdded = "TeamMemberAdded";
    public const string TeamMemberRemoved = "TeamMemberRemoved";
    public const string WorkspaceCreated = "WorkspaceCreated";
    public const string WorkspaceArchived = "WorkspaceArchived";
    public const string WorkspaceUnarchived = "WorkspaceUnarchived";
    public const string WorkspaceSlugChanged = "WorkspaceSlugChanged";
    public const string WorkspaceApiTokenPolicyChanged = "WorkspaceApiTokenPolicyChanged";

    public static Task RecordAsync(
        IAuditService audit,
        Guid workspaceId,
        Guid actorId,
        string action,
        ResourceRef target,
        string? subjectType,
        Guid? subjectId,
        object? before,
        object? after,
        CancellationToken cancellationToken,
        AuditSeverity severity = AuditSeverity.Info)
    {
        return audit.RecordAsync(
            workspaceId,
            actorId,
            action,
            target,
            AuditMetadata.Create(),
            severity,
            cancellationToken: cancellationToken,
            change: new AuditChange(subjectType, subjectId, before, after));
    }

    public static ResourceRef WorkspaceTarget(Guid workspaceId) =>
        ResourceRef.Create(ResourceKind.Create(WorkspaceKind), workspaceId, workspaceId);
}
