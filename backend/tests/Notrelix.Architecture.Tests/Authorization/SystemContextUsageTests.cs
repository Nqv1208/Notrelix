namespace Notrelix.Architecture.Tests;

public class SystemContextUsageTests
{
    private static string GetSourcePath()
    {
        var current = AppContext.BaseDirectory;
        while (current != null && !File.Exists(Path.Combine(current, "backend.slnx")))
        {
            current = Path.GetDirectoryName(current);
        }
        if (current == null)
            throw new DirectoryNotFoundException("Could not find backend.slnx root.");
        return Path.Combine(current, "src");
    }

    /// <summary>
    /// Files that are intentionally allowed to use IgnoreQueryFilters().
    /// Seed/cleanup code, tenant access resolver, and restore operations.
    /// </summary>
    private static readonly HashSet<string> IgnoreQueryFiltersAllowlist =
    [
        "ApplicationDbContextInitialiser.cs",
        "WorkspaceAccessResolver.cs",
        "RestoreWorkspace.cs",
        "GetDeletedWorkspaces.cs",
        "RestoreSpace.cs",
        "GetDeletedSpaces.cs",
        "GetDeletedTeams.cs",
        "RestoreTeam.cs",
        "RestoreBoard.cs",
        "StaleFieldGuard.cs",
        "GetBoardItem.cs",
        "ListDeletedBoards.cs",
        "DeleteBoard.cs",
        "ListDeletedBoardFields.cs",
        "RestoreBoardField.cs",
        "AutomationActivityFactsAdapter.cs",
        "RestoreBoardItem.cs",
        "ListBoardItemTrash.cs",
        "RestoreBoardView.cs",
        "ChannelAccess.cs",
        "ListDeletedChannels.cs",
        "RestoreForm.cs",
        "RestoreApprovalRequest.cs",
        "RestoreSavedFilter.cs",
        "RevokeResourcePermissionCommand.cs",
        "ListCustomRolesQuery.cs",
        "WorkspaceMemberFacts.cs",
        "CustomRoleHolderFacts.cs",
        "UpdateCustomRoleCommand.cs",
        "ArchiveCustomRoleCommand.cs",
        "GetCustomRoleUsageQuery.cs",
        "RestorePageVersion.cs",
        "ProjectCollabDocument.cs",
        "PageSubtreeStore.cs",
        "CommentTombstoneReader.cs",
        "TenantBootstrapStore.cs",
        "ResourceLocator.cs",
        "PostgresPageAuthorizationFacts.cs",
        "BoardChildAuthorizationFactsAdapter.cs",
        "EmailTemplateMaterialization.cs",
        "EmailVerificationTokenIssuer.cs",
        "ActiveVerificationTokenLocker.cs",
        "WorkspaceOwnerUpdateLocker.cs",
        "PostgresAttachmentReaperStore.cs",
        "PostgresAvatarReaperStore.cs",
        "AvatarAudienceReadAdapter.cs",
        "IdentityBootstrapReadAdapter.cs",
        "GetUserWorkspaces.cs",
        "GetMyWorkspaces.cs",
        "GetAccountWorkspaces.cs",
        "CalendarWebhookBindingResolver.cs",
        "InvitationTokenScope.cs",
        "PublicFormScope.cs",
        "InviteeInvitations.cs",
        "PublicShareLinkFacts.cs",
        "WorkItemProjectionSourceService.cs",
    ];

    [Fact]
    public void IgnoreQueryFilters_ShouldOnlyAppearInAllowlistedFiles()
    {
        var srcPath = GetSourcePath();
        var violations = new List<string>();

        foreach (var file in Directory.GetFiles(srcPath, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") ||
                file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
                continue;

            var content = File.ReadAllText(file);
            if (!content.Contains(".IgnoreQueryFilters()"))
                continue;

            var fileName = Path.GetFileName(file);
            if (IgnoreQueryFiltersAllowlist.Contains(fileName))
                continue;

            violations.Add(fileName);
        }

        violations.Should().BeEmpty(
            $"IgnoreQueryFilters() must only appear in allowlisted files. " +
            $"Violations: {string.Join(", ", violations)}");
    }
}
