import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";
import {
  buildFilterFields,
  cardMatchesFilter,
  presetCondition,
  type ConditionOperator,
  type DatePreset,
} from "@notrelix/work-management-core";
import {
  mapFullBoardDto,
  type GeneratedFullBoardDto,
} from "../api/board-api-mappers";

/**
 * The items a small board (filtered here) keeps for a day, west and east of UTC. The server's paged read of a large
 * board is held to the same file by `DayParityIntegrationTests`: a change on one side fails one of the two.
 */
interface Fixture {
  fields: { key: string; type: string; name: string; system?: boolean }[];
  items: { key: string; due?: string; values: Record<string, string> }[];
  zones: {
    timeZone: string;
    cases: {
      name: string;
      now?: string;
      preset?: DatePreset;
      condition: [string, ConditionOperator, ...string[]];
      expected: string[];
    }[];
  }[];
}

const fixture = JSON.parse(
  readFileSync(
    new URL(
      "../../../../../../../backend/contracts/fixtures/day-parity.v1.json",
      import.meta.url,
    ),
    "utf8",
  ),
) as Fixture;

type GeneratedItem = NonNullable<
  NonNullable<GeneratedFullBoardDto["lists"]>[number]["boardItems"]
>[number];

/** The board as the server sends it: the mapper that a board read goes through is part of the proof. */
const board = mapFullBoardDto(
  {
    id: "board",
    title: "Days",
    columns: fixture.fields.map((field, index) => ({
      id: field.key,
      name: field.name,
      fieldType: field.type,
      position: `a${index}`,
      isSystem: field.system ?? false,
      settings: "{}",
      options: [],
    })),
    lists: [
      {
        id: "group",
        title: "Group",
        position: "a0",
        isArchived: false,
        boardItems: fixture.items.map(
          (item, index) =>
            ({
              id: item.key,
              name: item.key,
              position: `b${String(index).padStart(2, "0")}`,
              dueAt: item.due ?? null,
              members: [],
              labels: [],
              fieldValues: item.values,
            }) as unknown as GeneratedItem,
        ),
      },
    ],
  } as unknown as GeneratedFullBoardDto,
  { workspaceId: "workspace" },
);

const fields = buildFilterFields({
  fieldDefinitions: board.fieldDefinitions,
  members: [],
  labels: [],
  names: { title: "Title", label: "Label", overdue: "Overdue" },
  isOverdue: () => false,
});

describe.each(fixture.zones)("days in $timeZone", ({ timeZone, cases }) => {
  it.each(cases)("$name", ({ now, preset, condition, expected }) => {
    const [fieldId, operator, ...values] = condition;
    if (preset)
      expect(
        presetCondition(fieldId, preset, new Date(now!), timeZone),
      ).toEqual({ fieldId, operator, values });
    const kept = board.groups
      .flatMap((group) => group.cards)
      .filter((card) =>
        cardMatchesFilter(
          { join: "and", conditions: [{ fieldId, operator, values }] },
          fields,
          (id) => id,
          card,
          timeZone,
        ),
      )
      .map((card) => card.id);
    expect(kept).toEqual(expected);
  });
});
