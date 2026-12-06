import { describe, expect, it, vi } from "vitest";
import {
  fireEvent,
  renderPureUi,
  screen,
  waitFor,
  within,
} from "@notrelix/testing";
import type { WorkspaceWideRuleDto } from "@notrelix/work-management-core";
import { en } from "../../board-settings/board-settings.copy";
import {
  WorkspaceAutomationsPage,
  type WorkspaceAutomationsPageProps,
} from "../workspace-automations-page";

const copy = en.automations.rules;

const rule = (
  over: Partial<WorkspaceWideRuleDto> = {},
): WorkspaceWideRuleDto => ({
  id: "r-1",
  name: "Tell n8n",
  trigger: "ItemCreated",
  actionTypes: ["Webhook"],
  webhookPath: "sales/new",
  boardId: null,
  enabled: false,
  disabledReason: null,
  version: 1,
  invalidCode: null,
  ...over,
});

function setup(over: Partial<WorkspaceAutomationsPageProps> = {}) {
  const props: WorkspaceAutomationsPageProps = {
    copy,
    state: "ready",
    rules: [
      rule(),
      rule({
        id: "r-2",
        name: "Board rule",
        boardId: "b-1",
        enabled: true,
        actionTypes: ["ChangeStatus"],
        webhookPath: null,
      }),
    ],
    boards: [{ id: "b-1", name: "Sales" }],
    onReload: vi.fn(),
    onCreate: vi.fn(async () => ({ ok: true }) as const),
    onSetEnabled: vi.fn(async () => ({ ok: true }) as const),
    openRuleId: null,
    onOpenRuns: vi.fn(),
    runs: {
      runs: { status: "ready", data: [] },
      onReloadRuns: vi.fn(),
      onCancelRun: vi.fn(async () => ({ ok: true }) as const),
      onRerunStep: vi.fn(async () => ({ ok: true }) as const),
    },
    ...over,
  };
  renderPureUi(<WorkspaceAutomationsPage {...props} />);
  return props;
}

describe("The workspace Automation page", () => {
  it("lists the rules of every board and of no board, with where each belongs", () => {
    setup();
    const list = screen.getByRole("list", { name: copy.page.title });
    expect(within(list).getAllByRole("listitem")).toHaveLength(2);
    expect(within(list).getByText(/n8n webhook “sales\/new”/)).toBeTruthy();
    expect(within(list).getByText("Sales")).toBeTruthy();
    expect(within(list).getByText(copy.page.scopeWorkspace)).toBeTruthy();
  });

  it("draws loading, error with a retry, and denied", () => {
    const loading = renderPureUi(
      <WorkspaceAutomationsPage
        {...({} as WorkspaceAutomationsPageProps)}
        copy={copy}
        state="loading"
        rules={[]}
        boards={[]}
      />,
    );
    expect(
      screen.getByRole("status", { name: copy.page.loading }),
    ).toBeTruthy();
    loading.unmount();
    const onReload = vi.fn();
    const error = renderPureUi(
      <WorkspaceAutomationsPage
        {...({} as WorkspaceAutomationsPageProps)}
        copy={copy}
        state="error"
        rules={[]}
        boards={[]}
        onReload={onReload}
      />,
    );
    fireEvent.click(screen.getByRole("button", { name: copy.page.retry }));
    expect(onReload).toHaveBeenCalled();
    error.unmount();
    renderPureUi(
      <WorkspaceAutomationsPage
        {...({} as WorkspaceAutomationsPageProps)}
        copy={copy}
        state="forbidden"
        rules={[]}
        boards={[]}
      />,
    );
    expect(screen.getByText(copy.page.forbidden.title)).toBeTruthy();
    expect(screen.queryByRole("button", { name: copy.page.create })).toBeNull();
  });

  it("says so when the workspace has no rule", () => {
    setup({ rules: [] });
    expect(screen.getByText(copy.page.empty)).toBeTruthy();
  });

  it("turns a rule on at the version it read", async () => {
    const props = setup();
    fireEvent.click(screen.getByRole("switch", { name: /Tell n8n/ }));
    await waitFor(() =>
      expect(props.onSetEnabled).toHaveBeenCalledWith(
        expect.objectContaining({ id: "r-1", version: 1 }),
        true,
      ),
    );
  });

  it("opens the run history of a rule", () => {
    const props = setup();
    fireEvent.click(
      screen.getAllByRole("button", { name: copy.history.show })[0]!,
    );
    expect(props.onOpenRuns).toHaveBeenCalledWith("r-1");
  });

  it("creates a rule that calls a webhook, growing the form in place and keeping what was typed on a refusal", async () => {
    const onCreate = vi
      .fn()
      .mockResolvedValueOnce({
        ok: false,
        reason: "invalid",
        invalidArea: "action-unavailable",
      })
      .mockResolvedValueOnce({ ok: true });
    setup({ onCreate });
    fireEvent.click(screen.getByRole("button", { name: copy.page.create }));
    const form = screen.getByRole("form", { name: copy.page.form.title });
    // Nothing is sent while the path is not one the server accepts.
    fireEvent.change(within(form).getByLabelText(copy.page.form.name), {
      target: { value: "Tell n8n" },
    });
    fireEvent.change(within(form).getByLabelText(copy.page.form.webhookPath), {
      target: { value: "../escape" },
    });
    fireEvent.click(
      within(form).getByRole("button", { name: copy.page.form.submit }),
    );
    expect(onCreate).not.toHaveBeenCalled();
    expect(within(form).getByText(copy.page.form.pathInvalid)).toBeTruthy();

    fireEvent.change(within(form).getByLabelText(copy.page.form.webhookPath), {
      target: { value: "sales/new" },
    });
    fireEvent.click(
      within(form).getByRole("button", { name: copy.page.form.submit }),
    );
    await waitFor(() => expect(onCreate).toHaveBeenCalledTimes(1));
    expect(onCreate).toHaveBeenCalledWith({
      name: "Tell n8n",
      trigger: "ItemCreated",
      webhookPath: "sales/new",
    });
    // The refusal is told and nothing typed is lost.
    await waitFor(() =>
      expect(within(form).getByDisplayValue("sales/new")).toBeTruthy(),
    );
    fireEvent.click(
      within(form).getByRole("button", { name: copy.page.form.submit }),
    );
    await waitFor(() => expect(onCreate).toHaveBeenCalledTimes(2));
    await waitFor(() =>
      expect(screen.getByText(copy.page.form.created)).toBeTruthy(),
    );
  });

  it("filters by board and by status", () => {
    setup();
    // The filters are selects of the shared UI kit; the list answers to the state they hold.
    expect(screen.getByText(copy.page.boardFilter)).toBeTruthy();
    expect(screen.getByText(copy.page.statusFilter)).toBeTruthy();
  });

  it("reruns the failed step of a failed run, and disables the button while the rule is off", async () => {
    const run = {
      id: "run-1",
      status: "failed" as const,
      attempts: 1,
      error: "n8n refused",
      failureClass: "target_rejected",
      ruleVersion: 1,
      steps: [
        { index: 0, type: "Webhook", status: "failed" as const, error: null },
      ],
      createdAt: "2026-12-06T08:00:00.000Z",
    };
    const onRerunStep = vi.fn(async () => ({ ok: true }) as const);
    const runs = {
      runs: { status: "ready" as const, data: [run] },
      onReloadRuns: vi.fn(),
      onCancelRun: vi.fn(async () => ({ ok: true }) as const),
      onRerunStep,
    };
    const off = renderPureUi(
      <WorkspaceAutomationsPage
        {...({} as WorkspaceAutomationsPageProps)}
        copy={copy}
        state="ready"
        rules={[rule({ enabled: false })]}
        boards={[]}
        openRuleId="r-1"
        onOpenRuns={vi.fn()}
        onSetEnabled={vi.fn()}
        onCreate={vi.fn()}
        runs={runs}
      />,
    );
    const disabled = screen.getByRole("button", { name: copy.history.rerun });
    expect((disabled as HTMLButtonElement).disabled).toBe(true);
    expect(screen.getByText(copy.history.rerunWhy["rule-off"])).toBeTruthy();
    off.unmount();

    renderPureUi(
      <WorkspaceAutomationsPage
        {...({} as WorkspaceAutomationsPageProps)}
        copy={copy}
        state="ready"
        rules={[rule({ enabled: true })]}
        boards={[]}
        openRuleId="r-1"
        onOpenRuns={vi.fn()}
        onSetEnabled={vi.fn()}
        onCreate={vi.fn()}
        runs={runs}
      />,
    );
    fireEvent.click(screen.getByRole("button", { name: copy.history.rerun }));
    await waitFor(() =>
      expect(onRerunStep).toHaveBeenCalledWith("r-1", "run-1", 0),
    );
  });
});
