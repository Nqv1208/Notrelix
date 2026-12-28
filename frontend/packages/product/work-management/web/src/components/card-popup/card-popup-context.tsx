import { createContext, useContext, type ReactNode } from "react";
import type {
  Board,
  LinkAttachResult,
  CardDetail,
  FieldDefinition,
} from "@notrelix/work-management-core";
import {
  canWriteComment,
  type ItemSheetGroup,
  type TaskDetailCallbacks,
  type TaskDetailCapabilities,
  type TaskDetailData,
} from "../card-detail/task-detail-types";
import type { findItemFields } from "../card-detail/item-field-editors";
import type { CardPopupCopy } from "./card-popup.copy";

export type CardPopupMode = "view" | "create";

/** Why every write is off: a viewer without the right, or an archived board. */
export type CardPopupReadOnly =
  | "permission"
  | "archived"
  /** The card itself is archived: it reads, and "Unarchive" brings it back. */
  | "item-archived"
  /** A create is on its way: every field is read-only until it answers. */
  | "creating"
  /** Deleted or moved to another board while open: the last read stays under the notice, nothing saves. */
  | "gone"
  | null;

/** The state of one field's save: the chip row and the sections show it in place. */
export type FieldSave =
  | { readonly status: "saving" }
  | {
      readonly status: "error";
      readonly retry: () => void;
      /** The refusal's kind ("forbidden", "network", ...), when the error named one. */
      readonly reason?: string;
    };

/** The save key of a move between columns or groups: the picker and the notice under the header read it. */
export const MOVE_SAVE_KEY = "move";

/** The pickers the quick row and the "+ Thêm" menu open. */
export type CardPopupPicker =
  | "labels"
  | "dates"
  | "checklist"
  | "assignees"
  | "attach"
  | "link"
  | "subitem"
  | "fields"
  | "add";

/**
 * Mount slots for capabilities another part of the product fills in: each is
 * rendered where the artboard puts it and is absent until a capability plugs in.
 */
export interface CardPopupSlots {
  /** The cover control of the header (the picture button and its panel). */
  readonly cover?: ReactNode;
  /** The banner image above the title row. */
  readonly coverBanner?: ReactNode;
  /** "Lặp lại" row of the dates panel. */
  readonly repeat?: ReactNode;
  /** "Nhắc trước hạn" row of the dates panel. */
  readonly reminder?: ReactNode;
  /** Extra chips of the chip row (vote, viewers). */
  readonly chips?: ReactNode;
  /** Colour-blind marks of the label picker. */
  readonly labelMarks?: ReactNode;
  /** Extra entries of the checklist menu ("Chép mục từ checklist khác"). */
  readonly checklistExtras?: (props: {
    readonly source: string;
    readonly onSourceChange: (next: string) => void;
    readonly failed: boolean;
  }) => ReactNode;
  /** Extra entries of the links section ("Gỡ tất cả liên kết"). */
  readonly linksExtras?: ReactNode;
}

/** What the column picker needs beyond the move: how full each column is and a move that names the place in it. */
export interface CardPopupLanePicker {
  /** Items per column, by the column's option id. */
  readonly counts: Readonly<Record<string, number>>;
  /** The warning limit of the columns that have one, by option id. */
  readonly wipLimits: Readonly<Record<string, number>>;
  /**
   * The columns that hold another card of this card's own board group. The server orders a group, not a column,
   * so top and bottom name a place only in these; elsewhere the card takes its natural place.
   */
  readonly placeableLanes: (cardId: string) => readonly string[];
  /** Moves the card to the top or the bottom of a column; the promise tracks the save. */
  readonly move: (
    cardId: string,
    optionId: string,
    position: "top" | "bottom",
  ) => Promise<unknown>;
}

/** Writes the popup needs beyond the sheet's callbacks; absent: the control is off. */
export interface CardPopupActions {
  /** The column picker of a board view that lays out columns; absent: a plain field write. */
  readonly lanePicker?: CardPopupLanePicker;
  /** Moves the card to another column of the board (MoveBoardItem). */
  readonly moveToGroup?: (groupId: string) => void;
  /** Renames or recolours a board label (UpdateLabel); resolves false when refused. */
  readonly updateLabel?: (
    labelId: string,
    patch: { readonly name?: string; readonly color?: string },
  ) => Promise<boolean>;
  /** Deletes a board label (it leaves every card); resolves false when refused. */
  readonly removeLabel?: (labelId: string) => Promise<boolean>;
  /** Attaches a web link (CreateBoardItemAttachment with a URL); says why when refused. */
  readonly addWebLink?: (
    url: string,
    name: string,
  ) => Promise<LinkAttachResult>;
  /** Links a Documents page to the card (LinkPageToBoardItem). */
  readonly linkPage?: (pageId: string) => Promise<boolean>;
}

/** A field the person was editing that someone else saved: both values stay until the person picks one. */
export interface FieldConflict {
  readonly key: string;
  /** The field's name, as the notice says it. */
  readonly field: string;
  readonly theirs: string;
  readonly mine: string;
  readonly takeTheirs: () => void;
  readonly keepMine: () => void;
}

export interface CardPopupModel {
  readonly mode: CardPopupMode;
  readonly board: Board;
  /** The card; in create mode the draft shaped as a card. */
  readonly card: CardDetail;
  readonly capabilities: TaskDetailCapabilities;
  readonly readOnly: CardPopupReadOnly;
  readonly data: TaskDetailData;
  readonly callbacks: TaskDetailCallbacks;
  readonly actions: CardPopupActions;
  readonly groups: readonly ItemSheetGroup[];
  /** The Select or Status field the open view lays its columns by; absent: the Status field, else the board groups. */
  readonly groupField?: FieldDefinition;
  readonly fields: ReturnType<typeof findItemFields>;
  readonly copy: CardPopupCopy;
  readonly now: Date;
  readonly timeZone?: string;
  readonly slots: CardPopupSlots;
  /** Per-field save state by field key ("title", "description", a field id). */
  readonly saves: Readonly<Record<string, FieldSave | undefined>>;
  /** Runs a write and tracks it under `key`; a failure keeps `retry`. */
  readonly track: (key: string, run: () => Promise<unknown>) => void;
  /** Drops a failed save of `key`: the field shows the stored value again. */
  readonly discardSave: (key: string) => void;
  /** A write was refused because someone else saved first. */
  readonly conflict: boolean;
  /** Who saved first, when the server named them; null: no one named. */
  readonly conflictBy: string | null;
  readonly clearConflict: () => void;
  /** Fields another person changed while the person was editing them: each keeps its draft and shows a choice. */
  readonly fieldConflicts: readonly FieldConflict[];
  readonly raiseFieldConflict: (conflict: FieldConflict) => void;
  readonly clearFieldConflict: (key: string) => void;
  /** The open picker; null: none. */
  readonly picker: CardPopupPicker | null;
  /** The control that opened the picker; the panel opens under it. Null: the quick row's own button. */
  readonly pickerAnchor: HTMLElement | null;
  /**
   * Opens a picker (null closes it). `anchor` is the control the panel opens under: pass the element that was
   * clicked, `null` for the quick row's own buttons; left out, the earlier anchor stays (a menu entry).
   */
  readonly openPicker: (
    picker: CardPopupPicker | null,
    anchor?: HTMLElement | null,
  ) => void;
  /** Board fields the "+ Thêm" menu added to this card's chip row, in the order added. */
  readonly addedFieldIds: readonly string[];
  /** Adds the field's chip to the chip row and asks its editor to open. */
  readonly addField: (fieldId: string) => void;
  /** The field whose editor is asked to open; its control clears it once open. */
  readonly openFieldId: string | null;
  readonly clearOpenField: () => void;
  /** The name typed in the menu for a field that does not exist yet; the new-field form starts with it. */
  readonly newFieldName: string | null;
  /** Opens the new-field form of the fields section, named `name`; null forgets the name. */
  readonly startNewField: (name: string | null) => void;
}

const CardPopupContext = createContext<CardPopupModel | null>(null);

export const CardPopupProvider = CardPopupContext.Provider;

/** The popup model; every part of the popup reads its card, words and writes here. */
export function useCardPopup(): CardPopupModel {
  const model = useContext(CardPopupContext);
  if (!model) throw new Error("useCardPopup needs a CardPopupProvider");
  return model;
}

/** Whether a property may be edited right now. */
export function useCanEdit(): boolean {
  const { readOnly, capabilities } = useCardPopup();
  return readOnly === null && capabilities.canEditFields;
}

/**
 * Whether the card takes a new comment, reply, reaction or vote: the person has
 * the right to comment, and the card is there and not archived (the server
 * refuses each of these on an archived card; editing, deleting and resolving a
 * comment that is there goes on).
 */
export function canAddToCard({
  capabilities,
  readOnly,
}: Pick<CardPopupModel, "capabilities" | "readOnly">): boolean {
  return (
    canWriteComment(capabilities) &&
    readOnly !== "item-archived" &&
    readOnly !== "gone"
  );
}

/** The chips keep their editable look while a new card is on its way (they are inert then): Kanban-CardPopup-Create-States. */
export function useChipsLookEditable(): boolean {
  const { readOnly, capabilities } = useCardPopup();
  return (
    (readOnly === null || readOnly === "creating") && capabilities.canEditFields
  );
}

/** A schema change a refused write ran into (D12): the popup's banner names it and the changed field's pill shows it. */
export interface PopupStaleSchema {
  readonly kind?: "field-deleted" | "option-removed" | "type-changed";
  readonly fieldName: string;
  readonly byName: string | null;
  readonly optionLabel?: string;
  readonly fromType?: string;
  readonly toType?: string;
}

const StaleSchemaContext = createContext<PopupStaleSchema | null>(null);
export const StaleSchemaProvider = StaleSchemaContext.Provider;
export const useStaleSchema = () => useContext(StaleSchemaContext);
