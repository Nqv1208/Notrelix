using Notrelix.Application.Features.Chat.Calls.Commands.AnswerCall;
using Notrelix.Application.Features.Chat.Calls.Commands.DeclineCall;
using Notrelix.Application.Features.Chat.Calls.Commands.CancelCall;
using Notrelix.Application.Features.Chat.Calls.Commands.EndCall;
using Notrelix.Application.Features.Chat.Calls.Commands.JoinCall;
using Notrelix.Application.Features.Chat.Calls.Commands.LeaveCall;
using Notrelix.Application.Features.Chat.Calls.Commands.UpdateCallMediaState;
using Notrelix.Application.Features.Chat.Channels.Commands.ArchiveChannel;
using Notrelix.Application.Features.Chat.Channels.Commands.DeleteChannel;
using Notrelix.Application.Features.Chat.Channels.Commands.RestoreChannel;
using Notrelix.Application.Features.Chat.Channels.Commands.LinkChannel;
using Notrelix.Application.Features.Chat.Channels.Commands.UnlinkChannel;
using Notrelix.Application.Features.Chat.Channels.Commands.UpdateChannel;
using Notrelix.Application.Features.Chat.ChannelGroups.Commands.DeleteChannelGroup;
using Notrelix.Application.Features.Chat.ChannelGroups.Commands.UpdateChannelGroup;
using Notrelix.Application.Features.Chat.Messages.Commands.DeleteMessage;
using Notrelix.Application.Features.Chat.Messages.Commands.EditMessage;
using Notrelix.Application.Features.Chat.Messages.Commands.ModerateDeleteMessage;
using Notrelix.Application.Features.Chat.Permissions.Commands.ClearChannelPermissions;
using Notrelix.Application.Features.Chat.Permissions.Commands.SetChannelPermissions;
using Notrelix.Application.Features.Chat.Retention.Commands.SetRetentionPolicy;
using Notrelix.Application.Features.Accounts.Accounts.Commands.RenameAccount;
using Notrelix.Application.Features.Accounts.Accounts.Commands.SetAccountLegalName;
using Notrelix.Application.Features.Analytics.Dashboards.Commands.AddDashboardWidget;
using Notrelix.Application.Features.Accounts.Admin;
using Notrelix.Application.Features.Analytics.Dashboards.Commands.ArchiveDashboard;
using Notrelix.Application.Features.Analytics.Dashboards.Commands.ChangeDashboardVisibility;
using Notrelix.Application.Features.Analytics.Dashboards.Commands.DeleteDashboard;
using Notrelix.Application.Features.Analytics.Dashboards.Commands.MoveDashboardWidget;
using Notrelix.Application.Features.Analytics.Dashboards.Commands.RemoveDashboardWidget;
using Notrelix.Application.Features.Analytics.Dashboards.Commands.RestoreDashboard;
using Notrelix.Application.Features.Analytics.Dashboards.Commands.RenameDashboard;
using Notrelix.Domain.Analytics.Dashboards;
using Notrelix.Application.Features.Collaboration.Comments.Commands.DeleteComment;
using Notrelix.Application.Features.Collaboration.Comments.Commands.ReopenComment;
using Notrelix.Application.Features.Collaboration.Comments.Commands.ResolveComment;
using Notrelix.Application.Features.Collaboration.Comments.Commands.UpdateComment;
using Notrelix.Domain.Accounts.Accounts;
using Notrelix.Domain.Collaboration.Comments;
using Notrelix.Application.Features.WorkManagement.BoardFields.Commands.AddFieldOption;
using Notrelix.Application.Features.WorkManagement.BoardFields.Commands.MoveBoardField;
using Notrelix.Application.Features.WorkManagement.BoardFields.Commands.MoveFieldOption;
using Notrelix.Application.Features.WorkManagement.BoardFields.Commands.RemoveFieldOption;
using Notrelix.Application.Features.WorkManagement.BoardFields.Commands.UpdateFieldOption;
using Notrelix.Application.Features.WorkManagement.BoardGroups.Commands.ArchiveBoardGroup;
using Notrelix.Application.Features.WorkManagement.BoardGroups.Commands.MoveBoardGroup;
using Notrelix.Application.Features.WorkManagement.BoardGroups.Commands.UnarchiveBoardGroup;
using Notrelix.Application.Features.WorkManagement.BoardGroups.Commands.UpdateBoardGroup;
using Notrelix.Application.Features.WorkManagement.BoardItems.Commands.ArchiveBoardItem;
using Notrelix.Application.Features.WorkManagement.BoardItems.Commands.ClearFieldValue;
using Notrelix.Application.Features.WorkManagement.BoardItems.Commands.MoveBoardItem;
using Notrelix.Application.Features.WorkManagement.BoardItems.Commands.MoveChildItem;
using Notrelix.Application.Features.WorkManagement.BoardItems.Commands.UpdateBoardItemFieldValue;
using Notrelix.Application.Features.WorkManagement.BoardItems.Commands.UpdateBoardItemFieldValues;
using Notrelix.Application.Features.WorkManagement.Checklists.Commands.CreateChecklistItem;
using Notrelix.Application.Features.WorkManagement.Checklists.Commands.DeleteChecklist;
using Notrelix.Application.Features.WorkManagement.Checklists.Commands.DeleteChecklistItem;
using Notrelix.Application.Features.WorkManagement.Checklists.Commands.MoveChecklist;
using Notrelix.Application.Features.WorkManagement.Checklists.Commands.MoveChecklistItem;
using Notrelix.Application.Features.WorkManagement.Checklists.Commands.ToggleChecklistItem;
using Notrelix.Application.Features.WorkManagement.BoardFields.Commands.DeleteBoardField;
using Notrelix.Application.Features.WorkManagement.Labels.Commands.DeleteLabel;
using Notrelix.Application.Features.WorkManagement.Labels.Commands.UpdateLabel;
using Notrelix.Domain.WorkManagement.Labels;
using Notrelix.Application.Features.WorkManagement.BoardItems.Commands.AssignBoardItemMember;
using Notrelix.Application.Features.WorkManagement.BoardItems.Commands.CompleteBoardItem;
using Notrelix.Application.Features.WorkManagement.BoardItems.Commands.DeleteBoardItem;
using Notrelix.Application.Features.WorkManagement.BoardItems.Commands.MoveBoardItemToBoard;
using Notrelix.Application.Features.WorkManagement.BoardItems.Commands.ReopenBoardItem;
using Notrelix.Application.Features.WorkManagement.BoardItems.Commands.SetBoardItemCover;
using Notrelix.Application.Features.WorkManagement.BoardItems.Commands.SetBoardItemDueDate;
using Notrelix.Application.Features.WorkManagement.BoardItems.Commands.UnarchiveBoardItem;
using Notrelix.Application.Features.WorkManagement.BoardItems.Commands.UnassignBoardItemMember;
using Notrelix.Application.Features.WorkManagement.BoardItems.Commands.UpdateBoardItemStatus;
using Notrelix.Application.Features.WorkManagement.BoardItems.Commands.SetBoardItemReminder;
using Notrelix.Application.Features.WorkManagement.BoardItems.Commands.SetBoardItemRepeat;
using Notrelix.Application.Features.WorkManagement.Checklists.Commands.SetChecklistItemAssignee;
using Notrelix.Application.Features.WorkManagement.Checklists.Commands.SetChecklistItemDue;
using Notrelix.Application.Features.WorkManagement.Checklists.Commands.UpdateChecklist;
using Notrelix.Application.Features.WorkManagement.Checklists.Commands.UpdateChecklistItem;
using Notrelix.Domain.WorkManagement.Checklists;
using Notrelix.Domain.WorkManagement.Checklists.Events;
using Notrelix.Domain.WorkManagement.Approvals;
using Notrelix.Domain.WorkManagement.Boards;
using Notrelix.Domain.WorkManagement.BoardGroups;
using Notrelix.Application.Features.WorkManagement.BoardViews.Commands.RenameBoardView;
using Notrelix.Application.Features.WorkManagement.BoardViews.Commands.UpdateBoardViewConfig;
using Notrelix.Application.Features.WorkManagement.BoardViews.Commands.SetBoardViewVisibility;
using Notrelix.Application.Features.WorkManagement.BoardViews.Commands.SetDefaultView;
using Notrelix.Application.Features.WorkManagement.BoardViews.Commands.DeleteBoardView;
using Notrelix.Application.Features.WorkManagement.BoardViews.Commands.ArchiveBoardView;
using Notrelix.Application.Features.WorkManagement.BoardViews.Commands.UnarchiveBoardView;
using Notrelix.Application.Features.WorkManagement.BoardViews.Commands.RestoreBoardView;
using Notrelix.Domain.WorkManagement.Views;
using Notrelix.Domain.WorkManagement.Fields;
using Notrelix.Domain.WorkManagement.Forms;
using Notrelix.Application.Features.WorkManagement.Approvals.Commands.ApproveApprovalRequest;
using Notrelix.Application.Features.WorkManagement.Approvals.Commands.CancelApprovalRequest;
using Notrelix.Application.Features.WorkManagement.Approvals.Commands.DeleteApprovalRequest;
using Notrelix.Application.Features.WorkManagement.Approvals.Commands.RejectApprovalRequest;
using Notrelix.Application.Features.WorkManagement.BoardFields.Commands.UpdateBoardField;
using Notrelix.Application.Features.WorkManagement.BoardGroups.Commands.DeleteBoardGroup;
using Notrelix.Application.Features.WorkManagement.BoardItems.Commands.UpdateBoardItem;
using Notrelix.Application.Features.WorkManagement.Boards.Commands.ArchiveBoard;
using Notrelix.Application.Features.WorkManagement.Boards.Commands.DeleteBoard;
using Notrelix.Application.Features.WorkManagement.Boards.Commands.RemoveBoardMember;
using Notrelix.Application.Features.WorkManagement.Boards.Commands.RestoreBoard;
using Notrelix.Application.Features.WorkManagement.Boards.Commands.UnarchiveBoard;
using Notrelix.Application.Features.WorkManagement.Boards.Commands.UpdateBoard;
using Notrelix.Application.Features.WorkManagement.Boards.Commands.UpdateBoardMemberRole;
using Notrelix.Application.Features.WorkManagement.Boards.Commands.UpdateBoardVisibility;
using Notrelix.Application.Features.WorkManagement.Forms.Commands.AddFormQuestion;
using Notrelix.Application.Features.WorkManagement.Forms.Commands.CloseForm;
using Notrelix.Application.Features.WorkManagement.Forms.Commands.DeleteForm;
using Notrelix.Application.Features.WorkManagement.Forms.Commands.PublishForm;
using Notrelix.Application.Features.WorkManagement.Forms.Commands.RemoveFormQuestion;
using Notrelix.Application.Features.WorkManagement.Forms.Commands.UpdateFormQuestion;
using Notrelix.Application.Features.WorkManagement.Forms.Commands.UpdateFormDetails;
using Notrelix.Application.Features.WorkManagement.Views.Commands.DeleteSavedFilter;
using Notrelix.Application.Features.WorkManagement.Views.Commands.RenameSavedFilter;
using Notrelix.Application.Features.WorkManagement.Views.Commands.UpdateSavedFilterFilters;
using Notrelix.Application.Features.WorkManagement.Views.Commands.UpdateSavedFilterGroup;
using Notrelix.Application.Features.WorkManagement.Views.Commands.UpdateSavedFilterSorts;
using Notrelix.Application.Features.WorkManagement.Views.Commands.UpdateSavedFilterVisibility;
using Notrelix.Domain.WorkManagement.Items;
using Notrelix.Domain.Workspaces.Workspaces;
using Notrelix.Application.Features.Integrations.Connections.Commands.ChangeConnectionAddress;
using Notrelix.Application.Features.Integrations.Connections.Commands.RegenerateWebhookSecret;
using Notrelix.Application.Features.Workspaces.Settings.Commands.UpdateApiTokenPolicy;
using Notrelix.Application.Features.Workspaces.Settings.Commands.UpdateWorkspaceSettings;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Application.Features.Workspaces.Workspaces.Commands.ArchiveWorkspace;
using Notrelix.Application.Features.Workspaces.Workspaces.Commands.ChangeWorkspaceSlug;
using Notrelix.Application.Features.Workspaces.Workspaces.Commands.DeleteWorkspace;
using Notrelix.Application.Features.Workspaces.Workspaces.Commands.RestoreWorkspace;
using Notrelix.Application.Features.Workspaces.Workspaces.Commands.TransferOwnership;
using Notrelix.Application.Features.Workspaces.Workspaces.Commands.UnarchiveWorkspace;
using Notrelix.Application.Features.Workspaces.Workspaces.Commands.UpdateWorkspaceProfile;
using Notrelix.Application.Features.Workspaces.Spaces.Commands.AddSpaceMember;
using Notrelix.Application.Features.Workspaces.Spaces.Commands.ArchiveSpace;
using Notrelix.Application.Features.Workspaces.Spaces.Commands.ChangeSpaceType;
using Notrelix.Application.Features.Workspaces.Spaces.Commands.DeleteSpace;
using Notrelix.Application.Features.Workspaces.Spaces.Commands.ChangeSpaceVisibility;
using Notrelix.Application.Features.Workspaces.Spaces.Commands.RenameSpace;
using Notrelix.Application.Features.Workspaces.Spaces.Commands.UnarchiveSpace;
using Notrelix.Application.Features.Workspaces.Spaces.Commands.UpdateSpaceDescription;
using Notrelix.Application.Features.WorkManagement.Boards.Commands.MoveBoardToSpace;
using Notrelix.Application.Features.Documents.Pages.Commands.MovePage;
using Notrelix.Application.Features.Documents.Pages.Commands.MovePageToSpace;
using Notrelix.Application.Features.Documents.Pages.Commands.UpdatePage;
using Notrelix.Application.Features.Documents.Templates.Commands.ArchivePageTemplate;
using Notrelix.Application.Features.Documents.Templates.Commands.DeletePageTemplate;
using Notrelix.Application.Features.Documents.Templates.Commands.UpdatePageTemplate;
using Notrelix.Domain.Documents.Pages;
using Notrelix.Domain.Documents.Templates;
using Notrelix.Application.Features.Workspaces.Spaces.Commands.ChangeSpaceMemberRole;
using Notrelix.Application.Features.Workspaces.Spaces.Commands.MoveSpace;
using Notrelix.Application.Features.Workspaces.Spaces.Commands.RemoveSpaceMember;
using Notrelix.Domain.Workspaces.Spaces;
using Notrelix.Application.Features.Workspaces.Teams.Commands.RenameTeam;
using Notrelix.Application.Features.Workspaces.Teams.Commands.UpdateTeamDescription;
using Notrelix.Application.Features.Workspaces.Teams.Commands.ArchiveTeam;
using Notrelix.Application.Features.Workspaces.Teams.Commands.UnarchiveTeam;
using Notrelix.Application.Features.Workspaces.Teams.Commands.DeleteTeam;
using Notrelix.Application.Features.Workspaces.Teams.Commands.AddTeamMember;
using Notrelix.Application.Features.Workspaces.Teams.Commands.RemoveTeamMember;
using Notrelix.Application.Features.Workspaces.Teams.Commands.ChangeTeamMemberRole;
using Notrelix.Domain.Workspaces.Teams;
using Notrelix.Domain.Workspaces.Invitations;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Application.Features.Workspaces.Members.Commands.UpdateMemberJobTitle;
using Notrelix.Application.Features.Workspaces.Invitations.Commands.ChangeInvitationRole;
using Notrelix.Application.Features.Workspaces.Members.Commands.ActivateMember;
using Notrelix.Application.Features.Workspaces.Members.Commands.RemoveMember;
using Notrelix.Application.Features.Workspaces.Members.Commands.SuspendMember;
using Notrelix.Application.Features.Workspaces.Members.Commands.UpdateMemberRole;
using Notrelix.Application.Features.Workspaces.Members.Commands.UpdateMyJobTitle;

namespace Notrelix.Infrastructure.Data.Concurrency;

/// <summary>
/// Sole bridge from a concrete <see cref="IExpectedVersionRequest"/> type to the
/// aggregate CLR type its expected-version constraint protects, plus the
/// resource kind the request must declare. Immutable after startup; no I/O.
/// A versioned request without an entry here fails closed at binding time and is
/// rejected by the executable completeness test in ExpectedVersionArchitectureTests.
/// </summary>
public sealed class ExpectedVersionTargetMap
{
    /// <param name="OwnsResource">
    /// For a child resource whose concurrency authority is its owning aggregate
    /// (SPEC WM-V3-DEC-007, e.g. a ChecklistItem protected by its Checklist): selects
    /// the tracked aggregate that owns the declared resource id. Null means the
    /// declared resource id is the aggregate id.
    /// </param>
    public sealed record TargetDefinition(string ExpectedResourceKind, Type AggregateType, Func<AggregateRoot, Guid, bool>? OwnsResource = null)
    {
        public bool Matches(AggregateRoot aggregate, Guid resourceId) =>
            OwnsResource?.Invoke(aggregate, resourceId) ?? aggregate.Id == resourceId;
    }

    private readonly IReadOnlyDictionary<Type, TargetDefinition> _targets;

    public static ExpectedVersionTargetMap Default { get; } = new(BuildDefault());

    public ExpectedVersionTargetMap(IReadOnlyDictionary<Type, TargetDefinition> targets)
    {
        foreach (var (requestType, definition) in targets)
        {
            if (!typeof(AggregateRoot).IsAssignableFrom(definition.AggregateType))
            {
                throw new InvalidOperationException(
                    $"ExpectedVersion target for {requestType.Name} must derive from AggregateRoot " +
                    $"(got {definition.AggregateType.FullName}).");
            }
        }

        _targets = new Dictionary<Type, TargetDefinition>(targets);
    }

    public TargetDefinition Resolve(Type requestType)
    {
        ArgumentNullException.ThrowIfNull(requestType);

        return _targets.TryGetValue(requestType, out var definition)
            ? definition
            : throw new InvalidOperationException(
                $"No expected-version target mapping is registered for {requestType.FullName}.");
    }

    public bool Contains(Type requestType) => _targets.ContainsKey(requestType);

    public IReadOnlyCollection<KeyValuePair<Type, TargetDefinition>> Entries => [.. _targets];

    private const string ApprovalRequestKind = "work-management.approval-request";
    private const string CommentKind = "collaboration.comment";
    private const string ChatChannelKind = "chat.channel";
    private const string ChatChannelGroupKind = "chat.channel-group";
    private const string ChatMessageKind = "chat.message";
    private const string ChatRetentionKind = "chat.retention";
    private const string ChatCallKind = "chat.call";
    private const string BoardKind = "work-management.board";
    private const string BoardFieldKind = "work-management.board-field";
    private const string LabelKind = "work-management.label";
    private const string BoardGroupKind = "work-management.board-group";
    private const string BoardViewKind = "work-management.board-view";
    private const string BoardItemKind = "work-management.board-item";
    private const string ChecklistKind = "work-management.checklist";
    private const string ChecklistItemKind = "work-management.checklist-item";

    // A method, not a static field: Default is initialized before later static fields.
    private static bool ChecklistOwnsItem(AggregateRoot aggregate, Guid itemId) =>
        aggregate is Checklist checklist && checklist.Items.Any(item => item.Id == itemId);

    /// <summary>Like <see cref="ChecklistOwnsItem"/>, and after the item was removed: the removal is recorded as an event.</summary>
    private static bool ChecklistOwnedOrRemovedItem(AggregateRoot aggregate, Guid itemId) =>
        ChecklistOwnsItem(aggregate, itemId)
        || (aggregate is Checklist checklist
            && checklist.DomainEvents.OfType<ChecklistItemRemovedDomainEvent>().Any(removed => removed.ItemId == itemId));
    private const string FormKind = "work-management.form";
    private const string SavedFilterKind = "work-management.saved-filter";
    private const string AccountKind = "accounts.account";
    private const string WorkspaceKind = "workspaces.workspace";
    private const string IntegrationConnectionKind = "integrations.connection";
    private const string SpaceKind = "workspaces.space";
    private const string TeamKind = "workspaces.team";
    private const string WorkspaceMemberKind = "workspaces.workspace-member";
    private const string WorkspaceInvitationKind = "workspaces.workspace-invitation";
    private const string DashboardKind = "analytics.dashboard";

    // The member write loads exactly one WorkspaceMember: another member is addressed by user id,
    // the caller's own by its Workspace id (the caller's user id is not part of the request).
    private static bool IsMemberOfUser(AggregateRoot aggregate, Guid userId) =>
        aggregate is WorkspaceMember member && member.UserId == userId;
    private static bool IsMemberOfWorkspace(AggregateRoot aggregate, Guid workspaceId) =>
        aggregate is WorkspaceMember member && member.WorkspaceId == workspaceId;

    private static Dictionary<Type, TargetDefinition> BuildDefault() => new(new Dictionary<Type, TargetDefinition>
    {
        // Work Management — approvals
        [typeof(ApproveApprovalRequestCommand)] = new(ApprovalRequestKind, typeof(ApprovalRequest)),
        [typeof(RejectApprovalRequestCommand)] = new(ApprovalRequestKind, typeof(ApprovalRequest)),
        [typeof(CancelApprovalRequestCommand)] = new(ApprovalRequestKind, typeof(ApprovalRequest)),
        [typeof(DeleteApprovalRequestCommand)] = new(ApprovalRequestKind, typeof(ApprovalRequest)),

        // Work Management — boards / fields / groups / items
        // (the P3 versioned-request manifest, SPEC WM-V3-DEC-007 / WM-V3-CONC-001)
        [typeof(UpdateBoardCommand)] = new(BoardKind, typeof(Board)),
        [typeof(MoveBoardToSpaceCommand)] = new(BoardKind, typeof(Board)),
        [typeof(ArchiveBoardCommand)] = new(BoardKind, typeof(Board)),
        [typeof(UnarchiveBoardCommand)] = new(BoardKind, typeof(Board)),
        [typeof(DeleteBoardCommand)] = new(BoardKind, typeof(Board)),
        [typeof(RestoreBoardCommand)] = new(BoardKind, typeof(Board)),
        [typeof(UpdateBoardMemberRoleCommand)] = new(BoardKind, typeof(Board)),
        [typeof(UpdateBoardVisibilityCommand)] = new(BoardKind, typeof(Board)),
        [typeof(RemoveBoardMemberCommand)] = new(BoardKind, typeof(Board)),
        [typeof(UpdateBoardFieldCommand)] = new(BoardFieldKind, typeof(BoardField)),
        [typeof(DeleteBoardFieldCommand)] = new(BoardFieldKind, typeof(BoardField)),
        [typeof(UpdateLabelCommand)] = new(LabelKind, typeof(Label)),
        [typeof(DeleteLabelCommand)] = new(LabelKind, typeof(Label)),
        [typeof(MoveBoardFieldCommand)] = new(BoardFieldKind, typeof(BoardField)),
        [typeof(AddFieldOptionCommand)] = new(BoardFieldKind, typeof(BoardField)),
        [typeof(MoveFieldOptionCommand)] = new(BoardFieldKind, typeof(BoardField)),
        [typeof(UpdateFieldOptionCommand)] = new(BoardFieldKind, typeof(BoardField)),
        [typeof(RemoveFieldOptionCommand)] = new(BoardFieldKind, typeof(BoardField)),
        [typeof(UpdateBoardGroupCommand)] = new(BoardGroupKind, typeof(BoardGroup)),
        [typeof(MoveBoardGroupCommand)] = new(BoardGroupKind, typeof(BoardGroup)),
        [typeof(DeleteBoardGroupCommand)] = new(BoardGroupKind, typeof(BoardGroup)),
        [typeof(ArchiveBoardGroupCommand)] = new(BoardGroupKind, typeof(BoardGroup)),
        [typeof(UnarchiveBoardGroupCommand)] = new(BoardGroupKind, typeof(BoardGroup)),
        [typeof(RenameBoardViewCommand)] = new(BoardViewKind, typeof(BoardView)),
        [typeof(UpdateBoardViewConfigCommand)] = new(BoardViewKind, typeof(BoardView)),
        [typeof(SetBoardViewVisibilityCommand)] = new(BoardViewKind, typeof(BoardView)),
        [typeof(SetDefaultViewCommand)] = new(BoardViewKind, typeof(BoardView)),
        [typeof(DeleteBoardViewCommand)] = new(BoardViewKind, typeof(BoardView)),
        [typeof(ArchiveBoardViewCommand)] = new(BoardViewKind, typeof(BoardView)),
        [typeof(UnarchiveBoardViewCommand)] = new(BoardViewKind, typeof(BoardView)),
        [typeof(RestoreBoardViewCommand)] = new(BoardViewKind, typeof(BoardView)),
        [typeof(UpdateBoardItemCommand)] = new(BoardItemKind, typeof(BoardItem)),
        [typeof(ArchiveBoardItemCommand)] = new(BoardItemKind, typeof(BoardItem)),
        [typeof(MoveBoardItemCommand)] = new(BoardItemKind, typeof(BoardItem)),
        [typeof(MoveChildItemCommand)] = new(BoardItemKind, typeof(BoardItem)),
        [typeof(UpdateBoardItemFieldValueCommand)] = new(BoardItemKind, typeof(BoardItem)),
        [typeof(UpdateBoardItemFieldValuesCommand)] = new(BoardItemKind, typeof(BoardItem)),
        [typeof(ClearFieldValueCommand)] = new(BoardItemKind, typeof(BoardItem)),
        [typeof(CompleteBoardItemCommand)] = new(BoardItemKind, typeof(BoardItem)),
        [typeof(ReopenBoardItemCommand)] = new(BoardItemKind, typeof(BoardItem)),
        [typeof(AssignBoardItemMemberCommand)] = new(BoardItemKind, typeof(BoardItem)),
        [typeof(UnassignBoardItemMemberCommand)] = new(BoardItemKind, typeof(BoardItem)),
        [typeof(UpdateBoardItemStatusCommand)] = new(BoardItemKind, typeof(BoardItem)),
        [typeof(SetBoardItemDueDateCommand)] = new(BoardItemKind, typeof(BoardItem)),
        [typeof(MoveBoardItemToBoardCommand)] = new(BoardItemKind, typeof(BoardItem)),
        [typeof(DeleteBoardItemCommand)] = new(BoardItemKind, typeof(BoardItem)),
        [typeof(UnarchiveBoardItemCommand)] = new(BoardItemKind, typeof(BoardItem)),
        [typeof(SetBoardItemCoverCommand)] = new(BoardItemKind, typeof(BoardItem)),
        [typeof(SetBoardItemRepeatCommand)] = new(BoardItemKind, typeof(BoardItem)),
        [typeof(SetBoardItemReminderCommand)] = new(BoardItemKind, typeof(BoardItem)),
        // Work Management — checklists; item mutations are guarded by the owning Checklist
        [typeof(UpdateChecklistCommand)] = new(ChecklistKind, typeof(Checklist)),
        [typeof(DeleteChecklistCommand)] = new(ChecklistKind, typeof(Checklist)),
        [typeof(MoveChecklistCommand)] = new(ChecklistKind, typeof(Checklist)),
        [typeof(CreateChecklistItemCommand)] = new(ChecklistKind, typeof(Checklist)),
        [typeof(MoveChecklistItemCommand)] = new(ChecklistItemKind, typeof(Checklist), ChecklistOwnsItem),
        [typeof(UpdateChecklistItemCommand)] = new(ChecklistItemKind, typeof(Checklist), ChecklistOwnsItem),
        [typeof(ToggleChecklistItemCommand)] = new(ChecklistItemKind, typeof(Checklist), ChecklistOwnsItem),
        [typeof(DeleteChecklistItemCommand)] = new(ChecklistItemKind, typeof(Checklist), ChecklistOwnedOrRemovedItem),
        [typeof(SetChecklistItemDueCommand)] = new(ChecklistItemKind, typeof(Checklist), ChecklistOwnsItem),
        [typeof(SetChecklistItemAssigneeCommand)] = new(ChecklistItemKind, typeof(Checklist), ChecklistOwnsItem),

        // Work Management — forms
        [typeof(UpdateFormDetailsCommand)] = new(FormKind, typeof(Form)),
        [typeof(PublishFormCommand)] = new(FormKind, typeof(Form)),
        [typeof(CloseFormCommand)] = new(FormKind, typeof(Form)),
        [typeof(DeleteFormCommand)] = new(FormKind, typeof(Form)),
        [typeof(AddFormQuestionCommand)] = new(FormKind, typeof(Form)),
        [typeof(UpdateFormQuestionCommand)] = new(FormKind, typeof(Form)),
        [typeof(RemoveFormQuestionCommand)] = new(FormKind, typeof(Form)),

        // Work Management — saved filters (board views)
        [typeof(RenameSavedFilterCommand)] = new(SavedFilterKind, typeof(SavedFilter)),
        [typeof(DeleteSavedFilterCommand)] = new(SavedFilterKind, typeof(SavedFilter)),
        [typeof(UpdateSavedFilterFiltersCommand)] = new(SavedFilterKind, typeof(SavedFilter)),
        [typeof(UpdateSavedFilterSortsCommand)] = new(SavedFilterKind, typeof(SavedFilter)),
        [typeof(UpdateSavedFilterVisibilityCommand)] = new(SavedFilterKind, typeof(SavedFilter)),
        [typeof(UpdateSavedFilterGroupCommand)] = new(SavedFilterKind, typeof(SavedFilter)),

        // Analytics — dashboard lifecycle (UC-ANA-M04, M05): the Dashboard aggregate is the concurrency authority
        [typeof(RenameDashboardCommand)] = new(DashboardKind, typeof(Dashboard)),
        [typeof(ArchiveDashboardCommand)] = new(DashboardKind, typeof(Dashboard)),
        [typeof(RestoreDashboardCommand)] = new(DashboardKind, typeof(Dashboard)),
        [typeof(DeleteDashboardCommand)] = new(DashboardKind, typeof(Dashboard)),
        [typeof(MoveDashboardWidgetCommand)] = new(DashboardKind, typeof(Dashboard)),
        [typeof(RemoveDashboardWidgetCommand)] = new(DashboardKind, typeof(Dashboard)),
        [typeof(AddDashboardWidgetCommand)] = new(DashboardKind, typeof(Dashboard)),
        [typeof(ChangeDashboardVisibilityCommand)] = new(DashboardKind, typeof(Dashboard)),

        // Workspaces
        [typeof(ArchiveWorkspaceCommand)] = new(WorkspaceKind, typeof(Workspace)),
        [typeof(UnarchiveWorkspaceCommand)] = new(WorkspaceKind, typeof(Workspace)),
        [typeof(RestoreWorkspaceCommand)] = new(WorkspaceKind, typeof(Workspace)),
        [typeof(TransferOwnershipCommand)] = new(WorkspaceKind, typeof(Workspace)),
        [typeof(DeleteWorkspaceCommand)] = new(WorkspaceKind, typeof(Workspace)),
        [typeof(UpdateWorkspaceProfileCommand)] = new(WorkspaceKind, typeof(Workspace)),
        [typeof(ChangeWorkspaceSlugCommand)] = new(WorkspaceKind, typeof(Workspace)),
        [typeof(UpdateWorkspaceSettingsCommand)] = new(WorkspaceKind, typeof(Workspace)),
        [typeof(UpdateApiTokenPolicyCommand)] = new(WorkspaceKind, typeof(Workspace)),
        // Integrations — regenerating a webhook secret is protected by the connection's version
        [typeof(RegenerateWebhookSecretCommand)] = new(IntegrationConnectionKind, typeof(IntegrationConnection)),
        [typeof(ChangeConnectionAddressCommand)] = new(IntegrationConnectionKind, typeof(IntegrationConnection)),

        // Collaboration — comment edit and delete quote the comment version the reader saw (UC-COL-A05, A06, C01)
        [typeof(UpdateCommentCommand)] = new(CommentKind, typeof(Comment)),
        [typeof(DeleteCommentCommand)] = new(CommentKind, typeof(Comment)),
        [typeof(ResolveCommentCommand)] = new(CommentKind, typeof(Comment)),
        [typeof(ReopenCommentCommand)] = new(CommentKind, typeof(Comment)),

        // Chat — channel and sidebar group edits quote the version the client read (UC-CHT-A02, A03, A08)
        [typeof(UpdateChannelCommand)] = new(ChatChannelKind, typeof(Notrelix.Domain.Chat.Spaces.Space)),
        [typeof(ArchiveChannelCommand)] = new(ChatChannelKind, typeof(Notrelix.Domain.Chat.Spaces.Space)),
        [typeof(DeleteChannelCommand)] = new(ChatChannelKind, typeof(Notrelix.Domain.Chat.Spaces.Space)),
        [typeof(RestoreChannelCommand)] = new(ChatChannelKind, typeof(Notrelix.Domain.Chat.Spaces.Space)),
        [typeof(UpdateChannelGroupCommand)] = new(ChatChannelGroupKind, typeof(Notrelix.Domain.Chat.Spaces.ChannelGroup)),

        // Chat — call commands quote the call version the client read (SPEC-CHAT-MEDIA-CALLS section 6)
        [typeof(AnswerCallCommand)] = new(ChatCallKind, typeof(Notrelix.Domain.Chat.Calls.Call)),
        [typeof(DeclineCallCommand)] = new(ChatCallKind, typeof(Notrelix.Domain.Chat.Calls.Call)),
        [typeof(CancelCallCommand)] = new(ChatCallKind, typeof(Notrelix.Domain.Chat.Calls.Call)),
        [typeof(EndCallCommand)] = new(ChatCallKind, typeof(Notrelix.Domain.Chat.Calls.Call)),
        [typeof(JoinCallCommand)] = new(ChatCallKind, typeof(Notrelix.Domain.Chat.Calls.Call)),
        [typeof(LeaveCallCommand)] = new(ChatCallKind, typeof(Notrelix.Domain.Chat.Calls.Call)),
        [typeof(UpdateCallMediaStateCommand)] = new(ChatCallKind, typeof(Notrelix.Domain.Chat.Calls.Call)),

        // Chat — message edit and delete quote the message version the client read (UC-CHT-B04, B05)
        [typeof(EditMessageCommand)] = new(ChatMessageKind, typeof(Notrelix.Domain.Chat.Messages.Message)),
        [typeof(DeleteMessageCommand)] = new(ChatMessageKind, typeof(Notrelix.Domain.Chat.Messages.Message)),
        [typeof(ModerateDeleteMessageCommand)] = new(ChatMessageKind, typeof(Notrelix.Domain.Chat.Messages.Message)),
        [typeof(SetChannelPermissionsCommand)] = new(ChatChannelKind, typeof(Notrelix.Domain.Chat.Spaces.Space)),
        [typeof(ClearChannelPermissionsCommand)] = new(ChatChannelKind, typeof(Notrelix.Domain.Chat.Spaces.Space)),
        [typeof(LinkChannelCommand)] = new(ChatChannelKind, typeof(Notrelix.Domain.Chat.Spaces.Space)),
        [typeof(UnlinkChannelCommand)] = new(ChatChannelKind, typeof(Notrelix.Domain.Chat.Spaces.Space)),
        [typeof(SetRetentionPolicyCommand)] = new(ChatRetentionKind, typeof(Notrelix.Domain.Chat.Retention.RetentionPolicy)),
        [typeof(DeleteChannelGroupCommand)] = new(ChatChannelGroupKind, typeof(Notrelix.Domain.Chat.Spaces.ChannelGroup)),

        // Documents — Space placement of a root page (docs/product/workspaces.md §79)
        [typeof(MovePageToSpaceCommand)] = new("documents.page", typeof(Page)),
        // Documents — page rename and move under another parent: the page version the editor read.
        [typeof(UpdatePageCommand)] = new("documents.page", typeof(Page)),
        [typeof(MovePageCommand)] = new("documents.page", typeof(Page)),
        // Documents — template rename, archive and delete: the template version the manager read.
        [typeof(UpdatePageTemplateCommand)] = new("documents.page-template", typeof(PageTemplate)),
        [typeof(ArchivePageTemplateCommand)] = new("documents.page-template", typeof(PageTemplate)),
        [typeof(DeletePageTemplateCommand)] = new("documents.page-template", typeof(PageTemplate)),

        // Accounts — Account rename quotes the Account version the settings screen read (UC-ACC-C01)
        [typeof(RenameAccountCommand)] = new(AccountKind, typeof(Account)),
        [typeof(SetAccountLegalNameCommand)] = new(AccountKind, typeof(Account)),
        [typeof(CloseAccountCommand)] = new(AccountKind, typeof(Account)),
        [typeof(ReopenAccountCommand)] = new(AccountKind, typeof(Account)),
        [typeof(SetAccountDefaultRegionCommand)] = new(AccountKind, typeof(Account)),

        // Workspaces — Space hierarchy and membership (WSP-021, WSP-024)
        [typeof(MoveSpaceCommand)] = new(SpaceKind, typeof(Space)),
        [typeof(RenameSpaceCommand)] = new(SpaceKind, typeof(Space)),
        [typeof(UpdateSpaceDescriptionCommand)] = new(SpaceKind, typeof(Space)),
        [typeof(ChangeSpaceTypeCommand)] = new(SpaceKind, typeof(Space)),
        [typeof(ChangeSpaceVisibilityCommand)] = new(SpaceKind, typeof(Space)),
        [typeof(ArchiveSpaceCommand)] = new(SpaceKind, typeof(Space)),
        [typeof(UnarchiveSpaceCommand)] = new(SpaceKind, typeof(Space)),
        // RestoreSpace addresses a deleted Space and stays version-less, as RestoreTeam does.
        [typeof(DeleteSpaceCommand)] = new(SpaceKind, typeof(Space)),
        [typeof(AddSpaceMemberCommand)] = new(SpaceKind, typeof(Space)),
        [typeof(RemoveSpaceMemberCommand)] = new(SpaceKind, typeof(Space)),
        [typeof(ChangeSpaceMemberRoleCommand)] = new(SpaceKind, typeof(Space)),

        // Workspaces — member profile (job title, D15)
        [typeof(UpdateMemberJobTitleCommand)] = new(WorkspaceMemberKind, typeof(WorkspaceMember), IsMemberOfUser),
        [typeof(UpdateMyJobTitleCommand)] = new(WorkspaceMemberKind, typeof(WorkspaceMember), IsMemberOfWorkspace),

        // Workspaces — membership writes (LD-07): role, suspend, activate and remove quote the target member's version
        [typeof(UpdateMemberRoleCommand)] = new(WorkspaceMemberKind, typeof(WorkspaceMember), IsMemberOfUser),
        [typeof(SuspendMemberCommand)] = new(WorkspaceMemberKind, typeof(WorkspaceMember), IsMemberOfUser),
        [typeof(ActivateMemberCommand)] = new(WorkspaceMemberKind, typeof(WorkspaceMember), IsMemberOfUser),
        [typeof(RemoveMemberCommand)] = new(WorkspaceMemberKind, typeof(WorkspaceMember), IsMemberOfUser),

        // Workspaces — invitation writes (LD-07): changing the offered role quotes the invitation's version
        [typeof(ChangeInvitationRoleCommand)] = new(WorkspaceInvitationKind, typeof(WorkspaceInvitation)),

        // Workspaces — Team writes (RestoreTeam addresses a deleted Team and stays version-less)
        [typeof(RenameTeamCommand)] = new(TeamKind, typeof(Team)),
        [typeof(UpdateTeamDescriptionCommand)] = new(TeamKind, typeof(Team)),
        [typeof(ArchiveTeamCommand)] = new(TeamKind, typeof(Team)),
        [typeof(UnarchiveTeamCommand)] = new(TeamKind, typeof(Team)),
        [typeof(DeleteTeamCommand)] = new(TeamKind, typeof(Team)),
        [typeof(AddTeamMemberCommand)] = new(TeamKind, typeof(Team)),
        [typeof(RemoveTeamMemberCommand)] = new(TeamKind, typeof(Team)),
        [typeof(ChangeTeamMemberRoleCommand)] = new(TeamKind, typeof(Team)),
    });

    /// <summary>Validates the declared resource kind against the mapped expectation.</summary>
    public bool MatchesKind(Type requestType, ResourceRef resource)
    {
        var definition = Resolve(requestType);
        return string.Equals(definition.ExpectedResourceKind, resource.Kind.Value, StringComparison.Ordinal);
    }
}
