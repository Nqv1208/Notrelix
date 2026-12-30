namespace Notrelix.Application.Common.Security;

public sealed record AccessFacts(
    bool UserExists,
    bool EmailVerified,
    bool AccountExists,
    string? AccountMemberRole,
    bool WorkspaceExists,
    string? WorkspaceMemberRole,
    bool ResourceExists,
    string? ResourceAudience,
    string? ResourceMemberRole,
    bool HasExplicitResourcePermission,
    IReadOnlyList<AccessPermissionRule> PermissionRules,
    bool SubscriptionRequirementSatisfied,
    bool FeatureEnabled,
    int? ActiveResourcePermissionRank,
    int? TargetPermissionRank)
{
    /// <summary>
    /// The Workspaces Space the evaluated resource is (or, for a Space resource,
    /// is) placed in; null when the resource is not placed in a Space (ADR-009).
    /// </summary>
    public Guid? ResourceSpaceId { get; init; }

    /// <summary>The target Space exists in the request Workspace and is not deleted.</summary>
    public bool SpaceExists { get; init; }

    /// <summary>
    /// The principal's effective Space role on the target Space from User and
    /// active Team entries on the Space or an ancestor (Admin | Member | Viewer),
    /// or null. Private descendants stop Member/Viewer inheritance; Admin passes.
    /// </summary>
    public string? SpaceRole { get; init; }

    /// <summary>No Private Space lies on the path from the Workspace root to the target Space.</summary>
    public bool SpaceIsOpen { get; init; }

    /// <summary>
    /// For a Board child resource (Item, Group, Field, View, Label, Checklist,
    /// Checklist item), the Board it is decided on (GOV-033): the resource,
    /// audience, membership, grant and Space facts above are then the Board's.
    /// Null for any other resource.
    /// </summary>
    public Guid? ParentBoardId { get; init; }

    /// <summary>
    /// The resource is of a Board child kind, whether or not its Board could be
    /// resolved; a Board child without <see cref="ParentBoardId"/> is NotFound.
    /// </summary>
    public bool IsBoardChild { get; init; }

    /// <summary>
    /// The board membership role of the request's target user on the Board the
    /// request is decided on (see <see cref="IRequirePermissionTarget"/>), or null.
    /// </summary>
    public string? TargetBoardMemberRole { get; init; }

    /// <summary>
    /// The Board the request is decided on (the Board itself, or the parent Board of a
    /// Board child) is archived. An archived Board stays reachable (<see cref="ResourceExists"/>);
    /// the policy refuses writes on it once the normal decision is Allow.
    /// </summary>
    public bool BoardArchived { get; init; }

    /// <summary>
    /// The Board is deleted and the request is one that may reach a deleted Board (restore, delete).
    /// A caller who then lacks the manager level gets the identical NotFound, so a deleted Board
    /// is never told apart from one that does not exist.
    /// </summary>
    public bool BoardDeleted { get; init; }

    /// <summary>
    /// The resource is an Item, or belongs to one, whose Group is archived: the Item stays
    /// readable and read-only.
    /// </summary>
    public bool ChildInArchivedGroup { get; init; }

    /// <summary>
    /// The resource is one person's own (a Private view or saved filter) and that person is not the
    /// caller. It is invisible to the caller, whatever their level: every action is the identical NotFound.
    /// </summary>
    public bool PrivateToAnotherPerson { get; init; }

    /// <summary>
    /// The active custom role the person holds in the request's workspace (never for an Owner), or null.
    /// It replaces the built-in workspace role for the decision (owner decision 2026-10-31).
    /// </summary>
    public AccessCustomRole? CustomRole { get; init; }

    /// <summary>
    /// The billing actions a custom role delegates to this person in the Workspace, whatever their built-in role: a workspace
    /// Owner keeps the Owner role (<see cref="CustomRole"/> stays null) and can still be given these.
    /// </summary>
    public IReadOnlyList<string> DelegatedBilling { get; init; } = [];

    /// <summary>
    /// The request's account is Suspended or Closed (set by the platform operator). Reads stay open; the policy
    /// refuses every write once the normal decision is Allow, so a caller without access still gets NotFound.
    /// </summary>
    public bool AccountSuspended { get; init; }

    /// <summary>
    /// The request's account is Closed and its closure is still inside the reopen window. Only the reopen request
    /// (<see cref="Notrelix.Application.Features.Accounts.Public.Status.IAccountReopenRequest"/>) reads it.
    /// </summary>
    public bool AccountReopenable { get; init; }

    /// <summary>
    /// The request's Workspace is Archived (and not deleted). Reads stay open; the policy refuses every write once the
    /// normal decision is Allow, except the workspace lifecycle requests (<see cref="IWorkspaceLifecycleRequest"/>).
    /// </summary>
    public bool WorkspaceArchived { get; init; }

    /// <summary>
    /// The workspace setting <c>AllowGuestInvites</c> is on. Fails closed: false when the workspace row cannot be read
    /// (and for facts built without it), so an <see cref="Notrelix.Application.Features.Workspaces.Public.Invitations.IGuestInvitationRequest"/>
    /// is refused rather than waved through.
    /// </summary>
    public bool GuestInvitesAllowed { get; init; }
}

/// <summary>A custom role as access facts: its fixed built-in base and the actions it adds and removes.</summary>
public sealed record AccessCustomRole(
    Guid RoleId,
    string Base,
    IReadOnlySet<string> Added,
    IReadOnlySet<string> Removed);

public sealed record AccessPermissionRule(int Priority, string Effect);
