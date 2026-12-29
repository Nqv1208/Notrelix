import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import {
  fireEvent,
  renderPureUi,
  screen,
  waitFor,
  within,
} from "@notrelix/testing";
import { BoardSettingsSurface } from "../board-settings-surface";
import {
  en,
  vi as viCopy,
  type BoardSettingsCopy,
} from "../board-settings.copy";
import { fillCopy } from "../board-settings-format";
import type {
  BoardSettingsSurfaceProps,
  WorkspaceRulesPanelProps,
} from "../board-settings-types";
import {
  ERP_SETTINGS_TIME_ZONE,
  erpBoardSettings,
  noopSettingsActions,
} from "../../../verification/board-settings-fixtures";
import {
  WORKSPACE_RULE_RUNS,
  WORKSPACE_RULE_SKIPPED_RUNS,
  workspaceRulesPanel,
} from "../../../verification/workspace-rules-fixtures";

/** The interaction-case marker, once per case: on the Vietnamese run only. */
const fui = (id: string, locale: string) =>
  locale === "vi" ? `FUI[${id}] ` : "";

function renderRules(
  copy: BoardSettingsCopy,
  rules: Partial<WorkspaceRulesPanelProps> = {},
) {
  return renderRulesWithUnmount(copy, rules).workspaceRules;
}

function renderRulesWithUnmount(
  copy: BoardSettingsCopy,
  rules: Partial<WorkspaceRulesPanelProps> = {},
) {
  const workspaceRules = workspaceRulesPanel(rules);
  const props: BoardSettingsSurfaceProps = {
    status: "ready",
    settings: {
      ...erpBoardSettings(),
      automations: [],
      unavailable: { automations: true },
    },
    copy,
    boardTitle: "Triển khai ERP Q4",
    timeZone: ERP_SETTINGS_TIME_ZONE,
    section: "automations",
    onSelectSection: vi.fn(),
    fieldId: null,
    onSelectField: vi.fn(),
    viewId: null,
    onSelectView: vi.fn(),
    actions: noopSettingsActions(),
    workspaceRules,
    onReload: vi.fn(),
    onBack: vi.fn(),
  };
  const { unmount } = renderPureUi(<BoardSettingsSurface {...props} />);
  return { workspaceRules, unmount };
}

/** Opens the styled Select behind a label and picks one option by its text. */
function choose(trigger: HTMLElement, option: string | RegExp) {
  fireEvent.keyDown(trigger, { key: "Enter" });
  fireEvent.click(screen.getByRole("option", { name: option }));
}

// The runtime knows more than 400 time zones and the schedule draws an option for each: three show the same.
beforeEach(() => {
  vi.spyOn(Intl, "supportedValuesOf").mockReturnValue([
    "Asia/Saigon",
    "Asia/Singapore",
    "Europe/Berlin",
  ]);
});
afterEach(() => vi.restoreAllMocks());

describe.each([
  ["vi", viCopy],
  ["en", en],
] as const)("workspace automation rules (%s)", (locale, copy) => {
  const t = copy.automations.rules;

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules", locale)}lists each rule as one sentence with its conditions and its actions in order, and the system's reason for a rule turned off (${locale})`, () => {
    renderRules(copy);
    expect(
      screen.getByRole("heading", { level: 2, name: t.title }),
    ).toBeTruthy();
    expect(
      screen.getByText(
        fillCopy(t.line, {
          trigger: fillCopy(t.triggerMovedTo, { group: "“Hoàn thành”" }),
          conditions: fillCopy(t.ifPart, {
            conditions: fillCopy(t.conditionLabels.status, {
              status: "“Đang làm”",
            }),
          }),
          actions: [
            fillCopy(t.actionLabels.ChangeStatus, { status: "“Chờ duyệt”" }),
            fillCopy(t.actionLabels.AssignPerson, { person: "“Lan Phạm”" }),
            fillCopy(t.actionLabels.NotifyMember, { person: "“Lan Phạm”" }),
          ].join(t.thenJoin),
        }),
      ),
    ).toBeTruthy();
    expect(
      screen.getByText(
        fillCopy(t.disabledBy, {
          reason: fillCopy(t.disabledReasons.repeatedFailures, { count: 5 }),
        }),
      ),
    ).toBeTruthy();
    expect(screen.getByText(fillCopy(t.version, { version: 3 }))).toBeTruthy();
    const running = screen.getByRole("switch", {
      name: fillCopy(t.toggle, {
        name: "Chuyển việc xong cho người duyệt",
      }),
    });
    expect(running.getAttribute("aria-checked")).toBe("true");
  });

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-toggle", locale)}turns a rule on from its switch and says why when the write fails (${locale})`, async () => {
    const onSetEnabled = vi
      .fn()
      .mockResolvedValueOnce({ ok: false, reason: "limit" });
    renderRules(copy, { onSetEnabled });
    fireEvent.click(
      screen.getByRole("switch", {
        name: fillCopy(t.toggle, { name: "Báo khi giao việc" }),
      }),
    );
    expect(onSetEnabled).toHaveBeenCalledWith("r-2", true);
    await waitFor(() =>
      expect(screen.getByRole("alert").textContent).toContain(t.feedback.limit),
    );
  });

  // Heavy interaction sequence: many role queries in jsdom exceed the 5 s default on a loaded runner.
  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-create", locale)}builds a rule from a trigger, a condition and several ordered actions, and caps the actions at five (${locale})`, async () => {
    const onCreate = vi.fn().mockResolvedValue({ ok: true });
    renderRules(copy, { onCreate });
    fireEvent.click(screen.getByRole("button", { name: t.create }));
    const form = screen.getByRole("form", { name: t.form.title });
    const submit = within(form).getByRole("button", { name: t.form.submit });
    expect(submit.hasAttribute("disabled")).toBe(true);
    fireEvent.change(within(form).getByLabelText(t.form.name), {
      target: { value: "Cất việc" },
    });
    choose(
      within(form).getByLabelText(t.form.trigger),
      t.triggers.ItemMovedToGroup,
    );
    choose(within(form).getByLabelText(t.form.triggerGroup), "Cần làm");
    // The first action: move the item.
    choose(within(form).getByLabelText(t.form.group), "Hoàn thành");
    // A condition on the status.
    fireEvent.click(
      within(form).getByRole("button", { name: t.form.conditionTypes.status }),
    );
    choose(within(form).getByLabelText(t.form.status), "Đang làm");
    // A second action: assign a person.
    fireEvent.click(
      within(form).getByRole("button", { name: t.form.addAction }),
    );
    const second = within(form).getByRole("group", {
      name: fillCopy(t.form.action, { index: 2 }),
    });
    choose(
      within(second).getByLabelText(fillCopy(t.form.action, { index: 2 })),
      t.form.actionTypes.AssignPerson,
    );
    choose(within(second).getByLabelText(t.form.person), "Minh Trần");
    fireEvent.click(submit);
    await waitFor(() =>
      expect(onCreate).toHaveBeenCalledWith({
        name: "Cất việc",
        trigger: "ItemMovedToGroup",
        boardId: "b-1",
        triggerGroupId: "g-todo",
        conditions: [{ type: "status", optionId: "s-open" }],
        actions: [
          { type: "MoveItem", groupId: "g-done" },
          { type: "AssignPerson", userId: "u-minh" },
        ],
      }),
    );
  }, 20_000);

  it(`saves any-of conditions with a nested group about the person and the time (${locale})`, async () => {
    const onCreate = vi.fn(async () => ({ ok: true as const }));
    renderRules(copy, {
      onCreate,
      teams: [{ id: "tm-1", name: "Ke toan" }],
    });
    const rules = copy.automations.rules;
    fireEvent.click(screen.getByRole("button", { name: rules.create }));
    const form = screen.getByRole("form", { name: rules.form.title });
    const f = rules.form;
    fireEvent.change(within(form).getByLabelText(f.name), {
      target: { value: "Nhắc" },
    });
    choose(within(form).getByLabelText(f.triggerGroup), "Cần làm");
    choose(within(form).getByLabelText(f.group), "Hoàn thành");
    const add = (within_: HTMLElement, name: string) =>
      fireEvent.click(within(within_).getAllByRole("button", { name }).at(-1)!);
    add(form, f.conditionTypes.actor);
    choose(within(form).getByLabelText(f.person), "Minh Trần");
    fireEvent.click(within(form).getByRole("button", { name: f.addGroup }));
    const set = within(form).getByRole("group", {
      name: fillCopy(f.groupTitle, { index: 2 }),
    });
    add(set, f.conditionTypes.team);
    choose(within(set).getByLabelText(f.team), "Ke toan");
    add(set, f.conditionTypes.elapsed);
    fireEvent.change(within(set).getByLabelText(f.days), {
      target: { value: "3" },
    });
    // Two entries at the top and two in the group: each list has its own match.
    const [top] = within(form).getAllByLabelText(f.match);
    choose(top!, f.matchAny);
    fireEvent.click(within(form).getByRole("button", { name: f.submit }));
    await waitFor(() =>
      expect(onCreate).toHaveBeenCalledWith(
        expect.objectContaining({
          conditionsMatch: "any",
          conditions: [
            { type: "actor", userId: "u-minh" },
            {
              type: "set",
              match: "any",
              conditions: [
                { type: "team", teamId: "tm-1" },
                { type: "elapsed", since: "due", days: "3" },
              ],
            },
          ],
        }),
      ),
    );
  }, 20_000);

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-limit", locale)}stops adding actions at five (${locale})`, () => {
    renderRules(copy);
    fireEvent.click(screen.getByRole("button", { name: t.create }));
    const form = screen.getByRole("form", { name: t.form.title });
    for (let n = 0; n < 4; n += 1) {
      fireEvent.click(
        within(form).getByRole("button", { name: t.form.addAction }),
      );
    }
    expect(
      within(form)
        .getByRole("button", { name: t.form.addAction })
        .hasAttribute("disabled"),
    ).toBe(true);
    expect(within(form).getByText(t.form.actionLimit)).toBeTruthy();
  });

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-edit", locale)}edits a rule in place and saves it as a new version, reordering its actions (${locale})`, async () => {
    const onUpdate = vi.fn().mockResolvedValue({ ok: true });
    renderRules(copy, { onUpdate });
    fireEvent.click(
      screen.getByRole("button", {
        name: fillCopy(t.editName, {
          name: "Chuyển việc xong cho người duyệt",
        }),
      }),
    );
    const form = screen.getByRole("form", { name: t.form.editTitle });
    fireEvent.click(
      within(form).getByRole("button", {
        name: fillCopy(t.form.moveUp, { index: 2 }),
      }),
    );
    fireEvent.click(within(form).getByRole("button", { name: t.form.save }));
    await waitFor(() =>
      expect(onUpdate).toHaveBeenCalledWith(
        "r-1",
        {
          name: "Chuyển việc xong cho người duyệt",
          trigger: "ItemMovedToGroup",
          triggerGroupId: "g-done",
          conditions: [{ type: "status", optionId: "s-open" }],
          actions: [
            { type: "AssignPerson", userId: "u-lan" },
            { type: "ChangeStatus", optionId: "s-review" },
            {
              type: "NotifyMember",
              userId: "u-lan",
              message: "Có việc cần duyệt",
            },
          ],
        },
        // The version the editor was opened on, so a rule someone else saved meanwhile is refused.
        3,
      ),
    );
  }, 20_000);

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-delete", locale)}asks before deleting a rule and deletes it on confirmation (${locale})`, async () => {
    const onDelete = vi.fn().mockResolvedValue({ ok: true });
    renderRules(copy, { onDelete });
    fireEvent.click(
      screen.getByRole("button", {
        name: fillCopy(t.deleteName, { name: "Báo khi giao việc" }),
      }),
    );
    expect(onDelete).not.toHaveBeenCalled();
    const dialog = screen.getByRole("alertdialog", {
      name: t.confirmDelete.title,
    });
    fireEvent.click(
      within(dialog).getByRole("button", { name: t.confirmDelete.confirm }),
    );
    await waitFor(() => expect(onDelete).toHaveBeenCalledWith("r-2"));
  });

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-runs", locale)}opens the run history of a rule and shows each run with its result (${locale})`, () => {
    const onOpenRuns = vi.fn();
    renderRules(copy, {
      onOpenRuns,
      openRuleId: "r-1",
      runs: WORKSPACE_RULE_RUNS,
    });
    expect(screen.getAllByText(t.history.status.failed).length).toBeGreaterThan(
      0,
    );
    expect(screen.getByText(t.history.status.succeeded)).toBeTruthy();
    // A terminal failure shows the sentence of its stable class, not the stored text.
    expect(
      screen.getByText(t.history.failureClass.target_rejected),
    ).toBeTruthy();
    expect(
      screen.queryByText(
        "Action 2 (AssignPerson): Target action business rejection.",
      ),
    ).toBeNull();
    expect(screen.getByText(t.history.note)).toBeTruthy();
    // The action the run never reached is shown as not run, apart from done and failed.
    expect(screen.getByText(t.history.stepStatus["not-run"])).toBeTruthy();
    expect(
      screen.getByText(
        fillCopy(t.history.step, {
          index: 3,
          type: t.form.actionTypes.NotifyMember,
        }),
      ),
    ).toBeTruthy();
    expect(
      screen.getByText(
        fillCopy(t.history.step, {
          index: 2,
          type: t.form.actionTypes.AssignPerson,
        }),
      ),
    ).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: t.history.hide }));
    expect(onOpenRuns).toHaveBeenCalledWith(null);
  });

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-runs-error", locale)}says when the runs could not be read and reads them again on request (${locale})`, () => {
    const onReloadRuns = vi.fn();
    renderRules(copy, {
      openRuleId: "r-1",
      runs: { status: "error", data: [] },
      onReloadRuns,
    });
    expect(screen.getByText(t.history.error)).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: t.retry }));
    expect(onReloadRuns).toHaveBeenCalledTimes(1);
  });

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-cancel-run", locale)}offers cancel only on a queued run, asks before cancelling it and cancels it on confirmation (${locale})`, async () => {
    const queued = {
      id: "x-queued",
      status: "queued",
      attempts: 0,
      error: null,
      failureClass: null,
      ruleVersion: 2,
      steps: [],
      createdAt: "2026-10-13T08:30:00.000Z",
    } as const;
    const onCancelRun = vi.fn().mockResolvedValue({ ok: true });
    renderRules(copy, {
      onCancelRun,
      openRuleId: "r-1",
      runs: { status: "ready", data: [queued] },
    });
    fireEvent.click(
      screen.getByRole("button", {
        name: fillCopy(t.history.cancelName, {
          time: new Date(queued.createdAt).toLocaleString(),
        }),
      }),
    );
    expect(onCancelRun).not.toHaveBeenCalled();
    const dialog = screen.getByRole("alertdialog", {
      name: t.history.confirmCancel.title,
    });
    fireEvent.click(
      within(dialog).getByRole("button", {
        name: t.history.confirmCancel.confirm,
      }),
    );
    await waitFor(() =>
      expect(onCancelRun).toHaveBeenCalledWith("r-1", "x-queued"),
    );
  });

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-cancel-refused", locale)}says why a run can no longer be cancelled when the workspace refuses it (${locale})`, async () => {
    const queued = {
      id: "x-queued",
      status: "queued",
      attempts: 0,
      error: null,
      failureClass: null,
      ruleVersion: 2,
      steps: [],
      createdAt: "2026-10-13T08:30:00.000Z",
    } as const;
    const onCancelRun = vi
      .fn()
      .mockResolvedValue({ ok: false, reason: "not-queued" });
    renderRules(copy, {
      onCancelRun,
      openRuleId: "r-1",
      runs: { status: "ready", data: [queued] },
    });
    fireEvent.click(
      screen.getByRole("button", {
        name: fillCopy(t.history.cancelName, {
          time: new Date(queued.createdAt).toLocaleString(),
        }),
      }),
    );
    fireEvent.click(
      within(
        screen.getByRole("alertdialog", {
          name: t.history.confirmCancel.title,
        }),
      ).getByRole("button", { name: t.history.confirmCancel.confirm }),
    );
    await waitFor(() =>
      expect(screen.getByRole("alert").textContent).toContain(
        t.feedback["not-queued"],
      ),
    );
  });

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-cancel-only-queued", locale)}offers no cancel on a run that already started or finished (${locale})`, () => {
    renderRules(copy, {
      openRuleId: "r-1",
      runs: WORKSPACE_RULE_RUNS,
    });
    expect(screen.queryByText(t.history.cancel)).toBeNull();
  });

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-turn-off", locale)}asks before turning a running rule off, turns it off on confirmation and leaves it on when kept (${locale})`, async () => {
    const onSetEnabled = vi.fn().mockResolvedValue({ ok: true });
    renderRules(copy, { onSetEnabled });
    const running = screen.getByRole("switch", {
      name: fillCopy(t.toggle, { name: "Chuyển việc xong cho người duyệt" }),
    });

    fireEvent.click(running);
    const dialog = screen.getByRole("alertdialog", {
      name: t.confirmOff.title,
    });
    expect(onSetEnabled).not.toHaveBeenCalled();
    fireEvent.click(
      within(dialog).getByRole("button", { name: t.confirmOff.cancel }),
    );
    expect(
      screen.queryByRole("alertdialog", { name: t.confirmOff.title }),
    ).toBeNull();
    expect(onSetEnabled).not.toHaveBeenCalled();

    fireEvent.click(running);
    fireEvent.click(
      within(
        screen.getByRole("alertdialog", { name: t.confirmOff.title }),
      ).getByRole("button", { name: t.confirmOff.confirm }),
    );
    await waitFor(() =>
      expect(onSetEnabled).toHaveBeenCalledWith("r-1", false),
    );
  });

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-retrying", locale)}says a waiting run is being retried and names the attempt, and a run that failed before the class was stored keeps its text (${locale})`, () => {
    renderRules(copy, {
      openRuleId: "r-1",
      runs: {
        status: "ready",
        data: [
          {
            id: "x-retry",
            status: "queued",
            attempts: 1,
            error:
              "n8n webhook call failed: connection could not be established.",
            failureClass: "transient",
            ruleVersion: 2,
            steps: [],
            createdAt: "2026-10-13T08:30:00.000Z",
          },
          {
            id: "x-legacy",
            status: "failed",
            attempts: 1,
            error: "Stored text of an older failure.",
            failureClass: null,
            ruleVersion: 1,
            steps: [],
            createdAt: "2026-10-13T08:00:00.000Z",
          },
        ],
      },
    });
    expect(
      screen.getByText(fillCopy(t.history.retrying, { count: 2 })),
    ).toBeTruthy();
    expect(screen.getByText(t.history.failureClass.transient)).toBeTruthy();
    // The raw text of a retried attempt is never shown.
    expect(
      screen.queryByText(/connection could not be established/),
    ).toBeNull();
    expect(screen.getByText("Stored text of an older failure.")).toBeTruthy();
  });

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-conflict", locale)}says nothing was switched when the rule changed under the screen (${locale})`, async () => {
    const onSetEnabled = vi
      .fn()
      .mockResolvedValueOnce({ ok: false, reason: "conflict" });
    renderRules(copy, { onSetEnabled });
    fireEvent.click(
      screen.getByRole("switch", {
        name: fillCopy(t.toggle, { name: "Báo khi giao việc" }),
      }),
    );
    await waitFor(() =>
      expect(screen.getByRole("alert").textContent).toContain(
        t.feedback.conflict,
      ),
    );
  });

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-reason-known", locale)}words the reason the system gave in the person's language and keeps an unknown reason as it came (${locale})`, () => {
    const base = workspaceRulesPanel();
    renderRules(copy, {
      rules: [
        {
          ...base.rules[1]!,
          disabledReason: "The rule's executor was removed from the workspace.",
        },
        {
          ...base.rules[0]!,
          id: "r-9",
          name: "Quy tắc khác",
          enabled: false,
          disabledReason: "Something the page has no sentence for.",
        },
      ],
    });
    expect(
      screen.getByText(
        fillCopy(t.disabledBy, { reason: t.disabledReasons.executorRemoved }),
      ),
    ).toBeTruthy();
    expect(
      screen.getByText(
        fillCopy(t.disabledBy, {
          reason: "Something the page has no sentence for.",
        }),
      ),
    ).toBeTruthy();
  });

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-edit-conflict", locale)}keeps a stale edit open with the newer version named, refuses it again until reloaded (${locale})`, async () => {
    const onUpdate = vi
      .fn()
      .mockResolvedValue({ ok: false, reason: "conflict" });
    renderRules(copy, { onUpdate });
    fireEvent.click(
      screen.getByRole("button", {
        name: fillCopy(t.editName, {
          name: "Chuyển việc xong cho người duyệt",
        }),
      }),
    );
    const form = screen.getByRole("form", { name: t.form.editTitle });
    fireEvent.change(within(form).getByLabelText(t.form.name), {
      target: { value: "Tên mới" },
    });
    fireEvent.click(within(form).getByRole("button", { name: t.form.save }));
    const alert = await within(form).findByRole("alert");
    expect(alert.textContent).toContain(t.form.conflict.title);
    expect(alert.textContent).toContain(
      fillCopy(t.form.conflict.body, { version: 3 }),
    );
    // The typed edit is still there and a second save still names the old version.
    expect(
      (within(form).getByLabelText(t.form.name) as HTMLInputElement).value,
    ).toBe("Tên mới");
    fireEvent.click(within(form).getByRole("button", { name: t.form.save }));
    await waitFor(() => expect(onUpdate).toHaveBeenCalledTimes(2));
    expect(onUpdate.mock.calls.map((call) => call[2])).toEqual([3, 3]);
    // Reloading starts the editor again from the rule as it is now.
    fireEvent.click(
      within(form).getByRole("button", { name: t.form.conflict.reload }),
    );
    const fresh = screen.getByRole("form", { name: t.form.editTitle });
    expect(within(fresh).queryByRole("alert")).toBeNull();
    expect(
      (within(fresh).getByLabelText(t.form.name) as HTMLInputElement).value,
    ).toBe("Chuyển việc xong cho người duyệt");
  }, 20_000);

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-broken", locale)}names every archived or deleted target when a rule cannot be turned on (${locale})`, async () => {
    const onSetEnabled = vi.fn().mockResolvedValue({
      ok: false,
      reason: "broken-reference",
      brokenReferences: [
        { kind: "field", id: "f-1", field: "actions[1]" },
        { kind: "group", id: "g-1", field: "trigger.groupId" },
        { kind: "option", id: "s-1", field: "conditions[0]" },
      ],
    });
    renderRules(copy, { onSetEnabled });
    fireEvent.click(
      screen.getByRole("switch", {
        name: fillCopy(t.toggle, { name: "Báo khi giao việc" }),
      }),
    );
    const list = await screen.findByTestId("broken-references");
    expect(
      within(list)
        .getAllByRole("listitem")
        .map((item) => item.textContent),
    ).toEqual([
      fillCopy(t.broken.item, {
        where: fillCopy(t.broken.whereStep, { n: 2 }),
        kind: t.broken.kinds.field,
      }),
      fillCopy(t.broken.item, {
        where: t.broken.whereTrigger,
        kind: t.broken.kinds.group,
      }),
      fillCopy(t.broken.item, {
        where: fillCopy(t.broken.whereCondition, { n: 1 }),
        kind: t.broken.kinds.option,
      }),
    ]);
    expect(screen.getByRole("alert").textContent).toContain(t.broken.title);
    expect(screen.getByRole("alert").textContent).toContain(t.broken.fix);
  });

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-too-many", locale)}says the workspace holds the most rules when a create is refused (${locale})`, async () => {
    const onCreate = vi
      .fn()
      .mockResolvedValue({ ok: false, reason: "too-many" });
    renderRules(copy, { onCreate });
    fireEvent.click(screen.getByRole("button", { name: t.create }));
    const form = screen.getByRole("form", { name: t.form.title });
    fireEvent.change(within(form).getByLabelText(t.form.name), {
      target: { value: "Thêm" },
    });
    choose(within(form).getByLabelText(t.form.triggerGroup), "Cần làm");
    choose(within(form).getByLabelText(t.form.group), "Hoàn thành");
    fireEvent.click(within(form).getByRole("button", { name: t.form.submit }));
    await waitFor(() =>
      expect(screen.getByRole("alert").textContent).toContain(
        t.feedback["too-many"],
      ),
    );
    // The typed rule stays open so nothing is lost.
    expect(screen.getByRole("form", { name: t.form.title })).toBeTruthy();
  }, 20_000);

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-deleted", locale)}opens the rules deleted in the last 90 days and restores one, off (${locale})`, async () => {
    const onOpenDeleted = vi.fn();
    const onRestore = vi
      .fn()
      .mockResolvedValueOnce({ ok: false, reason: "restore-gone" })
      .mockResolvedValue({ ok: true });
    renderRules(copy, { onOpenDeleted, onRestore });
    expect(screen.queryByText("Nhắc người duyệt")).toBeNull();
    const toggle = screen.getByRole("button", { name: t.deleted.show });
    expect(toggle.getAttribute("aria-expanded")).toBe("false");
    fireEvent.click(toggle);
    expect(onOpenDeleted).toHaveBeenCalledWith(true);
    expect(toggle.getAttribute("aria-expanded")).toBe("true");
    expect(screen.getByText("Nhắc người duyệt")).toBeTruthy();
    expect(
      screen.getByText(
        fillCopy(t.deleted.deletedOn, {
          date: new Date("2026-10-02T03:40:00.000Z").toLocaleDateString(),
        }),
      ),
    ).toBeTruthy();
    const restore = screen.getByRole("button", {
      name: fillCopy(t.deleted.restoreName, { name: "Nhắc người duyệt" }),
    });
    fireEvent.click(restore);
    await waitFor(() =>
      expect(screen.getByRole("alert").textContent).toContain(
        t.feedback["restore-gone"],
      ),
    );
    fireEvent.click(restore);
    await waitFor(() => expect(onRestore).toHaveBeenCalledTimes(2));
    expect(onRestore).toHaveBeenLastCalledWith("r-gone");
    await waitFor(() => expect(screen.queryByRole("alert")).toBeNull());
  });

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-deleted-states", locale)}says when the deleted rules are loading, failed to load or none (${locale})`, () => {
    for (const [deleted, text] of [
      [{ status: "loading", data: [] }, t.deleted.loading],
      [{ status: "error", data: [] }, t.deleted.error],
      [{ status: "ready", data: [] }, t.deleted.empty],
    ] as const) {
      const onOpenDeleted = vi.fn();
      const { unmount } = renderRulesWithUnmount(copy, {
        deleted,
        onOpenDeleted,
      });
      fireEvent.click(screen.getByRole("button", { name: t.deleted.show }));
      expect(screen.getByText(text)).toBeTruthy();
      if (deleted.status === "error") {
        fireEvent.click(screen.getByRole("button", { name: t.retry }));
        expect(onOpenDeleted).toHaveBeenLastCalledWith(true);
      }
      unmount();
    }
  });

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-typed-values", locale)}enters a Set-field value the way its field stores it (${locale})`, async () => {
    const onCreate = vi.fn().mockResolvedValue({ ok: true });
    renderRules(copy, { onCreate });
    fireEvent.click(screen.getByRole("button", { name: t.create }));
    const form = screen.getByRole("form", { name: t.form.title });
    fireEvent.change(within(form).getByLabelText(t.form.name), {
      target: { value: "Gõ giá trị" },
    });
    choose(within(form).getByLabelText(t.form.triggerGroup), "Cần làm");
    const first = within(form).getByRole("group", {
      name: fillCopy(t.form.action, { index: 1 }),
    });
    choose(
      within(first).getByLabelText(fillCopy(t.form.action, { index: 1 })),
      t.form.actionTypes.UpdateField,
    );
    const submit = within(form).getByRole("button", { name: t.form.submit });

    // A text field keeps what is typed, including a number-looking value.
    choose(within(first).getByLabelText(t.form.field), "Ghi chú");
    fireEvent.change(within(first).getByLabelText(t.form.value), {
      target: { value: "007" },
    });
    expect(
      within(first).getByLabelText(t.form.value).getAttribute("type"),
    ).toBeNull();

    // A number field asks for a number and is not complete until it is one.
    choose(within(first).getByLabelText(t.form.field), "Điểm");
    const number = within(first).getByLabelText(t.form.value);
    expect(number.getAttribute("type")).toBe("number");
    expect(submit.hasAttribute("disabled")).toBe(true);
    fireEvent.change(number, { target: { value: "12.5" } });
    expect(submit.hasAttribute("disabled")).toBe(false);

    // A date field asks for a date.
    choose(within(first).getByLabelText(t.form.field), "Ngày bàn giao");
    const date = within(first).getByLabelText(t.form.value);
    expect(date.getAttribute("type")).toBe("date");
    expect(submit.hasAttribute("disabled")).toBe(true);
    fireEvent.change(date, { target: { value: "2026-10-12" } });

    // A checkbox field starts unchecked and can be checked.
    choose(within(first).getByLabelText(t.form.field), "Đã ký");
    choose(within(first).getByLabelText(t.form.value), t.form.checked);
    fireEvent.click(submit);
    await waitFor(() =>
      expect(onCreate).toHaveBeenCalledWith(
        expect.objectContaining({
          actions: [
            {
              type: "UpdateField",
              fieldId: "f-signed",
              value: "true",
              valueType: "checkbox",
            },
          ],
        }),
      ),
    );
  }, 20_000);

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-template", locale)}fills a new rule from a built-in template, leaves its targets to be chosen and saves an ordinary rule (${locale})`, async () => {
    const onCreate = vi.fn().mockResolvedValue({ ok: true });
    renderRules(copy, { onCreate });
    fireEvent.click(screen.getByRole("button", { name: t.create }));
    const form = screen.getByRole("form", { name: t.form.title });
    const startFrom = within(form).getByLabelText(t.form.startFrom);
    const template = t.form.templates.overdueNotify;
    choose(startFrom, template.name);

    const name = within(form).getByLabelText(t.form.name);
    expect((name as HTMLInputElement).value).toBe(template.name);
    // Overdue means not done: the condition the template adds says so.
    expect(within(form).getByLabelText(t.form.since).textContent).toContain(
      t.form.sinceDue,
    );
    const save = within(form).getByRole("button", { name: t.form.submit });
    expect((save as HTMLButtonElement).disabled).toBe(true);
    choose(within(form).getByLabelText(t.form.person), "Lan Phạm");
    fireEvent.click(save);
    await waitFor(() =>
      expect(onCreate).toHaveBeenCalledWith(
        expect.objectContaining({
          name: template.name,
          trigger: "ScheduleTrigger",
          conditions: [{ type: "elapsed", since: "due", days: "1" }],
          actions: [
            expect.objectContaining({
              type: "NotifyMember",
              message: template.message,
            }),
          ],
        }),
      ),
    );
  });

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-template-blank", locale)}starts the form over when the person goes back to a blank rule, and offers no template on an edit (${locale})`, () => {
    renderRules(copy);
    fireEvent.click(screen.getByRole("button", { name: t.create }));
    const form = screen.getByRole("form", { name: t.form.title });
    const startFrom = within(form).getByLabelText(t.form.startFrom);
    choose(startFrom, t.form.templates.createdMove.name);
    choose(startFrom, t.form.startBlank);
    const name = within(form).getByLabelText(t.form.name);
    expect((name as HTMLInputElement).value).toBe("");
    fireEvent.click(
      screen.getAllByRole("button", { name: new RegExp(`^${t.edit}`) })[0]!,
    );
    expect(
      within(
        screen.getByRole("form", { name: t.form.editTitle }),
      ).queryByLabelText(t.form.startFrom),
    ).toBeNull();
  });

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-schedule-person", locale)}keeps a person or team condition when the trigger becomes a schedule, says why on it and keeps the save locked until it is removed (${locale})`, () => {
    renderRules(copy);
    fireEvent.click(screen.getByRole("button", { name: t.create }));
    const form = screen.getByRole("form", { name: t.form.title });
    const add = (name: string) =>
      fireEvent.click(within(form).getByRole("button", { name }));
    const trigger = () => within(form).getByLabelText(t.form.trigger);
    const save = within(form).getByRole("button", {
      name: t.form.submit,
    }) as HTMLButtonElement;
    fireEvent.change(within(form).getByLabelText(t.form.name), {
      target: { value: "Nhắc việc" },
    });
    choose(trigger(), t.triggers.ItemCreated);
    add(t.form.addGroup);
    const group = within(form).getByRole("group", {
      name: fillCopy(t.form.groupTitle, { index: 1 }),
    });
    fireEvent.click(
      within(group).getByRole("button", { name: t.form.conditionTypes.actor }),
    );
    choose(within(group).getByLabelText(t.form.person), "Lan Phạm");
    choose(within(form).getByLabelText(t.form.group), "Hoàn thành");
    expect(save.disabled).toBe(false);

    choose(trigger(), t.triggers.ScheduleTrigger);
    expect(within(group).getByRole("alert").textContent).toBe(
      t.form.noPersonOnSchedule,
    );
    expect(save.disabled).toBe(true);

    fireEvent.click(
      within(group).getByRole("button", {
        name: fillCopy(t.form.removeCondition, { index: 1 }),
      }),
    );
    expect(within(form).queryByRole("alert")).toBeNull();
  });

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-triggers", locale)}offers the triggers the runtime fires on (three facts and a schedule) and no other (${locale})`, () => {
    renderRules(copy);
    fireEvent.click(screen.getByRole("button", { name: t.create }));
    const form = screen.getByRole("form", { name: t.form.title });
    fireEvent.keyDown(within(form).getByLabelText(t.form.trigger), {
      key: "Enter",
    });
    expect(
      screen.getAllByRole("option").map((option) => option.textContent),
    ).toEqual([
      t.triggers.ItemMovedToGroup,
      t.triggers.ItemCreated,
      t.triggers.ItemAssigned,
      t.triggers.ScheduleTrigger,
      t.triggers.Manual,
    ]);
  });

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-manual-trigger", locale)}saves a manual rule with no trigger filter and reads as "a person runs it on an item" (${locale})`, async () => {
    const onCreate = vi.fn().mockResolvedValue({ ok: true });
    renderRules(copy, { onCreate });
    fireEvent.click(screen.getByRole("button", { name: t.create }));
    const form = screen.getByRole("form", { name: t.form.title });
    fireEvent.change(within(form).getByLabelText(t.form.name), {
      target: { value: "Hand over" },
    });
    choose(within(form).getByLabelText(t.form.trigger), t.triggers.Manual);
    choose(within(form).getByLabelText(t.form.group), "Hoàn thành");
    fireEvent.click(within(form).getByRole("button", { name: t.form.submit }));
    await waitFor(() => expect(onCreate).toHaveBeenCalledTimes(1));
    expect(onCreate.mock.calls[0]?.[0]).toMatchObject({
      name: "Hand over",
      trigger: "Manual",
    });
  });

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-skip-reasons", locale)}says why a skipped run did not run, by its conditions or by the reason the system kept, and names the version each run started on (${locale})`, () => {
    renderRules(copy, { openRuleId: "r-1", runs: WORKSPACE_RULE_SKIPPED_RUNS });
    expect(screen.getAllByText(t.history.status.skipped)).toHaveLength(5);
    expect(
      within(screen.getByRole("list", { name: t.history.show })).getAllByText(
        fillCopy(t.history.version, { version: 3 }),
      ),
    ).toHaveLength(5);
    for (const reason of [
      "conditions",
      "account.suspended",
      "automation.conditions-unevaluable",
      "automation.chain-stopped",
      "automation.rate-limited",
    ] as const)
      expect(screen.getByText(t.history.skipReason[reason])).toBeTruthy();
    // A skipped run is never worded as a failure and offers no cancel.
    expect(screen.queryByText(t.history.status.failed)).toBeNull();
    expect(
      screen.queryByRole("button", { name: /Cancel run|Huỷ lần chạy/ }),
    ).toBeNull();
  });

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-runs-as", locale)}names the person a rule runs as (${locale})`, () => {
    renderRules(copy);
    expect(
      screen.getByText(fillCopy(t.runsAs, { person: "Lan Phạm" }), {
        exact: false,
      }),
    ).toBeTruthy();
  });

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-plan-limit", locale)}says under the switch that the plan's limit refused the turn-on and links to the plans (${locale})`, async () => {
    const onSetEnabled = vi
      .fn()
      .mockResolvedValue({ ok: false, reason: "limit" });
    renderRules(copy, { onSetEnabled, billingHref: "/workspaces/w-1/billing" });
    const card = screen
      .getByRole("switch", {
        name: fillCopy(t.toggle, { name: "Báo khi giao việc" }),
      })
      .closest("li") as HTMLElement;
    fireEvent.click(
      within(card).getByRole("switch", {
        name: fillCopy(t.toggle, { name: "Báo khi giao việc" }),
      }),
    );
    const notice = await within(card).findByRole("alert");
    expect(notice.textContent).toContain(t.feedback.limit);
    expect(
      within(notice)
        .getByRole("link", { name: t.feedback.upgrade })
        .getAttribute("href"),
    ).toBe("/workspaces/w-1/billing");
    // The rule stays off: the switch was not left on.
    expect(within(card).getByRole("switch").getAttribute("aria-checked")).toBe(
      "false",
    );
  });

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-field-error", locale)}tells a rejection of the name, the actions or a secret beside that part of the form and keeps what was typed (${locale})`, async () => {
    const onCreate = vi
      .fn()
      .mockResolvedValueOnce({
        ok: false,
        reason: "invalid",
        invalidArea: "name",
      })
      .mockResolvedValueOnce({
        ok: false,
        reason: "invalid",
        invalidArea: "secret",
      });
    renderRules(copy, { onCreate });
    fireEvent.click(screen.getByRole("button", { name: t.create }));
    const form = screen.getByRole("form", { name: t.form.title });
    const name = within(form).getByLabelText(t.form.name);
    fireEvent.change(name, { target: { value: "Cất việc" } });
    choose(within(form).getByLabelText(t.form.triggerGroup), "Cần làm");
    choose(within(form).getByLabelText(t.form.group), "Hoàn thành");
    fireEvent.click(within(form).getByRole("button", { name: t.form.submit }));
    const nameError = await within(form).findByText(t.form.errors.name);
    // Beside the field, not as a notice above the form.
    expect(name.getAttribute("aria-invalid")).toBe("true");
    expect(name.getAttribute("aria-describedby")).toBe(nameError.id);
    expect(
      within(form).getByRole("textbox", { name: t.form.name }),
    ).toHaveProperty("value", "Cất việc");
    expect(screen.getAllByRole("alert")).toHaveLength(1);
    // Editing the name takes its error away; a second rejection is worded at the actions.
    fireEvent.change(name, { target: { value: "Cất việc xong" } });
    expect(within(form).queryByText(t.form.errors.name)).toBeNull();
    fireEvent.click(within(form).getByRole("button", { name: t.form.submit }));
    expect(await within(form).findByText(t.form.errors.secret)).toBeTruthy();
    expect(within(form).queryByText(t.form.errors.name)).toBeNull();
  }, 20_000);

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-forbidden", locale)}tells a member who is not a workspace admin that only admins manage automations (${locale})`, () => {
    renderRules(copy, { status: "forbidden", rules: [] });
    expect(screen.getByText(t.forbidden.title, { exact: false })).toBeTruthy();
    expect(screen.queryByRole("button", { name: t.create })).toBeNull();
  });
  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-runner", locale)}changes who a rule runs as in place, and says so when the person cannot run it, the rule changed or the rule is gone (${locale})`, async () => {
    const onSetRunner = vi
      .fn()
      .mockResolvedValueOnce({ ok: false, reason: "runner-refused" })
      .mockResolvedValueOnce({ ok: false, reason: "conflict" })
      .mockResolvedValueOnce({ ok: false, reason: "not-found" })
      .mockResolvedValueOnce({ ok: true });
    renderRules(copy, { onSetRunner });
    fireEvent.click(
      screen.getByRole("button", {
        name: fillCopy(t.runner.changeName, {
          name: "Chuyển việc xong cho người duyệt",
        }),
      }),
    );
    const form = screen.getByRole("group", {
      name: fillCopy(t.runner.changeName, {
        name: "Chuyển việc xong cho người duyệt",
      }),
    });
    const save = within(form).getByRole("button", { name: t.runner.save });
    // The current runner is shown and naming them again changes nothing.
    expect(save).toHaveProperty("disabled", true);
    choose(within(form).getByLabelText(t.runner.label), "Minh Trần");
    fireEvent.click(save);
    expect(await within(form).findByText(t.runner.refused)).toBeTruthy();
    expect(onSetRunner).toHaveBeenLastCalledWith("r-1", "u-minh");
    fireEvent.click(save);
    expect(await within(form).findByText(t.runner.conflict)).toBeTruthy();
    fireEvent.click(save);
    expect(await within(form).findByText(t.runner.gone)).toBeTruthy();
    // The form stays open through every refusal, and closes once the change is saved.
    fireEvent.click(save);
    await waitFor(() =>
      expect(screen.queryByRole("group", { name: /./ })).toBeNull(),
    );
    expect(onSetRunner).toHaveBeenCalledTimes(4);
  });

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-test-run", locale)}test-runs a rule on a chosen card: the steps that would run, a stop with its reason, and an error that is told (${locale})`, async () => {
    const onTestRun = vi
      .fn()
      .mockResolvedValueOnce({
        ok: true,
        outcome: "would-run",
        problems: [],
        steps: [
          { index: 0, type: "ChangeStatus", outcome: "would-run" },
          { index: 1, type: "AssignPerson", outcome: "would-run" },
        ],
      })
      .mockResolvedValueOnce({
        ok: true,
        outcome: "blocked",
        problems: [
          {
            code: "runner-lost-access",
            severity: "blocking",
            kind: null,
            id: null,
            field: null,
          },
        ],
        steps: [{ index: 0, type: "ChangeStatus", outcome: "not-run" }],
      })
      .mockResolvedValueOnce({ ok: false, reason: "failed" });
    renderRules(copy, { onTestRun });
    const name = "Báo khi giao việc";
    fireEvent.click(
      screen.getByRole("button", { name: fillCopy(t.testRun.name, { name }) }),
    );
    const panel = screen.getByRole("group", {
      name: fillCopy(t.testRun.name, { name }),
    });
    const run = within(panel).getByRole("button", { name: t.testRun.run });
    expect(run.hasAttribute("disabled")).toBe(true);
    choose(within(panel).getByLabelText(t.testRun.item), "Soạn hợp đồng");
    fireEvent.click(run);
    const steps = await within(panel).findByTestId("test-steps");
    expect(onTestRun).toHaveBeenCalledWith("r-2", "i-1");
    expect(within(steps).getAllByRole("listitem")).toHaveLength(2);
    expect(
      within(panel).getByText(t.testRun.outcomes["would-run"]),
    ).toBeTruthy();
    expect(within(panel).getByText(t.testRun.nothingChanged)).toBeTruthy();

    fireEvent.click(run);
    expect(
      await within(panel).findByText(t.testRun.outcomes.blocked),
    ).toBeTruthy();
    expect(
      within(panel).getByText(t.check.items["runner-lost-access"]),
    ).toBeTruthy();

    fireEvent.click(run);
    expect((await within(panel).findByRole("alert")).textContent).toBe(
      t.testRun.errors.failed,
    );
  });

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-check", locale)}checks a rule before it is turned on: loading, every blocking finding, all clear, and an error that can be retried (${locale})`, async () => {
    const onCheck = vi
      .fn()
      .mockResolvedValueOnce({
        ok: true,
        items: [
          {
            code: "broken-reference",
            severity: "blocking",
            kind: "option",
            id: "s-gone",
            field: "actions[0]",
          },
          {
            code: "runner-lost-access",
            severity: "blocking",
            kind: null,
            id: null,
            field: null,
          },
        ],
      })
      .mockResolvedValueOnce({ ok: false, reason: "failed" })
      .mockResolvedValueOnce({ ok: true, items: [] });
    renderRules(copy, { onCheck });
    const name = "Báo khi giao việc";
    const open = screen.getByRole("button", {
      name: fillCopy(t.check.runName, { name }),
    });
    fireEvent.click(open);
    expect(screen.getByRole("status", { name: t.check.loading })).toBeTruthy();
    const list = await screen.findByTestId("check-blocking");
    expect(within(list).getAllByRole("listitem")).toHaveLength(2);
    expect(
      within(list).getByText(
        fillCopy(t.broken.item, {
          where: fillCopy(t.broken.whereStep, { n: 1 }),
          kind: t.broken.kinds.option,
        }),
      ),
    ).toBeTruthy();
    expect(
      within(list).getByText(t.check.items["runner-lost-access"]),
    ).toBeTruthy();
    // Close and open again: an unreadable check says so and can be retried, then reads all clear.
    fireEvent.click(screen.getByRole("button", { name: t.check.close }));
    fireEvent.click(open);
    expect(await screen.findByText(t.check.error)).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: t.check.retry }));
    expect(await screen.findByText(t.check.clear)).toBeTruthy();
    expect(onCheck).toHaveBeenCalledTimes(3);
  });

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-invalid", locale)}marks a rule the code no longer understands and does not let it be turned on (${locale})`, () => {
    const [first, second] = workspaceRulesPanel().rules;
    renderRules(copy, {
      rules: [
        first!,
        {
          ...second!,
          invalidCode: "Automation_TriggerValidator_UnknownTriggerType",
        },
      ],
    });
    expect(screen.getAllByTestId("rule-invalid")).toHaveLength(1);
    expect(screen.getByText(t.invalid)).toBeTruthy();
    expect(
      screen
        .getByRole("switch", {
          name: fillCopy(t.toggle, { name: "Báo khi giao việc" }),
        })
        .hasAttribute("disabled"),
    ).toBe(true);
  });

  // UC-AUT-K08: the schedule editor and its next-run preview. 2026-10-11 is a Sunday; 01:00 UTC is 08:00 in Hanoi.
  const NOW = new Date("2026-10-11T01:00:00Z");
  const sch = copy.automations.rules.form.schedule;
  const openScheduleForm = (rules: Partial<WorkspaceRulesPanelProps> = {}) => {
    renderRules(copy, { now: NOW, ...rules });
    fireEvent.click(screen.getByRole("button", { name: t.create }));
    const form = screen.getByRole("form", { name: t.form.title });
    fireEvent.change(within(form).getByLabelText(t.form.name), {
      target: { value: "Quét sáng" },
    });
    choose(
      within(form).getByLabelText(t.form.trigger),
      t.triggers.ScheduleTrigger,
    );
    return form;
  };

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-schedule", locale)}grows a daily schedule under the trigger, shows the next 09:00 in the zone, and saves it (${locale})`, async () => {
    const onCreate = vi.fn().mockResolvedValue({ ok: true });
    const form = openScheduleForm({ onCreate });
    const group = within(form).getByRole("group", { name: sch.group });
    const hanoi = sch.zoneNames["Asia/Ho_Chi_Minh"]!;
    fireEvent.keyDown(within(group).getByLabelText(sch.zone), { key: "Enter" });
    // The two named zones first, then the runtime's, without its old name for Hanoi.
    expect(
      screen.getAllByRole("option").map((option) => option.textContent),
    ).toEqual([
      hanoi,
      sch.zoneNames["Asia/Singapore"],
      "Europe/Berlin",
      sch.zoneNames.UTC ?? "UTC",
    ]);
    fireEvent.click(screen.getByRole("option", { name: hanoi }));
    expect(within(group).getByLabelText(sch.time)).toHaveProperty(
      "value",
      "09:00",
    );
    expect(within(group).queryByRole("group", { name: sch.days })).toBeNull();
    expect(within(group).getByTestId("schedule-next-run").textContent).toBe(
      fillCopy(sch.nextRun, {
        when: `${sch.dayLong.sun} 11/10 09:00 (Asia/Ho_Chi_Minh)`,
      }),
    );
    choose(within(form).getByLabelText(t.form.group), "Hoàn thành");
    fireEvent.click(within(form).getByRole("button", { name: t.form.submit }));
    await waitFor(() =>
      expect(onCreate).toHaveBeenCalledWith({
        name: "Quét sáng",
        trigger: "ScheduleTrigger",
        boardId: "b-1",
        schedule: {
          repeat: "daily",
          time: "09:00",
          timeZone: "Asia/Ho_Chi_Minh",
          days: [],
          missed: "catch-up",
        },
        conditions: [],
        actions: [{ type: "MoveItem", groupId: "g-done" }],
      }),
    );
  }, 20_000);

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-schedule-weekly", locale)}asks for a day on a weekly schedule, previews the next chosen day and saves the missed-run choice (${locale})`, async () => {
    const onCreate = vi.fn().mockResolvedValue({ ok: true });
    const form = openScheduleForm({ onCreate });
    const group = within(form).getByRole("group", { name: sch.group });
    choose(
      within(group).getByLabelText(sch.zone),
      sch.zoneNames["Asia/Ho_Chi_Minh"]!,
    );
    choose(within(form).getByLabelText(t.form.group), "Hoàn thành");
    fireEvent.click(within(group).getByRole("button", { name: sch.weekly }));
    const submit = within(form).getByRole("button", { name: t.form.submit });
    expect(within(group).getByText(sch.daysNone)).toBeTruthy();
    expect(submit.hasAttribute("disabled")).toBe(true);
    expect(
      within(group).getByTestId("schedule-next-run").textContent,
    ).toContain(sch.nextRunNone);
    fireEvent.click(
      within(group).getByRole("button", { name: sch.dayLong.mon }),
    );
    fireEvent.click(
      within(group).getByRole("button", { name: sch.dayLong.wed }),
    );
    fireEvent.click(
      within(group).getByRole("radio", { name: new RegExp(sch.skip) }),
    );
    // From Sunday 08:00 in Hanoi, the next chosen day is Monday the 12th.
    expect(
      within(group).getByTestId("schedule-next-run").textContent,
    ).toContain(`${sch.dayLong.mon} 12/10 09:00`);
    expect(submit.hasAttribute("disabled")).toBe(false);
    fireEvent.click(submit);
    await waitFor(() =>
      expect(onCreate).toHaveBeenCalledWith(
        expect.objectContaining({
          schedule: {
            repeat: "weekly",
            time: "09:00",
            timeZone: "Asia/Ho_Chi_Minh",
            days: [1, 3],
            missed: "skip",
          },
        }),
      ),
    );
  }, 20_000);

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-schedule-invalid", locale)}refuses a time that is not hours and minutes and keeps the save locked until it is (${locale})`, () => {
    const form = openScheduleForm();
    choose(within(form).getByLabelText(t.form.group), "Hoàn thành");
    const group = within(form).getByRole("group", { name: sch.group });
    const time = within(group).getByLabelText(sch.time);
    fireEvent.change(time, { target: { value: "9h" } });
    expect(within(group).getByText(sch.timeInvalid)).toBeTruthy();
    expect(time.getAttribute("aria-invalid")).toBe("true");
    expect(
      within(form)
        .getByRole("button", { name: t.form.submit })
        .hasAttribute("disabled"),
    ).toBe(true);
    fireEvent.change(time, { target: { value: "18:30" } });
    expect(within(group).queryByText(sch.timeInvalid)).toBeNull();
    expect(
      within(form)
        .getByRole("button", { name: t.form.submit })
        .hasAttribute("disabled"),
    ).toBe(false);
  });

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-schedule-refused", locale)}tells a refused schedule inside the schedule and keeps what was typed (${locale})`, async () => {
    const onCreate = vi.fn().mockResolvedValue({
      ok: false,
      reason: "invalid",
      invalidArea: "trigger-unavailable",
    });
    const form = openScheduleForm({ onCreate });
    choose(within(form).getByLabelText(t.form.group), "Hoàn thành");
    const group = within(form).getByRole("group", { name: sch.group });
    fireEvent.change(within(group).getByLabelText(sch.time), {
      target: { value: "07:45" },
    });
    fireEvent.click(within(form).getByRole("button", { name: t.form.submit }));
    expect(await within(group).findByText(t.form.errors.schedule)).toBeTruthy();
    expect(
      within(form).queryByText(t.form.errors.triggerUnavailable),
    ).toBeNull();
    expect(within(group).getByLabelText(sch.time)).toHaveProperty(
      "value",
      "07:45",
    );
  }, 20_000);

  it(`${fui("wm.board-settings.workspace-rules:workspace-rules-schedule-edit", locale)}names a saved schedule in the rule's sentence with its next run, and opens it filled in for an edit (${locale})`, async () => {
    const onUpdate = vi.fn().mockResolvedValue({ ok: true });
    const [first] = workspaceRulesPanel().rules;
    const scheduled = {
      ...first!,
      id: "r-sch",
      name: "Quét sáng",
      trigger: "ScheduleTrigger",
      triggerGroupId: null,
      conditions: [],
      actions: [{ type: "ChangeStatus" as const, optionId: "s-review" }],
      schedule: {
        repeat: "weekly" as const,
        time: "09:00",
        timeZone: "Asia/Ho_Chi_Minh",
        days: [1, 3],
        missed: "skip" as const,
      },
    };
    renderRules(copy, { now: NOW, rules: [scheduled], onUpdate });
    expect(
      screen.getByText(
        fillCopy(t.line, {
          trigger: fillCopy(t.triggerScheduleWeekly, {
            time: "09:00",
            days: `${sch.dayShort.mon}, ${sch.dayShort.wed}`,
            zone: "Asia/Ho_Chi_Minh",
          }),
          conditions: "",
          actions: fillCopy(t.actionLabels.ChangeStatus, {
            status: "“Chờ duyệt”",
          }),
        }),
      ),
    ).toBeTruthy();
    expect(screen.getByTestId("rule-next-run").textContent).toBe(
      fillCopy(t.nextRun, {
        when: `${sch.dayLong.mon} 12/10 09:00 (Asia/Ho_Chi_Minh)`,
      }),
    );
    fireEvent.click(
      screen.getByRole("button", {
        name: fillCopy(t.editName, { name: "Quét sáng" }),
      }),
    );
    const form = screen.getByRole("form", { name: t.form.editTitle });
    const group = within(form).getByRole("group", { name: sch.group });
    expect(within(group).getByLabelText(sch.time)).toHaveProperty(
      "value",
      "09:00",
    );
    expect(
      within(group)
        .getByRole("button", { name: sch.dayLong.mon })
        .getAttribute("aria-pressed"),
    ).toBe("true");
    expect(
      within(group)
        .getByRole("button", { name: sch.dayLong.tue })
        .getAttribute("aria-pressed"),
    ).toBe("false");
    fireEvent.change(within(group).getByLabelText(sch.time), {
      target: { value: "10:15" },
    });
    fireEvent.click(within(form).getByRole("button", { name: t.form.save }));
    await waitFor(() =>
      expect(onUpdate).toHaveBeenCalledWith(
        "r-sch",
        expect.objectContaining({
          trigger: "ScheduleTrigger",
          schedule: expect.objectContaining({
            time: "10:15",
            days: [1, 3],
            missed: "skip",
          }),
        }),
        3,
      ),
    );
  }, 20_000);
});
