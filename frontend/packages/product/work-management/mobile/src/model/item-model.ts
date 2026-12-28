import {
  findPriorityField,
  findStatusField,
  priorityFromOptionName,
  writtenDay,
  type CardDetail,
  type CardMember,
  type FieldDefinition,
  type FieldOption,
} from "@notrelix/work-management-core";
import type {
  WorkBucketDto,
  WorkPriorityDto,
} from "@notrelix/work-management-state";
import { copy } from "../copy";
import { dueChipLabel, dueLabel } from "./due";

const BUCKET_OF_CATEGORY: Readonly<Record<string, WorkBucketDto>> = {
  todo: "todo",
  in_progress: "doing",
  review: "review",
  done: "done",
};

export interface StatusChoice {
  readonly optionId: string;
  readonly label: string;
  readonly bucket: WorkBucketDto;
}

export interface PersonChoice {
  readonly userId: string;
  readonly name: string;
}

export interface PropertyView {
  readonly id: string;
  readonly name: string;
  /** Chips for a multi-value field, else one text; empty when the item has no value. */
  readonly values: readonly string[];
}

export interface ItemView {
  readonly id: string;
  readonly boardId: string;
  readonly key: string | null;
  readonly title: string;
  readonly boardTitle: string;
  readonly version: number;
  readonly status: StatusChoice | null;
  readonly priority: WorkPriorityDto | null;
  readonly assignees: readonly PersonChoice[];
  readonly dueAt: string | null;
  readonly dueText: string;
  readonly dueOverdue: boolean;
  readonly description: string;
  readonly labels: readonly string[];
  readonly properties: readonly PropertyView[];
  /** First properties shown, the rest behind "Hiện N thuộc tính khác". */
  readonly visibleProperties: readonly PropertyView[];
  readonly hiddenPropertyCount: number;
  readonly archived: boolean;
}

/** Properties shown before the "Hiện N thuộc tính khác" toggle. */
export const VISIBLE_PROPERTY_COUNT = 3;

export function statusChoices(
  fields: readonly FieldDefinition[],
): StatusChoice[] {
  const field = findStatusField(fields);
  return (field?.options ?? []).map((option) => ({
    optionId: option.id,
    label: option.label,
    bucket: BUCKET_OF_CATEGORY[option.category ?? "todo"] ?? "todo",
  }));
}

export function peopleChoices(
  members: readonly { userId: string; name: string }[],
): PersonChoice[] {
  return members.map((member) => ({
    userId: member.userId,
    name: member.name,
  }));
}

function optionLabel(
  options: readonly FieldOption[],
  value: unknown,
): string | null {
  return options.find((option) => option.id === value)?.label ?? null;
}

/** The words an item's value of one field reads as; `[]` when it has none. */
export function propertyValues(
  field: FieldDefinition,
  value: unknown,
  people: ReadonlyMap<string, string> = new Map(),
): string[] {
  if (value === null || value === undefined || value === "") return [];
  switch (field.fieldType) {
    case "select": {
      const label = optionLabel(field.options, value);
      return label ? [label] : [];
    }
    case "multi_select":
      return (Array.isArray(value) ? value : []).flatMap((id) => {
        const label = optionLabel(field.options, id);
        return label ? [label] : [];
      });
    case "person":
      return (Array.isArray(value) ? value : [value]).flatMap((id) => {
        const name = people.get(String(id));
        return name ? [name] : [];
      });
    case "checkbox":
      return value === true ? ["✓"] : [];
    case "number":
      return typeof value === "number"
        ? [field.unit ? `${value} ${field.unit}` : String(value)]
        : [];
    case "date": {
      // The day as it was written, whatever zone the phone is in.
      const day = writtenDay(value);
      return day
        ? [
            new Date(`${day}T00:00:00Z`).toLocaleDateString("vi-VN", {
              timeZone: "UTC",
            }),
          ]
        : [];
    }
    case "text":
    case "long_text":
    case "link":
      return typeof value === "string" ? [value] : [];
    default:
      return [];
  }
}

/** Strips the markdown marks of a description to the plain text a phone shows. */
export function plainDescription(markdown: string): string {
  return markdown
    .replace(/^#{1,6}\s+/gm, "")
    .replace(/(\*\*|__)(.*?)\1/g, "$2")
    .replace(/(\*|_)(.*?)\1/g, "$2")
    .replace(/`([^`]*)`/g, "$1")
    .replace(/!?\[([^\]]*)\]\([^)]*\)/g, "$1")
    .replace(/^\s*[-*+]\s+/gm, "• ")
    .trim();
}

export function toItemView(
  card: CardDetail,
  fields: readonly FieldDefinition[],
  boardTitle: string,
  now: number,
): ItemView {
  const statuses = statusChoices(fields);
  const status =
    statuses.find((choice) => choice.optionId === card.statusOptionId) ?? null;
  const priorityField = findPriorityField(fields);
  const priority =
    card.priority ??
    priorityFromOptionName(
      priorityField
        ? optionLabel(priorityField.options, card.priorityOptionId)
        : null,
    ) ??
    null;
  const people = new Map(
    card.members.map((m: CardMember) => [m.userId, m.name]),
  );
  const shownFields = fields.filter(
    (field) =>
      !field.isHidden &&
      field.semanticRole !== "status" &&
      field.semanticRole !== "priority" &&
      field.fieldType !== "formula" &&
      field.fieldType !== "rollup" &&
      field.fieldType !== "timeline" &&
      field.fieldType !== "relation" &&
      field.fieldType !== "linked_page" &&
      field.id !== findStatusField(fields)?.id &&
      field.id !== priorityField?.id &&
      field.fieldType !== "progress",
  );
  const properties = shownFields
    .map((field) => ({
      id: field.id,
      name: field.name,
      values: propertyValues(field, card.fieldValues[field.id], people),
    }))
    // Fields with a value first, in board order; the empty ones follow.
    .sort((a, b) => Number(b.values.length > 0) - Number(a.values.length > 0));
  const dueAt = card.dueAt ?? null;
  return {
    id: card.id,
    boardId: card.boardId,
    key: card.itemKey ?? null,
    title: card.title,
    boardTitle,
    version: card.version ?? 0,
    status,
    priority,
    assignees: peopleChoices(card.members),
    dueAt,
    dueText: dueChipLabel(dueAt, now),
    dueOverdue: dueLabel(dueAt, now).tone === "danger",
    description: plainDescription(card.descriptionMd ?? ""),
    labels: card.labels.map((label) => label.name),
    properties,
    visibleProperties: properties.slice(0, VISIBLE_PROPERTY_COUNT),
    hiddenPropertyCount: Math.max(
      0,
      properties.length - VISIBLE_PROPERTY_COUNT,
    ),
    archived: card.isArchived,
  };
}

export type ItemScreenState =
  "loading" | "ready" | "forbidden" | "not-found" | "error";

/** Which of the drawn states the item screen shows for the read's outcome. */
export function itemScreenState(read: {
  readonly hasData: boolean;
  readonly isLoading: boolean;
  readonly error: unknown;
}): ItemScreenState {
  const kind = (read.error as { kind?: string } | null)?.kind;
  // A refused or vanished item shows nothing of what was read before.
  if (kind === "forbidden") return "forbidden";
  if (kind === "not_found") return "not-found";
  if (read.hasData) return "ready";
  if (read.error) return "error";
  return read.isLoading ? "loading" : "error";
}

export function statusCopyLabel(bucket: WorkBucketDto): string {
  return copy.status[bucket];
}
