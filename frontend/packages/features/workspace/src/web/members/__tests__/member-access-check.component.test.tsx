import { beforeAll, describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen, within } from "@notrelix/testing";

import { membersCopyFixture } from "../../../verification/workspace-members-fixtures";
import {
  MemberAccessCheck,
  type AccessCheckExplanation,
  type AccessCheckState,
} from "../member-access-check";

beforeAll(() => {
  Element.prototype.scrollIntoView = () => undefined;
  Element.prototype.hasPointerCapture = () => false;
  Element.prototype.releasePointerCapture = () => undefined;
});

const copy = membersCopyFixture();
const a = copy.customRoles.access;

const people = [
  { userId: "u-grace", name: "Grace Hopper", roleLabel: "Internal audit" },
  { userId: "u-alan", name: "Alan Turing", roleLabel: "Member" },
];
const actions = [
  { value: "CreateItem", label: "Add item" },
  { value: "ViewBoard", label: "Open board" },
];
const boards = [{ value: "b-erp", label: "ERP rollout" }];

const removed: AccessCheckExplanation = {
  allowed: false,
  storedRole: "Member",
  effectiveRole: "Member",
  customRoleName: "Internal audit",
  sources: ["custom-role", "role-baseline"],
  steps: [
    { order: 1, code: "membership", outcome: "applies" },
    { order: 2, code: "custom-role", outcome: "applies" },
    { order: 3, code: "baseline", outcome: "allows" },
    { order: 4, code: "role-removes", outcome: "denies" },
    { order: 5, code: "result", outcome: "denies" },
  ],
};

function renderCheck(
  state: AccessCheckState = { kind: "idle" },
  initialUserId: string | null = null,
) {
  const onCheck = vi.fn();
  renderPureUi(
    <MemberAccessCheck
      copy={copy}
      workspaceName="Acme"
      people={people}
      actions={actions}
      boards={boards}
      initialUserId={initialUserId}
      state={state}
      onCheck={onCheck}
    />,
  );
  return { onCheck };
}

function choose(label: string, option: string) {
  fireEvent.click(screen.getByRole("combobox", { name: label }));
  fireEvent.click(screen.getByRole("option", { name: option }));
}

describe("MemberAccessCheck", () => {
  it("keeps Check locked until a person and an action are chosen, and says the check is read only", () => {
    renderCheck();
    const check = screen.getByRole("button", { name: a.check });
    expect(check.matches(":disabled")).toBe(true);
    expect(screen.getByText(a.readOnly)).toBeTruthy();
    expect(screen.getByText(a.emptyTitle)).toBeTruthy();
    choose(a.person, "Grace Hopper");
    expect(check.matches(":disabled")).toBe(true);
    choose(a.action, "Add item");
    expect(check.matches(":disabled")).toBe(false);
  });

  it("asks about the person opened from the row, on the chosen board", () => {
    const { onCheck } = renderCheck({ kind: "idle" }, "u-grace");
    choose(a.action, "Add item");
    choose(a.object, "ERP rollout");
    fireEvent.click(screen.getByRole("button", { name: a.check }));
    expect(onCheck).toHaveBeenCalledWith({
      userId: "u-grace",
      action: "CreateItem",
      boardId: "b-erp",
    });
  });

  it("asks about the whole workspace when no board is chosen", () => {
    const { onCheck } = renderCheck({ kind: "idle" }, "u-alan");
    choose(a.action, "Open board");
    fireEvent.click(screen.getByRole("button", { name: a.check }));
    expect(onCheck).toHaveBeenCalledWith({
      userId: "u-alan",
      action: "ViewBoard",
      boardId: null,
    });
  });

  it("states the refusal, its sources, the steps in order with the deciding one, and how to change it", () => {
    renderCheck({
      kind: "done",
      question: { userId: "u-grace", action: "CreateItem", boardId: null },
      explanation: removed,
    });
    const result = screen.getByRole("article", { name: a.denied });
    expect(result.textContent).toContain(
      "Grace Hopper cannot “Add item” in Acme",
    );
    expect(result.textContent).toContain("Custom role: Internal audit");
    const steps = within(result)
      .getAllByRole("listitem")
      .filter((item) => item.closest("ol"));
    expect(steps).toHaveLength(4);
    expect(steps[3]?.getAttribute("aria-current")).toBe("step");
    expect(steps[3]?.textContent).toContain(a.decisive);
    expect(steps[3]?.textContent).toContain(a.step["role-removes"]);
    expect(result.textContent).toContain(a.hint["role-removes"]);
  });

  it("marks the last allowing step as deciding when allowed and gives no hint", () => {
    renderCheck({
      kind: "done",
      question: { userId: "u-alan", action: "ViewBoard", boardId: "b-erp" },
      explanation: {
        ...removed,
        allowed: true,
        customRoleName: null,
        sources: ["role-baseline", "board-membership"],
        steps: [
          { order: 1, code: "membership", outcome: "applies" },
          { order: 2, code: "baseline", outcome: "allows" },
          { order: 3, code: "board-membership", outcome: "allows" },
          { order: 4, code: "result", outcome: "allows" },
        ],
      },
    });
    const result = screen.getByRole("article", { name: a.allowed });
    expect(result.textContent).toContain(
      "Alan Turing can “Open board” in ERP rollout",
    );
    const current = result.querySelector('[aria-current="step"]');
    expect(current?.textContent).toContain(a.step["board-membership"]);
    for (const hint of Object.values(a.hint))
      expect(result.textContent).not.toContain(hint);
  });

  it("says when the person is no longer in the workspace", () => {
    renderCheck({ kind: "failed", gone: true });
    expect(screen.getByRole("alert").textContent).toBe(a.gone);
  });

  it("UC-GOV-E13 holds Check and says it is checking while the server answers", () => {
    renderCheck({ kind: "pending" }, "u-grace");
    const check = screen.getByRole("button", { name: a.checking });
    expect((check as HTMLButtonElement).disabled).toBe(true);
  });

  it("UC-GOV-E13 says the check did not run when the server failed", () => {
    renderCheck({ kind: "failed", gone: false });
    expect(screen.getByRole("alert").textContent).toBe(a.failed);
  });

  it("UC-GOV-E13 tells a person the server refused who may use the check", () => {
    renderCheck({ kind: "failed", gone: false, forbidden: true });
    expect(screen.getByRole("alert").textContent).toBe(a.forbidden);
    expect(screen.queryByText(a.failed)).toBeNull();
  });
});
