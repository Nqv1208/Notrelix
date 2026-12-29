using Notrelix.Domain.Common;
using Notrelix.Infrastructure.Data.Concurrency;

namespace Notrelix.Architecture.Tests.Pipeline;

/// <summary>
/// IA-TST-EV-ARCH — executable specification of the fail-closed
/// expected-version contract (ADR-006 and
/// <c>backend/docs/architecture/application-model.md</c>).
///
/// A concrete versioned request that is absent from <see cref="ExpectedVersionTargetMap"/>
/// fails this test in CI before it can silently skip concurrency enforcement at runtime.
/// </summary>
public static class ExpectedVersionInventory
{
    /// <summary>The declared ResourceRef.Kind each versioned request must carry.</summary>
    public static readonly IReadOnlyDictionary<string, string> RequestKindBySimpleName =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ApproveApprovalRequestCommand"] = "work-management.approval-request",
            ["CancelApprovalRequestCommand"] = "work-management.approval-request",
            ["DeleteApprovalRequestCommand"] = "work-management.approval-request",
            ["RejectApprovalRequestCommand"] = "work-management.approval-request",
            ["UpdateBoardCommand"] = "work-management.board",
            ["MoveBoardToSpaceCommand"] = "work-management.board",
            ["MovePageToSpaceCommand"] = "documents.page",
            ["UpdatePageCommand"] = "documents.page",
            ["MovePageCommand"] = "documents.page",
            ["UpdatePageTemplateCommand"] = "documents.page-template",
            ["ArchivePageTemplateCommand"] = "documents.page-template",
            ["DeletePageTemplateCommand"] = "documents.page-template",
            ["UpdateBoardFieldCommand"] = "work-management.board-field",
            ["DeleteBoardGroupCommand"] = "work-management.board-group",
            ["UpdateCommentCommand"] = "collaboration.comment",
            ["DeleteCommentCommand"] = "collaboration.comment",
            ["ResolveCommentCommand"] = "collaboration.comment",
            ["ReopenCommentCommand"] = "collaboration.comment",
            ["UpdateChannelCommand"] = "chat.channel",
            ["ArchiveChannelCommand"] = "chat.channel",
            ["DeleteChannelCommand"] = "chat.channel",
            ["RestoreChannelCommand"] = "chat.channel",
            ["UpdateChannelGroupCommand"] = "chat.channel-group",
            ["AnswerCallCommand"] = "chat.call",
            ["DeclineCallCommand"] = "chat.call",
            ["CancelCallCommand"] = "chat.call",
            ["EndCallCommand"] = "chat.call",
            ["JoinCallCommand"] = "chat.call",
            ["LeaveCallCommand"] = "chat.call",
            ["UpdateCallMediaStateCommand"] = "chat.call",
            ["EditMessageCommand"] = "chat.message",
            ["DeleteMessageCommand"] = "chat.message",
            ["ModerateDeleteMessageCommand"] = "chat.message",
            ["SetChannelPermissionsCommand"] = "chat.channel",
            ["ClearChannelPermissionsCommand"] = "chat.channel",
            ["LinkChannelCommand"] = "chat.channel",
            ["UnlinkChannelCommand"] = "chat.channel",
            ["SetRetentionPolicyCommand"] = "chat.retention",
            ["DeleteChannelGroupCommand"] = "chat.channel-group",
            ["UpdateBoardItemCommand"] = "work-management.board-item",
            ["ArchiveBoardItemCommand"] = "work-management.board-item",
            ["MoveBoardItemCommand"] = "work-management.board-item",
            ["MoveChildItemCommand"] = "work-management.board-item",
            ["UpdateBoardItemFieldValueCommand"] = "work-management.board-item",
            ["UpdateBoardItemFieldValuesCommand"] = "work-management.board-item",
            ["ClearFieldValueCommand"] = "work-management.board-item",
            ["MoveBoardFieldCommand"] = "work-management.board-field",
            ["AddFieldOptionCommand"] = "work-management.board-field",
            ["MoveFieldOptionCommand"] = "work-management.board-field",
            ["UpdateFieldOptionCommand"] = "work-management.board-field",
            ["RemoveFieldOptionCommand"] = "work-management.board-field",
            ["UpdateBoardGroupCommand"] = "work-management.board-group",
            ["MoveBoardGroupCommand"] = "work-management.board-group",
            ["UpdateChecklistCommand"] = "work-management.checklist",
            ["MoveChecklistCommand"] = "work-management.checklist",
            ["CreateChecklistItemCommand"] = "work-management.checklist",
            ["MoveChecklistItemCommand"] = "work-management.checklist-item",
            ["UpdateChecklistItemCommand"] = "work-management.checklist-item",
            ["ToggleChecklistItemCommand"] = "work-management.checklist-item",
            ["DeleteChecklistItemCommand"] = "work-management.checklist-item",
            ["CloseFormCommand"] = "work-management.form",
            ["DeleteFormCommand"] = "work-management.form",
            ["PublishFormCommand"] = "work-management.form",
            ["UpdateFormDetailsCommand"] = "work-management.form",
            ["DeleteSavedFilterCommand"] = "work-management.saved-filter",
            ["RenameSavedFilterCommand"] = "work-management.saved-filter",
            ["UpdateSavedFilterFiltersCommand"] = "work-management.saved-filter",
            ["UpdateSavedFilterGroupCommand"] = "work-management.saved-filter",
            ["UpdateSavedFilterSortsCommand"] = "work-management.saved-filter",
            ["UpdateSavedFilterVisibilityCommand"] = "work-management.saved-filter",
            ["ArchiveWorkspaceCommand"] = "workspaces.workspace",
            ["DeleteWorkspaceCommand"] = "workspaces.workspace",
            ["RestoreWorkspaceCommand"] = "workspaces.workspace",
            ["TransferOwnershipCommand"] = "workspaces.workspace",
            ["UnarchiveWorkspaceCommand"] = "workspaces.workspace",
            ["UpdateWorkspaceProfileCommand"] = "workspaces.workspace",
            ["ChangeWorkspaceSlugCommand"] = "workspaces.workspace",
            ["UpdateWorkspaceSettingsCommand"] = "workspaces.workspace",
            ["UpdateApiTokenPolicyCommand"] = "workspaces.workspace",
            ["RegenerateWebhookSecretCommand"] = "integrations.connection",
            ["ChangeConnectionAddressCommand"] = "integrations.connection",
            ["MoveSpaceCommand"] = "workspaces.space",
            ["AddSpaceMemberCommand"] = "workspaces.space",
            ["RemoveSpaceMemberCommand"] = "workspaces.space",
            ["ChangeSpaceMemberRoleCommand"] = "workspaces.space",
            ["RenameTeamCommand"] = "workspaces.team",
            ["UpdateTeamDescriptionCommand"] = "workspaces.team",
            ["ArchiveTeamCommand"] = "workspaces.team",
            ["UnarchiveTeamCommand"] = "workspaces.team",
            ["DeleteTeamCommand"] = "workspaces.team",
            ["AddTeamMemberCommand"] = "workspaces.team",
            ["RemoveTeamMemberCommand"] = "workspaces.team",
            ["ChangeTeamMemberRoleCommand"] = "workspaces.team",
            ["UpdateMemberJobTitleCommand"] = "workspaces.workspace-member",
            ["UpdateMyJobTitleCommand"] = "workspaces.workspace-member",
            ["AddFormQuestionCommand"] = "work-management.form",
            ["ArchiveBoardCommand"] = "work-management.board",
            ["ArchiveBoardGroupCommand"] = "work-management.board-group",
            ["ArchiveBoardViewCommand"] = "work-management.board-view",
            ["AssignBoardItemMemberCommand"] = "work-management.board-item",
            ["CompleteBoardItemCommand"] = "work-management.board-item",
            ["DeleteBoardCommand"] = "work-management.board",
            ["DeleteBoardFieldCommand"] = "work-management.board-field",
            ["DeleteBoardItemCommand"] = "work-management.board-item",
            ["DeleteBoardViewCommand"] = "work-management.board-view",
            ["DeleteChecklistCommand"] = "work-management.checklist",
            ["DeleteLabelCommand"] = "work-management.label",
            ["MoveBoardItemToBoardCommand"] = "work-management.board-item",
            ["RemoveBoardMemberCommand"] = "work-management.board",
            ["RemoveFormQuestionCommand"] = "work-management.form",
            ["RenameBoardViewCommand"] = "work-management.board-view",
            ["ReopenBoardItemCommand"] = "work-management.board-item",
            ["RestoreBoardCommand"] = "work-management.board",
            ["RestoreBoardViewCommand"] = "work-management.board-view",
            ["SetBoardItemCoverCommand"] = "work-management.board-item",
            ["SetBoardItemDueDateCommand"] = "work-management.board-item",
            ["SetBoardItemReminderCommand"] = "work-management.board-item",
            ["SetBoardItemRepeatCommand"] = "work-management.board-item",
            ["SetBoardViewVisibilityCommand"] = "work-management.board-view",
            ["SetChecklistItemAssigneeCommand"] = "work-management.checklist-item",
            ["SetChecklistItemDueCommand"] = "work-management.checklist-item",
            ["SetDefaultViewCommand"] = "work-management.board-view",
            ["UnarchiveBoardCommand"] = "work-management.board",
            ["UnarchiveBoardGroupCommand"] = "work-management.board-group",
            ["UnarchiveBoardItemCommand"] = "work-management.board-item",
            ["UnarchiveBoardViewCommand"] = "work-management.board-view",
            ["UnassignBoardItemMemberCommand"] = "work-management.board-item",
            ["UpdateBoardItemStatusCommand"] = "work-management.board-item",
            ["UpdateBoardMemberRoleCommand"] = "work-management.board",
            ["UpdateBoardViewConfigCommand"] = "work-management.board-view",
            ["UpdateBoardVisibilityCommand"] = "work-management.board",
            ["UpdateFormQuestionCommand"] = "work-management.form",
            ["UpdateLabelCommand"] = "work-management.label",
            ["RenameSpaceCommand"] = "workspaces.space",
            ["UpdateSpaceDescriptionCommand"] = "workspaces.space",
            ["ChangeSpaceTypeCommand"] = "workspaces.space",
            ["ChangeSpaceVisibilityCommand"] = "workspaces.space",
            ["ArchiveSpaceCommand"] = "workspaces.space",
            ["UnarchiveSpaceCommand"] = "workspaces.space",
            ["DeleteSpaceCommand"] = "workspaces.space",
            ["SuspendMemberCommand"] = "workspaces.workspace-member",
            ["ActivateMemberCommand"] = "workspaces.workspace-member",
            ["RemoveMemberCommand"] = "workspaces.workspace-member",
            ["UpdateMemberRoleCommand"] = "workspaces.workspace-member",
            ["ChangeInvitationRoleCommand"] = "workspaces.workspace-invitation",
            ["RenameAccountCommand"] = "accounts.account",
            ["SetAccountLegalNameCommand"] = "accounts.account",
            ["CloseAccountCommand"] = "accounts.account",
            ["ReopenAccountCommand"] = "accounts.account",
            ["SetAccountDefaultRegionCommand"] = "accounts.account",
            ["RenameDashboardCommand"] = "analytics.dashboard",
            ["ArchiveDashboardCommand"] = "analytics.dashboard",
            ["RestoreDashboardCommand"] = "analytics.dashboard",
            ["DeleteDashboardCommand"] = "analytics.dashboard",
            ["MoveDashboardWidgetCommand"] = "analytics.dashboard",
            ["RemoveDashboardWidgetCommand"] = "analytics.dashboard",
            ["AddDashboardWidgetCommand"] = "analytics.dashboard",
            ["ChangeDashboardVisibilityCommand"] = "analytics.dashboard",
        };

    public static IReadOnlyCollection<Type> DiscoverConcreteVersionedRequests() =>
        typeof(IExpectedVersionRequest).Assembly.GetTypes()
            .Where(type => type is { IsAbstract: false, IsInterface: false }
                && typeof(IExpectedVersionRequest).IsAssignableFrom(type))
            .ToArray();
}

public sealed class ExpectedVersionArchitectureTests
{
    [Fact]
    public void No_ConcurrencyBehavior_Exists_InApplicationAssembly()
    {
        var offenders = typeof(IExpectedVersionRequest).Assembly.GetTypes()
            .Where(type => type.Name.Contains("ConcurrencyBehavior", StringComparison.Ordinal))
            .Select(type => type.FullName)
            .ToArray();

        offenders.Should().BeEmpty(
            "concurrency is persistence-level optimistic concurrency inside the data session, never a pipeline behavior");
    }

    [Fact]
    public void EveryConcreteVersionedRequest_IsAWriteRequest()
    {
        var offenders = ExpectedVersionInventory.DiscoverConcreteVersionedRequests()
            .Where(type => !typeof(IWriteRequest).IsAssignableFrom(type))
            .Select(type => type.Name)
            .ToArray();

        offenders.Should().BeEmpty("expected-version guards only make sense on transactional write requests");
    }

    [Fact]
    public void EveryConcreteVersionedRequest_HasExactlyOneTargetMapEntry()
    {
        var discovered = ExpectedVersionInventory.DiscoverConcreteVersionedRequests();
        var mapped = ExpectedVersionTargetMap.Default.Entries;

        var missing = discovered
            .Where(type => mapped.All(entry => entry.Key != type))
            .Select(type => type.FullName)
            .ToArray();
        var stale = mapped
            .Where(entry => !discovered.Contains(entry.Key))
            .Select(entry => entry.Key.FullName)
            .ToArray();

        missing.Should().BeEmpty(
            "every concrete IExpectedVersionRequest must be registered in ExpectedVersionTargetMap — " +
            "an unmapped request fails closed at binding time and blocks CI here");
        stale.Should().BeEmpty("target-map entries must reference live versioned requests only");
    }

    [Fact]
    public void EveryMappedEntry_DeclaresTheDocumentedResourceKind()
    {
        var offenders = ExpectedVersionTargetMap.Default.Entries
            .Where(entry => ExpectedVersionInventory.RequestKindBySimpleName.TryGetValue(
                    entry.Key.Name, out var expectedKind)
                && !string.Equals(entry.Value.ExpectedResourceKind, expectedKind, StringComparison.Ordinal))
            .Select(entry => $"{entry.Key.Name}: map='{entry.Value.ExpectedResourceKind}' inventory='{ExpectedVersionInventory.RequestKindBySimpleName[entry.Key.Name]}'")
            .ToArray();

        offenders.Should().BeEmpty("the resource kind is an independent validation dimension at binding time");
    }

    [Fact]
    public void EveryMappedTarget_DerivesFromAggregateRoot()
    {
        var offenders = ExpectedVersionTargetMap.Default.Entries
            .Where(entry => !typeof(AggregateRoot).IsAssignableFrom(entry.Value.AggregateType))
            .Select(entry => $"{entry.Key.Name} -> {entry.Value.AggregateType.Name}")
            .ToArray();

        offenders.Should().BeEmpty(
            "expected-version binding tracks aggregate roots with a configured concurrency version token");
    }

    [Fact]
    public void VersionedRequestCount_MatchesDocumentedInventory()
    {
        var discovered = ExpectedVersionInventory.DiscoverConcreteVersionedRequests();

        discovered.Should().HaveCount(ExpectedVersionInventory.RequestKindBySimpleName.Count,
            "a new versioned request requires an inventory row AND a target-map entry; " +
            "update both together with the expected-version contract in backend/docs/architecture/application-model.md");
    }
}
