namespace Notrelix.Application.Features.Governance.ShareLinks;

/// <summary>
/// How a share-link request names the shared resource and which action authorizes it. Create and
/// disable use the same rule, so whoever may make a link on a resource may also turn it off. The action
/// is what both commands answer to <see cref="IRequirePermission.Action"/>.
/// </summary>
internal static class ShareLinkResources
{
    public const string WorkspaceOnlyMode = "WorkspaceOnly";
    public const string PublicMode = "Public";
    public const string PageKind = "documents.page";

    /// <summary>The longest a share link may live, in days: one fixed maximum for every workspace.</summary>
    public const int MaxExpiryDays = 90;

    public static bool IsPublic(string accessMode) => string.Equals(accessMode, PublicMode, StringComparison.OrdinalIgnoreCase);

    public static ResourceKind ParseKind(string value) =>
        global::Notrelix.Domain.SharedKernel.ResourceKind.TryCreate(value, out var kind)
            ? kind
            : throw new ArgumentException($"Invalid resource kind '{value}'. Expected a canonical kind such as 'work-management.board'.", nameof(value));

    public static PermissionAction ActionFor(ResourceKind kind) => kind.Value switch
    {
        "work-management.board" => PermissionAction.ShareBoardView,
        PageKind => PermissionAction.SharePage,
        _ => PermissionAction.ManageWorkspace
    };
}
