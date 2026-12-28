import { useCallback, useMemo, useRef, useState } from "react";
import {
  changedByNameOf,
  isRequiredRefusal,
} from "@notrelix/work-management-state";
import type {
  Board,
  CardDetail,
  FieldDefinition,
} from "@notrelix/work-management-core";
import { findItemFields } from "../card-detail/item-field-editors";
import type {
  ItemSheetGroup,
  TaskDetailCallbacks,
  TaskDetailCapabilities,
  TaskDetailData,
} from "../card-detail/task-detail-types";
import {
  canAddToCard,
  type CardPopupActions,
  type CardPopupMode,
  type CardPopupReadOnly,
  type CardPopupModel,
  type CardPopupPicker,
  type CardPopupSlots,
  type FieldConflict,
  type FieldSave,
} from "./card-popup-context";
import { useCapabilitySlots } from "./capabilities/use-capability-slots";
import { useCardPopupCopy } from "./use-card-popup-copy";

export interface CardPopupModelInput {
  readonly mode: CardPopupMode;
  readonly board: Board;
  readonly card: CardDetail;
  readonly capabilities: TaskDetailCapabilities;
  readonly data: TaskDetailData;
  readonly callbacks: TaskDetailCallbacks;
  readonly actions?: CardPopupActions;
  readonly groups?: readonly ItemSheetGroup[];
  /** The field the open view lays its columns by; the column picker changes it. */
  readonly groupField?: FieldDefinition;
  readonly now: Date;
  readonly timeZone?: string;
  readonly slots?: CardPopupSlots;
  /** Forces the read-only reason (create mode while the request is out). */
  readonly readOnly?: CardPopupReadOnly;
}

const NO_ACTIONS: CardPopupActions = {};
const NO_SLOTS: CardPopupSlots = {};
const NO_GROUPS: readonly ItemSheetGroup[] = [];

/**
 * Builds the model every part of the popup reads: the card and its writes, the
 * words, the read-only reason, the open picker and the per-field save state.
 * The view container and the create host both use it.
 */
export function useCardPopupModel(input: CardPopupModelInput): CardPopupModel {
  const copy = useCardPopupCopy();
  const [picker, setPicker] = useState<CardPopupPicker | null>(null);
  const [pickerAnchor, setPickerAnchor] = useState<HTMLElement | null>(null);
  const openPicker = useCallback(
    (next: CardPopupPicker | null, anchor?: HTMLElement | null) => {
      setPicker(next);
      if (next === null) setPickerAnchor(null);
      else if (anchor !== undefined) setPickerAnchor(anchor);
    },
    [],
  );
  const [addedFieldIds, setAddedFieldIds] = useState<readonly string[]>([]);
  const [openFieldId, setOpenFieldId] = useState<string | null>(null);
  const [newFieldName, setNewFieldName] = useState<string | null>(null);
  const addField = useCallback((fieldId: string) => {
    setAddedFieldIds((ids) =>
      ids.includes(fieldId) ? ids : [...ids, fieldId],
    );
    setOpenFieldId(fieldId);
  }, []);
  const clearOpenField = useCallback(() => setOpenFieldId(null), []);
  const startNewField = useCallback(
    (name: string | null) => {
      setNewFieldName(name);
      if (name !== null) openPicker("fields");
    },
    [openPicker],
  );
  const [saves, setSaves] = useState<Record<string, FieldSave | undefined>>({});
  const [conflict, setConflict] = useState(false);
  const [conflictBy, setConflictBy] = useState<string | null>(null);
  const [fieldConflicts, setFieldConflicts] = useState<
    readonly FieldConflict[]
  >([]);
  const raiseFieldConflict = useCallback((next: FieldConflict) => {
    setFieldConflicts((all) => [
      ...all.filter((c) => c.key !== next.key),
      next,
    ]);
  }, []);
  const clearFieldConflict = useCallback((key: string) => {
    setFieldConflicts((all) => all.filter((c) => c.key !== key));
  }, []);
  const mounted = useRef(true);

  const track = useCallback((key: string, run: () => Promise<unknown>) => {
    setSaves((current) => ({ ...current, [key]: { status: "saving" } }));
    const attempt = () => {
      setSaves((current) => ({ ...current, [key]: { status: "saving" } }));
      run().then(
        () => {
          if (mounted.current)
            setSaves((current) => ({ ...current, [key]: undefined }));
        },
        (error: unknown) => {
          // A refused version is not a retry: the fields are re-read and the notice shows.
          if ((error as { kind?: string } | null)?.kind === "conflict") {
            if (mounted.current) {
              setConflict(true);
              setConflictBy(changedByNameOf(error));
              setSaves((current) => ({ ...current, [key]: undefined }));
            }
            return;
          }
          if (mounted.current)
            setSaves((current) => ({
              ...current,
              [key]: {
                status: "error",
                retry: attempt,
                reason: isRequiredRefusal(error)
                  ? "required"
                  : (error as { kind?: string } | null)?.kind,
              },
            }));
        },
      );
    };
    attempt();
  }, []);

  const readOnly =
    input.readOnly ??
    (input.capabilities.frozen
      ? "archived"
      : input.mode === "view" && input.card.isArchived
        ? "item-archived"
        : input.capabilities.canEditFields
          ? null
          : "permission");
  const fields = useMemo(() => findItemFields(input.board), [input.board]);
  const capabilitySlots = useCapabilitySlots({
    card: input.card,
    board: input.board,
    exists: input.mode === "view",
    canEdit: readOnly === null,
    canVote: canAddToCard({ capabilities: input.capabilities, readOnly }),
  });
  const slots = useMemo(
    () => ({ ...capabilitySlots, ...(input.slots ?? NO_SLOTS) }),
    [capabilitySlots, input.slots],
  );

  return {
    mode: input.mode,
    board: input.board,
    card: input.card,
    capabilities: input.capabilities,
    readOnly,
    data: input.data,
    callbacks: input.callbacks,
    actions: input.actions ?? NO_ACTIONS,
    groups: input.groups ?? NO_GROUPS,
    groupField: input.groupField,
    fields,
    copy,
    now: input.now,
    timeZone: input.timeZone,
    slots,
    saves,
    track,
    discardSave: (key: string) =>
      setSaves((current) => ({ ...current, [key]: undefined })),
    conflict,
    conflictBy,
    clearConflict: () => {
      setConflict(false);
      setConflictBy(null);
    },
    fieldConflicts,
    raiseFieldConflict,
    clearFieldConflict,
    picker,
    pickerAnchor,
    openPicker,
    addedFieldIds,
    addField,
    openFieldId,
    clearOpenField,
    newFieldName,
    startNewField,
  };
}
