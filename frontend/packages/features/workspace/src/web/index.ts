export { createUseCreateWorkspace } from "./hooks/mutations/use-create-workspace";
export { createUseCreateWorkspaceView } from "./hooks/mutations/use-create-workspace-view";
export { createUseUpdateWorkspaceView } from "./hooks/mutations/use-update-workspace-view";
export { createUseReorderWorkspaceViews } from "./hooks/mutations/use-reorder-workspace-views";
export {
  createUseMemberMutations,
  type MemberWriteTarget,
  type UpdateMemberRoleInput,
} from "./hooks/mutations/use-member-mutations";
export {
  createUseChangeInvitationRole,
  createUseCreateInvitation,
  createUseInviteMembers,
  createUseResendInvitation,
  createUseRevokeInvitation,
} from "./hooks/mutations/use-create-invitation";
export { createUseWorkspaceSettingsMutations } from "./hooks/mutations/use-workspace-settings-mutations";
export { createUseAcceptInvitation } from "./hooks/mutations/use-accept-invitation";
export { createUseDeclineInvitation } from "./hooks/mutations/use-decline-invitation";
export { createUseWorkspaceList } from "./query/hooks/use-workspace-list";
export { createUseWorkspace } from "./query/hooks/use-workspace";
export { createUseWorkspaceFigures } from "./query/hooks/use-workspace-figures";
export {
  createUseMyWorkspaceMembership,
  createUseWorkspaceMembers,
} from "./query/hooks/use-workspace-members";
export { createUseWorkspaceInvitations } from "./query/hooks/use-workspace-invitations";
export { createUseWorkspaceActivity } from "./query/hooks/use-workspace-activity";
export { createUseWorkspaceSettings } from "./query/hooks/use-workspace-settings";
export { createUseInvitationByToken } from "./query/hooks/use-invitation-by-token";
export { createUsePendingInvitations } from "./query/hooks/use-pending-invitations";
export { createUseWorkspaceShellData } from "./query/hooks/use-workspace-shell-data";

export { PendingInvitationsMenu } from "./components/pending-invitations-menu";

// ── Workspace shell (WX-SHELL-001…005) ────────────────────────────
export {
  createUseWorkspaceRecents,
  createUseWorkspacePins,
} from "./query/hooks/use-workspace-navigation";
export {
  createUseRecordRecent,
  createUseTogglePin,
  type RecordRecentInput,
  type TogglePinInput,
} from "./hooks/mutations/use-workspace-navigation-mutations";
export { workspaceShellCatalog } from "./shell/workspace-shell.catalog";
export {
  workspaceShellCopy,
  type WorkspaceShellCopy,
} from "./shell/workspace-shell.copy";
export { useWorkspaceShellCopy } from "./shell/use-workspace-shell-copy";
export {
  useShellShortcuts,
  isTypingTarget,
  commandShortcutLabel,
  SHELL_SHORTCUTS,
  type ShellShortcutId,
} from "./shell/use-shell-shortcuts";
export * from "./shell/shell-models";
export { ShellLink, IdentityMark, ResourceMark } from "./shell/shell-link";
export {
  WorkspaceSidebarSurface,
  type WorkspaceSidebarSurfaceProps,
} from "./shell/workspace-sidebar-surface";
export {
  WorkspaceTopbarSurface,
  type WorkspaceTopbarSurfaceProps,
} from "./shell/workspace-topbar-surface";
export { workspaceCommandCatalog } from "./command/workspace-command.catalog";
export {
  workspaceCommandCopy,
  type WorkspaceCommandCopy,
} from "./command/workspace-command.copy";
export { useWorkspaceCommandCopy } from "./command/use-workspace-command-copy";
export * from "./command/command-models";
export {
  PALETTE_COMMAND_IDS,
  type PaletteCommandId,
} from "./command/command-build";
export {
  WorkspaceCommandPaletteSurface,
  type WorkspaceCommandPaletteSurfaceProps,
} from "./command/command-palette-surface";
export {
  WorkspaceShortcutSheetSurface,
  type WorkspaceShortcutSheetSurfaceProps,
} from "./shell/workspace-shortcut-sheet-surface";
export {
  WorkspaceScopeStateSurface,
  type WorkspaceScopeState,
  type WorkspaceScopeStateSurfaceProps,
} from "./shell/workspace-scope-state-surface";
export {
  WorkspaceAddressGate,
  type WorkspaceAddressGateProps,
} from "./address/workspace-address-gate";
export {
  ArchivedWorkspaceBanner,
  type ArchivedBannerState,
  type ArchivedWorkspaceBannerProps,
} from "./shell/archived-workspace-banner";
export {
  AccountReadOnlyBanner,
  type AccountReadOnlyBannerProps,
} from "./shell/account-read-only-banner";

// ── Inbox (Final-Inbox) ───────────────────────────────────────────
export { workspaceInboxCatalog } from "./inbox/workspace-inbox.catalog";
export {
  workspaceInboxCopy,
  type WorkspaceInboxCopy,
} from "./inbox/workspace-inbox.copy";
export { useWorkspaceInboxCopy } from "./inbox/use-workspace-inbox-copy";
export * from "./inbox/inbox-models";
export {
  WorkspaceInboxSurface,
  inboxDayLabel,
  inboxTimeLabel,
  type WorkspaceInboxSurfaceProps,
  type InboxInitialView,
} from "./inbox/workspace-inbox-surface";

// ── Notrelix system rail (Final-Space nav=hien-de / hien-day) ─────
export { notrelixSystemRailCatalog } from "./shell/notrelix-system-rail.catalog";
export { pendingInvitationsCatalog } from "./components/pending-invitations.catalog";
export {
  notrelixSystemRailCopy,
  type NotrelixSystemRailCopy,
} from "./shell/notrelix-system-rail.copy";
export { useNotrelixSystemRailCopy } from "./shell/use-notrelix-system-rail-copy";
export {
  NotrelixSystemRailSurface,
  type NotrelixSystemRailSurfaceProps,
  type SystemRailPresentation,
  type SystemRailAccount,
  type SystemRailAccountSwitcher,
  type SystemRailWorkspace,
} from "./shell/notrelix-system-rail-surface";

// ── Home and My work (WX-HOME-001/002) ────────────────────────────
export { workspaceHomeCatalog } from "./home/workspace-home.catalog";
export {
  workspaceHomeCopy,
  type WorkspaceHomeCopy,
} from "./home/workspace-home.copy";
export { useWorkspaceHomeCopy } from "./home/use-workspace-home-copy";
export * from "./home/home-models";
export {
  describeActivity,
  type HomeActivityView,
} from "./home/workspace-activity";
export {
  WorkspaceHomeSurface,
  type HomeAgenda,
  type HomeAgendaEntry,
  type HomeReplyActions,
  type HomeReplyView,
  type WorkspaceHomeSurfaceProps,
} from "./home/workspace-home-surface";
export {
  WorkspaceMyWorkSurface,
  type WorkspaceMyWorkSurfaceProps,
} from "./home/workspace-my-work-surface";
export {
  WorkspaceOnboardingSurface,
  type WorkspaceOnboardingSurfaceProps,
} from "./home/workspace-onboarding-surface";
export {
  CreateResourceDialog,
  type CreateResourceDialogProps,
  type CreateResourceTemplate,
  type CreateBoardTemplateChoice,
  type CreatableResource,
} from "./home/create-resource-dialog";

// ── Boards and Docs directory (WX-DIR-001) ────────────────────────
export { workspaceLibraryCatalog } from "./library/workspace-library.catalog";
export {
  workspaceLibraryCopy,
  type WorkspaceLibraryCopy,
} from "./library/workspace-library.copy";
export { useWorkspaceLibraryCopy } from "./library/use-workspace-library-copy";
export {
  WorkspaceLibrarySurface,
  type WorkspaceLibrarySurfaceProps,
} from "./library/workspace-library-surface";

// ── API token policy of the workspace (UC-GOV-H08) ─────────────────
export { workspaceTokenPolicyCatalog } from "./token-policy/workspace-token-policy.catalog";
export {
  workspaceTokenPolicyCopy,
  type WorkspaceTokenPolicyCopy,
} from "./token-policy/workspace-token-policy.copy";
export { useWorkspaceTokenPolicyCopy } from "./token-policy/use-workspace-token-policy-copy";
export {
  WorkspaceTokenPolicySurface,
  type TokenPolicyFailure,
  type TokenPolicyView,
  type WorkspaceTokenPolicySurfaceProps,
} from "./token-policy/workspace-token-policy-surface";

// ── Audit log of the workspace (UC-GOV-H02, H03) ──────────────────
export { workspaceAuditCatalog } from "./audit/workspace-audit.catalog";
export {
  workspaceAuditCopy,
  type WorkspaceAuditCopy,
} from "./audit/workspace-audit.copy";
export { useWorkspaceAuditCopy } from "./audit/use-workspace-audit-copy";
export {
  WorkspaceAuditSurface,
  type WorkspaceAuditSurfaceProps,
} from "./audit/workspace-audit-surface";
export {
  humanizeAuditAction,
  isAuditFiltered,
  NO_AUDIT_FILTER,
  periodDays,
  type AuditActorOption,
  type AuditData,
  type AuditExportState,
  type AuditFilterState,
  type AuditOutcomeFilter,
  type AuditPeriod,
  type AuditState,
  type AuditViewRow,
} from "./audit/workspace-audit-models";

// ── Members and invitations (WX-MEM-001) ──────────────────────────
export { workspaceMembersCatalog } from "./members/workspace-members.catalog";
export {
  workspaceMembersCopy,
  type WorkspaceMembersCopy,
} from "./members/workspace-members.copy";
export { useWorkspaceMembersCopy } from "./members/use-workspace-members-copy";
export {
  WorkspaceMembersSurface,
  type MembersTab,
  type WorkspaceMembersSurfaceProps,
  type InvitationEntryOptions,
  type InvitationEntryTarget,
} from "./members/workspace-members-surface";
export type { InviteSeats } from "./members/invite-seats";
export type { JobTitleOutcome } from "./members/edit-job-title-dialog";
export type {
  CustomRoleChoice,
  CustomRoleFailure,
  MemberCustomRoles,
  RoleTarget,
  SeatCheck,
} from "./members/member-custom-role";
export {
  MemberAccessCheck,
  type AccessCheckExplanation,
  type AccessCheckOption,
  type AccessCheckPerson,
  type AccessCheckQuestion,
  type AccessCheckState,
} from "./members/member-access-check";

// ── Settings (WX-SET-001) ─────────────────────────────────────────
export { workspaceSettingsCatalog } from "./settings/workspace-settings.catalog";
export {
  workspaceSettingsCopy,
  type WorkspaceSettingsCopy,
} from "./settings/workspace-settings.copy";
export { useWorkspaceSettingsCopy } from "./settings/use-workspace-settings-copy";
export {
  WorkspaceSettingsSurface,
  type AddressCheckResult,
  type SaveStatus,
  type WorkspaceAddressProps,
  type WorkspaceProfileValues,
  type WorkspaceSettingsSurfaceProps,
} from "./settings/workspace-settings-surface";
export {
  TransferOwnershipFlow,
  type TransferCandidate,
  type TransferFailure,
} from "./settings/transfer-ownership-flow";
export type {
  OwnershipProofFactor,
  OwnershipProofRefusal,
  OwnershipProofRequest,
  OwnershipStepUp,
} from "./settings/ownership-step-up";

// ── Space org tree (OT-5) ─────────────────────────────────────────
export { workspaceSpacesCatalog } from "./spaces/workspace-spaces.catalog";
export {
  workspaceSpacesCopy,
  type WorkspaceSpacesCopy,
} from "./spaces/workspace-spaces.copy";
export {
  SpaceTrashSurface,
  type DeletedSpaceFailure,
  type DeletedSpaceRow,
  type SpaceTrashSurfaceProps,
} from "./spaces/space-trash-surface";
export { useWorkspaceSpacesCopy } from "./spaces/use-workspace-spaces-copy";
export {
  createUseSpaceMembers,
  createUseSpaceMembersPage,
  createUseSpaceTree,
  createUseSpace,
  createUseDeletedSpaces,
} from "./query/hooks/use-spaces";
export {
  createUseSpaceMutations,
  type SpaceMemberWrite,
} from "./hooks/mutations/use-space-mutations";
export {
  useSpaceTreeExpansion,
  spaceExpansionStorageKey,
  type ExpansionStorage,
} from "./spaces/use-space-tree-expansion";
export {
  SpaceTreeNav,
  SPACE_TREE_WINDOW_THRESHOLD,
  type SpaceBoardLink,
  type SpaceTreeNavProps,
  type SpaceTreeState,
} from "./spaces/space-tree-nav";
export {
  CreateSpaceDialog,
  type CreateSpaceDialogProps,
  type CreateSpaceValues,
} from "./spaces/create-space-dialog";
export {
  MoveToSpaceDialog,
  type MoveToSpaceDialogProps,
  type MoveToSpaceResource,
  type MoveToSpaceSubject,
} from "./spaces/move-to-space-dialog";
export {
  WorkspaceSpaceSurface,
  type WorkspaceSpaceSurfaceProps,
} from "./spaces/workspace-space-surface";
export * from "./spaces/space-page-models";
export * from "./spaces/space-members-models";
export type { SpaceAddPreviewBase } from "./spaces/space-members-dialogs";
export type { MemberMenuState } from "./spaces/space-members-view";
export type {
  SpaceDetailsValues,
  SpaceSaveStatus,
} from "./spaces/space-settings-panel";

// ── Teams (WX-TEAM-001) ───────────────────────────────────────────
export {
  createUseDeletedTeams,
  createUseTeam,
  createUseTeamMembers,
  createUseTeamsMembers,
  createUseTeams,
  createUseWorkspaceTeams,
} from "./query/hooks/use-teams";
export {
  createUseTeamMutations,
  type CreateTeamInput,
  type TeamMemberWrite,
  type TeamWrite,
} from "./hooks/mutations/use-team-mutations";
export { workspaceTeamsCatalog } from "./teams/workspace-teams.catalog";
export {
  workspaceTeamsCopy,
  type WorkspaceTeamsCopy,
} from "./teams/workspace-teams.copy";
export { useWorkspaceTeamsCopy } from "./teams/use-workspace-teams-copy";
export {
  ArchiveTeamDialog,
  CreateTeamDialog,
  TEAM_DESCRIPTION_MAX,
  TEAM_NAME_MAX,
  type ArchiveTeamDialogProps,
  type CreateTeamDialogProps,
  type CreateTeamValues,
  type TeamCandidate,
} from "./teams/create-team-dialog";
export {
  WorkspaceTeamsSurface,
  type TeamsAdminView,
  type TeamsFilter,
  type WorkspaceTeamsSurfaceProps,
} from "./teams/workspace-teams-surface";
export {
  WorkspaceTeamSurface,
  type AddTeamMemberInput,
  type WorkspaceTeamSurfaceProps,
} from "./teams/workspace-team-surface";
export type { TeamDeleteOutcome } from "./teams/delete-team-dialog";
export {
  WorkspaceSecuritySurface,
  type WorkspaceSecurityView,
  type WorkspaceSecuritySurfaceProps,
} from "./teams/workspace-security-surface";
export {
  WorkspaceSetupFrame,
  type SetupFrameLink,
  type SetupFrameProps,
  type SetupSection,
} from "./teams/workspace-setup-frame";
export * from "./teams/workspace-teams-models";
export type {
  MyWorkActions,
  MyWorkCreateBoard,
  MyWorkWaitingView,
} from "./home/my-work-types";

// Onboarding (the Onboarding mockup)
export { workspaceOnboardingCatalog } from "./onboarding/onboarding.catalog";
export {
  onboardingCopy,
  type OnboardingCopy,
} from "./onboarding/onboarding.copy";
export { useOnboardingCopy } from "./onboarding/use-onboarding-copy";
export {
  OnboardingSurface,
  type OnboardingRefusal,
  type OnboardingSurfaceProps,
} from "./onboarding/onboarding-surface";
export {
  OnboardingJoinSurface,
  type JoinSpace,
  type OnboardingJoinSurfaceProps,
} from "./onboarding/onboarding-join-surface";
export {
  GettingStartedCard,
  type GettingStartedCardProps,
  type GettingStartedItem,
} from "./onboarding/getting-started-card";
export {
  COMPANY_SIZES,
  DEFAULT_COLOR_CYCLE,
  DEPARTMENT_COLORS,
  companyInitials,
  departmentInitials,
  emptyDraft,
  shortCompanyName,
  slugFromName,
  type AddressCheck,
  type BoardTemplateId,
  type BoardTemplateInfo,
  type CompanySize,
  type DepartmentColor,
  type DepartmentDraft,
  type InviteRole,
  type InviteRowDraft,
  type OnboardingCatalog,
  type OnboardingDraftData,
  type OnboardingFormStep,
  type OnboardingStepId,
  type OnboardingSummary,
} from "./onboarding/onboarding-models";
export { newInviteRow } from "./onboarding/onboarding-steps";
export {
  createOnboardingApi,
  type DraftDto,
  type GettingStartedDto,
  type JoinDto,
  type OnboardingApiClient,
  type SlugCheckDto,
} from "./onboarding/onboarding-api";
export {
  onboardingSuggestions,
  type DepartmentSuggestion,
  type OnboardingSuggestions,
} from "./onboarding/onboarding-suggestions";

// Reports (the Reports mockup)
export { workspaceReportsCatalog } from "./reports/reports.catalog";
export { reportsCopy, type ReportsCopy } from "./reports/reports.copy";
export { useReportsCopy } from "./reports/use-reports-copy";
export {
  ReportDashboardSurface,
  type ReportDashboardSurfaceProps,
  type ReportPending,
} from "./reports/report-dashboard-surface";
export {
  ReportListSurface,
  type ReportListSurfaceProps,
} from "./reports/report-list-surface";
export type { ReportDrillState } from "./reports/report-drill-sheet";
export type {
  ReportSharingState,
  ReportWidgetOptionsState,
} from "./reports/report-dialogs";
export type { ReportLink, ReportLinks } from "./reports/report-widgets";
export type { ReportFormatters } from "./reports/reports-format";
export * from "./reports/reports-models";

// Billing (the Billing mockup)
export { workspaceBillingCatalog } from "./billing/billing.catalog";
export { billingCopy, type BillingCopy } from "./billing/billing.copy";
export { useBillingCopy } from "./billing/use-billing-copy";
export * from "./billing/billing-models";
export {
  BillingOverviewSurface,
  type BillingOverviewProps,
} from "./billing/billing-overview-surface";
export {
  BillingCompareSurface,
  type BillingCompareProps,
} from "./billing/billing-compare-surface";
export {
  BillingCatalogSurface,
  catalogCapabilityCodes,
  catalogColumns,
  type BillingCatalogDto,
  type BillingCatalogLimitDto,
  type BillingCatalogPlanDto,
  type BillingCatalogSurfaceProps,
  type BillingContactState,
} from "./billing/billing-catalog-surface";
export type { BillingOperationUi } from "./billing/billing-parts";
export {
  BillingInvoicesSurface,
  type BillingInvoicesProps,
} from "./billing/billing-invoices-surface";
export {
  BillingDowngradeSurface,
  type BillingDowngradeProps,
} from "./billing/billing-downgrade-surface";
export {
  BillingSeatInviteDialog,
  type BillingSeatInviteDialogProps,
} from "./billing/billing-dialogs";

// Integrations (the Integrations mockup)
export { workspaceIntegrationsCatalog } from "./integrations/integrations.catalog";
export {
  integrationsCopy,
  type IntegrationsCopy,
} from "./integrations/integrations.copy";
export { useIntegrationsCopy } from "./integrations/use-integrations-copy";
export * from "./integrations/integrations-models";
export * from "./integrations/calendar-link-section";
export * from "./integrations/repository-section";
export {
  IntegrationConnectDialog,
  IntegrationDetailSurface,
  IntegrationDisconnectDialog,
  IntegrationAccountChangeDialog,
  IntegrationRegenerateDialog,
  IntegrationSecretDialog,
  IntegrationUpgradeSheet,
  IntegrationsListSurface,
  type IntegrationConnectDialogProps,
  type IntegrationDetailProps,
  type IntegrationDisconnectDialogProps,
  type IntegrationAccountChangeDialogProps,
  type IntegrationRegenerateDialogProps,
  type IntegrationSecretDialogProps,
  type IntegrationUpgradeSheetProps,
  type IntegrationsListProps,
} from "./integrations/integrations-surface";

// Pages whose backend is not available yet, and the billing capabilities page
export { workspaceFeatureAvailabilityCatalog } from "./unavailable/feature-availability.catalog";
export {
  featureAvailabilityCopy,
  type FeatureAvailabilityCopy,
} from "./unavailable/feature-availability.copy";
export { useFeatureAvailabilityCopy } from "./unavailable/use-feature-availability-copy";
export {
  FeatureUnavailableSurface,
  type FeatureUnavailableSurfaceProps,
  type UnavailableFeature,
} from "./unavailable/feature-unavailable-surface";
export {
  DEFAULT_REPORT_WEEKS,
  REPORT_WEEK_OPTIONS,
  WorkReportSurface,
  type WorkReportAssigneeRow,
  type WorkReportDto,
  type WorkReportScope,
  type WorkReportState,
  type WorkReportStatusRow,
  type WorkReportSurfaceProps,
  type WorkReportWeekRow,
} from "./reports/work-report-surface";
export {
  BillingCapabilitiesSurface,
  type BillingCapabilitiesState,
  type BillingCapabilitiesSurfaceProps,
  type BillingCapabilityDto,
  type BillingPlanCardState,
  type BillingUsageDto,
  type BillingUsageState,
} from "./billing/billing-capabilities-surface";
export {
  BillingOverdueBanner,
  type BillingOverdueBannerProps,
  type BillingOverdueDto,
  type BillingOverdueInvoiceDto,
} from "./billing/billing-past-due-banner";
export type {
  BillingEndEffectDto,
  BillingEndPreviewDto,
} from "./billing/billing-end-effects";
export {
  BillingSubscriptionSurface,
  type BillingCancellationDto,
  type BillingDowngradeStateDto,
  type BillingPlanOptionDto,
  type BillingNextChangeDto,
  type BillingSubscriptionChangeUi,
  type BillingSubscriptionDto,
  type BillingSubscriptionSurfaceProps,
  type BillingTrialOfferDto,
  type BillingTrialState,
} from "./billing/billing-subscription-surface";
export {
  BillingPaymentMethodsSurface,
  type BillingPaymentMethodBusy,
  type BillingPaymentMethodDto,
  type BillingPaymentMethodNotice,
  type BillingPaymentMethodsDto,
  type BillingPaymentMethodsSurfaceProps,
} from "./billing/billing-payment-methods-surface";
export {
  BillingInvoiceProfileSurface,
  type BillingInvoiceProfileDto,
  type BillingInvoiceProfileFields,
  type BillingInvoiceProfileNotice,
  type BillingInvoiceProfileSurfaceProps,
} from "./billing/billing-invoice-profile-surface";
