import type { ReactNode } from "react";
import type {
  BoardSettingsDto,
  BoardSettingsFieldPatch,
  FormulaPreviewDraft,
  FormulaPreviewDto,
  BoardSettingsFieldType,
  BoardSettingsGeneralPatch,
  BoardSettingsViewDto,
  BoardSettingsViewPatch,
  BoardSettingsWriteResult,
  AutomationFieldValueType,
  CreateWorkspaceAutomationInput,
  WorkspaceAutomationCheckResult,
  WorkspaceAutomationTestResult,
  WorkspaceAutomationDefinition,
  WorkspaceAutomationRuleDto,
  WorkspaceAutomationRunDto,
  WorkspaceAutomationWriteResult,
} from "@notrelix/work-management-core";
import type { AutomationPanelProps } from "./automation-types";
import type { BoardFormsPanelProps } from "../forms/forms-list-panel";
import type { BoardSettingsCopy } from "./board-settings.copy";

export type { BoardSettingsWriteResult };

export type BoardSettingsSection =
  | "general"
  | "fields"
  | "views"
  | "groups"
  | "labels"
  | "forms"
  | "templates"
  | "automations";

export const BOARD_SETTINGS_SECTIONS: readonly BoardSettingsSection[] = [
  "general",
  "fields",
  "views",
  "groups",
  "labels",
  "forms",
  "templates",
  "automations",
];

/** One label of the board; `itemCount` is how many items carry it, when the board is read. */
export interface BoardLabelRow {
  readonly id: string;
  readonly name: string;
  readonly color: string;
  readonly itemCount?: number;
}

/** The labels of the board and the writes on them (create, rename, recolour, delete). */
export interface BoardLabelsPanelProps {
  readonly status: "loading" | "error" | "ready";
  readonly labels: readonly BoardLabelRow[];
  readonly onReload: () => void;
  readonly onCreate: (
    name: string,
    color: string,
  ) => Promise<BoardSettingsWriteResult>;
  readonly onUpdate: (
    labelId: string,
    changes: { name?: string; color?: string },
  ) => Promise<BoardSettingsWriteResult>;
  readonly onDelete: (labelId: string) => Promise<BoardSettingsWriteResult>;
}

/** One field deleted from the board in the last 30 days. */
export interface DeletedFieldRow {
  readonly id: string;
  readonly name: string;
  /** The key the field was listed under (its name as a slug). */
  readonly key: string;
  readonly type: BoardSettingsFieldType;
  readonly deletedAt: string;
  readonly restorableUntil: string;
  readonly deletedByName: string | null;
  readonly valueCount: number;
}

/** The field was already active: someone restored it first; `by` is their display name, null for a Guest or a stranger. */
export interface DeletedFieldAlreadyActive {
  readonly kind: "already-active";
  readonly by: string | null;
}

export type DeletedFieldRestore =
  | "restored"
  | "name-taken"
  | "expired"
  | "forbidden"
  | "failed"
  | DeletedFieldAlreadyActive;

/** The board's deleted fields and the way back (a Manager restores). */
export interface DeletedFieldsPanelProps {
  readonly status: "loading" | "error" | "ready";
  readonly fields: readonly DeletedFieldRow[];
  readonly restoringId?: string;
  readonly onReload: () => void;
  readonly onRestore: (fieldId: string) => Promise<DeletedFieldRestore>;
}

/** One template of the workspace (the built-in starters are not listed here). */
export interface BoardTemplateRow {
  readonly id: string;
  readonly name: string;
  readonly description: string | null;
  readonly status: "draft" | "published" | "archived";
}

/**
 * The workspace's board templates and the writes on them. `onSave` saves the
 * board whose settings are open; publish, archive and delete need the owner or
 * an admin of the workspace, which the server decides (a refusal is a failed write).
 */
export interface BoardTemplatesPanelProps {
  readonly status: "loading" | "error" | "ready";
  readonly templates: readonly BoardTemplateRow[];
  /** How many items the board has, for "include the items"; unknown until the board is read. */
  readonly itemCount?: number;
  readonly onReload: () => void;
  readonly onSave: (input: {
    name: string;
    description?: string;
    includeItems: boolean;
  }) => Promise<BoardSettingsWriteResult>;
  readonly onPublish: (templateId: string) => Promise<BoardSettingsWriteResult>;
  readonly onArchive: (templateId: string) => Promise<BoardSettingsWriteResult>;
  readonly onDelete: (templateId: string) => Promise<BoardSettingsWriteResult>;
}

/** The writes the settings page makes, each answering whether it went through. */
export interface BoardSettingsActions {
  updateGeneral(
    changes: BoardSettingsGeneralPatch,
  ): Promise<BoardSettingsWriteResult>;
  archiveBoard(): Promise<BoardSettingsWriteResult>;
  unarchiveBoard(): Promise<BoardSettingsWriteResult>;
  deleteBoard(confirmTitle: string): Promise<BoardSettingsWriteResult>;
  /** `input` names the field and carries a Formula's or Rollup's settings JSON. */
  createField(
    type: BoardSettingsFieldType,
    input?: { name?: string; settings?: string },
  ): Promise<BoardSettingsWriteResult>;
  reorderFields(ids: readonly string[]): Promise<BoardSettingsWriteResult>;
  updateField(
    fieldId: string,
    changes: BoardSettingsFieldPatch,
  ): Promise<BoardSettingsWriteResult>;
  /** What a draft formula shows on the item it is tried on; null when the server could not be asked. */
  previewFormula(
    itemId: string,
    draft: FormulaPreviewDraft,
  ): Promise<FormulaPreviewDto | null>;
  archiveField(fieldId: string): Promise<BoardSettingsWriteResult>;
  /** Deletes a field for good; a board Manager confirms first. */
  deleteField(fieldId: string): Promise<BoardSettingsWriteResult>;
  restoreField(fieldId: string): Promise<BoardSettingsWriteResult>;
  addOption(
    fieldId: string,
    option: { name: string; color: string },
  ): Promise<BoardSettingsWriteResult>;
  updateOption(
    fieldId: string,
    optionId: string,
    changes: { name?: string; color?: string },
  ): Promise<BoardSettingsWriteResult>;
  deleteOption(
    fieldId: string,
    optionId: string,
  ): Promise<BoardSettingsWriteResult>;
  reorderOptions(
    fieldId: string,
    ids: readonly string[],
  ): Promise<BoardSettingsWriteResult>;
  createView(
    kind: BoardSettingsViewDto["kind"],
  ): Promise<BoardSettingsWriteResult>;
  reorderViews(ids: readonly string[]): Promise<BoardSettingsWriteResult>;
  updateView(
    viewId: string,
    changes: BoardSettingsViewPatch,
  ): Promise<BoardSettingsWriteResult>;
  duplicateView(viewId: string): Promise<BoardSettingsWriteResult>;
  /** The tab a board opens on. */
  setDefaultView(viewId: string): Promise<BoardSettingsWriteResult>;
  /** Takes a view out of the tab strip (the default hands over to the oldest shared view). */
  archiveView(viewId: string): Promise<BoardSettingsWriteResult>;
  unarchiveView(viewId: string): Promise<BoardSettingsWriteResult>;
  /** Deleting the default view names the view that becomes the default. */
  deleteView(
    viewId: string,
    newDefaultViewId?: string,
  ): Promise<BoardSettingsWriteResult>;
  createGroup(name: string): Promise<BoardSettingsWriteResult>;
  reorderGroups(ids: readonly string[]): Promise<BoardSettingsWriteResult>;
  updateGroup(
    groupId: string,
    changes: { name?: string; color?: string },
  ): Promise<BoardSettingsWriteResult>;
  deleteGroup(
    groupId: string,
    moveToGroupId: string | null,
  ): Promise<BoardSettingsWriteResult>;
  /** The copy keeps the group's settings and its active items and sub-items; `title` is already in the person's language. */
  duplicateGroup(
    groupId: string,
    title: string,
  ): Promise<BoardSettingsWriteResult>;
  archiveGroup(groupId: string): Promise<BoardSettingsWriteResult>;
  unarchiveGroup(groupId: string): Promise<BoardSettingsWriteResult>;
  setAutomationEnabled(
    automationId: string,
    enabled: boolean,
  ): Promise<BoardSettingsWriteResult>;
}

export type BoardSettingsMarkTone =
  "blue" | "gold" | "coral" | "sage" | "crimson" | "violet";

export interface BoardSettingsSpace {
  readonly name: string;
  readonly mark: {
    readonly initials: string;
    readonly tone: BoardSettingsMarkTone;
  };
}

export interface BoardSettingsSurfaceProps {
  status: "loading" | "error" | "forbidden" | "ready";
  settings: BoardSettingsDto | null;
  copy: BoardSettingsCopy;
  /** The board's title for the breadcrumb (known before the settings load). */
  boardTitle: string;
  space?: BoardSettingsSpace;
  /** Who to ask when the viewer cannot open the page; absent = any manager. */
  askName?: string;
  /** Time zone dates are written in ("Asia/Ho_Chi_Minh"). */
  timeZone: string;
  section: BoardSettingsSection;
  onSelectSection: (section: BoardSettingsSection) => void;
  fieldId: string | null;
  onSelectField: (fieldId: string | null) => void;
  viewId: string | null;
  onSelectView: (viewId: string | null) => void;
  actions: BoardSettingsActions;
  /** The rule editor and the run log of the automations section. */
  automation?: AutomationPanelProps;
  /** The workspace's automation rules: when given, the section shows them instead of the rule editor. */
  workspaceRules?: WorkspaceRulesPanelProps;
  /** The labels of the board: when given, the page has a "Labels" section. */
  labels?: BoardLabelsPanelProps;
  /** The fields deleted in the last 30 days: when given, the Fields section has a "Deleted" tab. */
  deletedFields?: DeletedFieldsPanelProps;
  /** The boards the person can read, for the target of a new Relation field; absent = not read yet. */
  relationBoards?: readonly RelationBoardChoice[];
  /** The forms of the board: when given, the page has a "Forms" section. */
  forms?: BoardFormsPanelProps;
  /** The form builder of the open form (replaces the forms list while a form is open). */
  formBuilder?: ReactNode;
  /** The workspace's board templates: when given, the page has a "Board templates" section. */
  templates?: BoardTemplatesPanelProps;
  /** The Kanban view's own settings (lane limit, who manages statuses), shown in its panel. */
  kanbanSettings?: ReactNode;
  /** Reads the settings again (after a conflict or an error); a conflict waits for it. */
  onReload: () => void | Promise<unknown>;
  /** Reads the settings as saved now without replacing the shown ones (the diff of a conflict). */
  onReadLatest?: () => Promise<BoardSettingsDto | null>;
  boardHref?: string;
  onBack: () => void;
  /** Opens the board's access dialog. */
  onOpenAccess?: () => void;
  /** Opens the move-to-Space dialog; absent = the move button stays locked. */
  onMoveBoard?: () => void;
  /** The board was archived or deleted: leave the page. */
  onLeave?: (reason: "archived" | "deleted") => void;
  /** For stories and tests: start with the field-type picker open. */
  defaultPickerOpen?: boolean;
  /** For stories and tests: start with the archive dialog of a field open. */
  defaultArchiveFieldId?: string | null;
  /** For stories and tests: show a write failure at the start. */
  defaultFeedback?: "failed" | "conflict" | null;
}

/** One choice of the rule editor: a group, a status, a person or a field of the board. */
export interface WorkspaceRuleChoice {
  readonly id: string;
  readonly name: string;
}

/** A field of the board a rule can write or test, with the kind of value it stores. */
export interface WorkspaceRuleField extends WorkspaceRuleChoice {
  readonly type: AutomationFieldValueType;
}

/**
 * The automation rules of the board shown in the "Tự động hoá" section: a rule
 * has one trigger, optional conditions that must all hold, and up to five
 * actions that run in order on the item that triggered it.
 */
export interface WorkspaceRulesPanelProps {
  /** The board whose rules the panel lists and creates. */
  readonly boardId: string;
  /** Where the plans are shown, for the notice of a plan limit; absent = the notice has no link. */
  readonly billingHref?: string;
  readonly status: "loading" | "error" | "forbidden" | "ready";
  readonly rules: readonly WorkspaceAutomationRuleDto[];
  /** What the editor offers and what a rule's sentence names: all of this board. */
  readonly groups: readonly WorkspaceRuleChoice[];
  readonly statuses: readonly WorkspaceRuleChoice[];
  readonly people: readonly WorkspaceRuleChoice[];
  /** The teams a person condition can name; absent = none to offer. */
  readonly teams?: readonly WorkspaceRuleChoice[];
  /** The fields a rule can write (text, number, date and checkbox) or test (text and number). */
  readonly fields: readonly WorkspaceRuleField[];
  /** For stories and tests: the clock the schedule's next-run preview counts from; absent = now. */
  readonly now?: Date;
  readonly onReload: () => void;
  readonly onCreate: (
    input: CreateWorkspaceAutomationInput,
  ) => Promise<WorkspaceAutomationWriteResult>;
  /** Saves an edit as a new version; `expectedVersion` is the version the editor was opened on. */
  readonly onUpdate: (
    ruleId: string,
    definition: WorkspaceAutomationDefinition,
    expectedVersion: number,
  ) => Promise<WorkspaceAutomationWriteResult>;
  readonly onDelete: (
    ruleId: string,
  ) => Promise<WorkspaceAutomationWriteResult>;
  readonly onSetEnabled: (
    ruleId: string,
    enabled: boolean,
  ) => Promise<WorkspaceAutomationWriteResult>;
  /** Names the person a rule runs as (a new version); the rules are re-read afterwards. */
  readonly onSetRunner: (
    ruleId: string,
    runnerUserId: string,
  ) => Promise<WorkspaceAutomationWriteResult>;
  /** Reads what would refuse turning a rule on, changing nothing. */
  readonly onCheck: (ruleId: string) => Promise<WorkspaceAutomationCheckResult>;
  /** The cards of this board a rule can be test-run on (the first few the board holds). */
  readonly items: readonly WorkspaceRuleChoice[];
  /** A dry run of a rule for a sample card: which steps would run, with nothing run and nothing written. */
  readonly onTestRun: (
    ruleId: string,
    itemId: string | null,
  ) => Promise<WorkspaceAutomationTestResult>;
  /** Cancels a Queued run of a rule; the runs list is re-read afterwards. */
  readonly onCancelRun: (
    ruleId: string,
    runId: string,
  ) => Promise<WorkspaceAutomationWriteResult>;
  /** Reruns the failed step of a failed run as a new run; the runs list is re-read afterwards. */
  readonly onRerunStep: (
    ruleId: string,
    runId: string,
    stepIndex: number,
  ) => Promise<WorkspaceAutomationWriteResult>;
  /** The rules deleted in the last 90 days: read when the list is opened, restored one by one. */
  readonly deleted: {
    readonly status: "loading" | "error" | "ready";
    readonly data: readonly WorkspaceAutomationRuleDto[];
  };
  readonly onOpenDeleted: (open: boolean) => void;
  readonly onRestore: (
    ruleId: string,
  ) => Promise<WorkspaceAutomationWriteResult>;
  /** The rule whose runs are open, with the runs read for it. */
  readonly openRuleId: string | null;
  readonly onOpenRuns: (ruleId: string | null) => void;
  /** Reads the open rule's runs again after a failed read. */
  readonly onReloadRuns: () => void;
  readonly runs: {
    readonly status: "loading" | "error" | "ready";
    readonly data: readonly WorkspaceAutomationRunDto[];
  };
}

/** One board a Relation field can point at; an archived board is listed but cannot be chosen. */
export interface RelationBoardChoice {
  readonly id: string;
  readonly title: string;
  readonly locked: boolean;
}
