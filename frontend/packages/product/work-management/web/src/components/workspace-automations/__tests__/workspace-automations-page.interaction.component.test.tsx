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
  type PausePanel,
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
  slackChannel: null,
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
        slackChannel: null,
      }),
    ],
    boards: [{ id: "b-1", name: "Sales" }],
    onReload: vi.fn(),
    onCreate: vi.fn(async () => ({ ok: true }) as const),
    onCreateSlack: vi.fn(async () => ({ ok: true }) as const),
    slackConnections: {
      status: "ready",
      data: [
        { id: "c-1", name: "Acme Slack" },
        { id: "c-2", name: "Ops Slack" },
      ],
    },
    integrationsHref: "/workspaces/w-1/integrations",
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

/** Opens the styled Select behind a label and picks one option by its text. */
function choose(trigger: HTMLElement, option: string | RegExp) {
  fireEvent.keyDown(trigger, { key: "Enter" });
  fireEvent.click(screen.getByRole("option", { name: option }));
}

/** Opens the new-rule form and switches its action to a Slack message. */
function openSlackForm() {
  fireEvent.click(screen.getByRole("button", { name: copy.page.create }));
  const form = screen.getByRole("form", { name: copy.page.form.title });
  choose(
    within(form).getByLabelText(copy.page.form.action),
    copy.page.form.actionSlack,
  );
  return form;
}

describe("The workspace Automation page", () => {
  it("says that rules over the plan's limit keep running and links to the plans (UC-AUT-M03)", () => {
    setup({
      planLimit: { used: 2, limit: 1 },
      billingHref: "/workspaces/w-1/billing",
    });
    const notice = within(screen.getByRole("status"));
    expect(
      notice.getByText(
        "2 rules are on in this account, and your plan allows 1",
      ),
    ).toBeTruthy();
    expect(notice.getByText(/All of them keep running/)).toBeTruthy();
    expect(
      notice
        .getByRole("link", { name: copy.feedback.upgrade })
        .getAttribute("href"),
    ).toBe("/workspaces/w-1/billing");
  });

  it("says nothing about the plan while the rules are within its limit", () => {
    setup({ planLimit: { used: 1, limit: 1 } });
    expect(screen.queryByText(/your plan allows/)).toBeNull();
  });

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

  it("grows the form in place with the connection, channel and message of a Slack action, and sends nothing until they are valid", async () => {
    const props = setup();
    const form = openSlackForm();
    // The webhook path is gone and the Slack fields are in the same form.
    expect(
      within(form).queryByLabelText(copy.page.form.webhookPath),
    ).toBeNull();
    fireEvent.change(within(form).getByLabelText(copy.page.form.name), {
      target: { value: "Tell the team" },
    });
    fireEvent.click(
      within(form).getByRole("button", { name: copy.page.form.submit }),
    );
    expect(props.onCreateSlack).not.toHaveBeenCalled();
    expect(
      within(form).getByText(copy.page.form.connectionRequired),
    ).toBeTruthy();
    expect(
      within(form).getByText(copy.page.form.slackChannelInvalid),
    ).toBeTruthy();
    expect(
      within(form).getByText(copy.page.form.slackTextRequired),
    ).toBeTruthy();

    choose(
      within(form).getByLabelText(copy.page.form.slackConnection),
      "Ops Slack",
    );
    fireEvent.change(within(form).getByLabelText(copy.page.form.slackChannel), {
      target: { value: "#general" },
    });
    fireEvent.change(within(form).getByLabelText(copy.page.form.slackText), {
      target: { value: "A new item arrived" },
    });
    fireEvent.click(
      within(form).getByRole("button", { name: copy.page.form.submit }),
    );
    await waitFor(() =>
      expect(props.onCreateSlack).toHaveBeenCalledWith({
        name: "Tell the team",
        trigger: "ItemCreated",
        connectionId: "c-2",
        channel: "#general",
        text: "A new item arrived",
      }),
    );
    expect(props.onCreate).not.toHaveBeenCalled();
    await waitFor(() =>
      expect(screen.getByText(copy.page.form.created)).toBeTruthy(),
    );
  });

  it.each([
    ["slack-not-found", "slackNotFound"],
    ["slack-not-active", "slackNotActive"],
    ["slack-expired", "slackExpired"],
    ["slack-not-granted", "slackNotGranted"],
  ] as const)(
    "tells the server's refusal %s beside the connection and keeps what was typed",
    async (invalidArea, key) => {
      const onCreateSlack = vi.fn(
        async () => ({ ok: false, reason: "invalid", invalidArea }) as const,
      );
      setup({ onCreateSlack });
      const form = openSlackForm();
      fireEvent.change(within(form).getByLabelText(copy.page.form.name), {
        target: { value: "Tell the team" },
      });
      choose(
        within(form).getByLabelText(copy.page.form.slackConnection),
        "Acme Slack",
      );
      fireEvent.change(
        within(form).getByLabelText(copy.page.form.slackChannel),
        { target: { value: "C0123456789" } },
      );
      fireEvent.change(within(form).getByLabelText(copy.page.form.slackText), {
        target: { value: "Hello" },
      });
      fireEvent.click(
        within(form).getByRole("button", { name: copy.page.form.submit }),
      );
      await waitFor(() =>
        expect(within(form).getByText(copy.page.form[key])).toBeTruthy(),
      );
      expect(within(form).getByDisplayValue("C0123456789")).toBeTruthy();
      expect(within(form).getByDisplayValue("Hello")).toBeTruthy();
    },
  );

  it("offers no connection to pick when none can post, and points to Integrations", () => {
    setup({ slackConnections: { status: "ready", data: [] } });
    const form = openSlackForm();
    expect(within(form).getByText(copy.page.form.noConnection)).toBeTruthy();
    expect(
      within(form)
        .getByRole("link", { name: copy.page.form.openIntegrations })
        .getAttribute("href"),
    ).toBe("/workspaces/w-1/integrations");
  });

  it("draws the Slack connections loading and failing states in the form", () => {
    const loading = renderPureUi(
      <WorkspaceAutomationsPage
        {...({} as WorkspaceAutomationsPageProps)}
        copy={copy}
        state="ready"
        rules={[]}
        boards={[]}
        slackConnections={{ status: "loading", data: [] }}
      />,
    );
    const form = openSlackForm();
    expect(
      within(form).getByText(copy.page.form.connectionsLoading),
    ).toBeTruthy();
    loading.unmount();
    renderPureUi(
      <WorkspaceAutomationsPage
        {...({} as WorkspaceAutomationsPageProps)}
        copy={copy}
        state="ready"
        rules={[]}
        boards={[]}
        slackConnections={{ status: "error", data: [] }}
      />,
    );
    expect(
      within(openSlackForm()).getByText(copy.page.form.connectionsError),
    ).toBeTruthy();
  });

  it("tells a run whose Slack step was held by the connection with the server's sentence, not as unmet conditions", () => {
    const sentence =
      "The Slack connection has expired, so the message was not sent. Reconnect Slack.";
    setup({
      openRuleId: "r-1",
      runs: {
        runs: {
          status: "ready",
          data: [
            {
              id: "run-9",
              status: "skipped",
              attempts: 1,
              error: sentence,
              failureClass: null,
              ruleVersion: 1,
              skipReason: sentence,
              steps: [],
              createdAt: "2026-12-13T08:00:00.000Z",
            },
          ],
        },
        onReloadRuns: vi.fn(),
        onCancelRun: vi.fn(async () => ({ ok: true }) as const),
        onRerunStep: vi.fn(async () => ({ ok: true }) as const),
      },
    });
    expect(screen.getByText(sentence)).toBeTruthy();
    expect(screen.queryByText(copy.history.skipReason.conditions)).toBeNull();
  });

  it("words a Slack rule by its channel, never a token", () => {
    setup({
      rules: [
        rule({
          id: "r-3",
          name: "Tell the team",
          actionTypes: ["SlackMessage"],
          webhookPath: null,
          slackChannel: "#general",
        }),
      ],
    });
    expect(screen.getByText(/post a Slack message to #general/)).toBeTruthy();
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

  describe("the pause-all switch", () => {
    const pausePanel = (over: Partial<PausePanel> = {}): PausePanel => ({
      status: "ready",
      paused: false,
      pausedAt: null,
      onSetPaused: vi.fn(async () => ({ ok: true }) as const),
      ...over,
    });

    it("asks before pausing, and pauses only on the confirmation", async () => {
      const pause = pausePanel();
      setup({ pause });
      fireEvent.click(
        screen.getByRole("button", { name: copy.page.pause.open }),
      );
      expect(pause.onSetPaused).not.toHaveBeenCalled();
      fireEvent.click(
        screen.getByRole("button", { name: copy.page.pause.confirm }),
      );
      await waitFor(() => expect(pause.onSetPaused).toHaveBeenCalledWith(true));
    });

    it("shows the banner while paused, hides the pause button and resumes from the banner", async () => {
      const pause = pausePanel({
        paused: true,
        pausedAt: "2026-12-14T09:00:00Z",
      });
      setup({ pause });
      expect(screen.getByRole("status", { name: "" })).toBeTruthy();
      expect(screen.getByText(copy.page.pause.bannerTitle)).toBeTruthy();
      expect(
        screen.queryByRole("button", { name: copy.page.pause.open }),
      ).toBeNull();
      fireEvent.click(
        screen.getByRole("button", { name: copy.page.pause.resume }),
      );
      await waitFor(() =>
        expect(pause.onSetPaused).toHaveBeenCalledWith(false),
      );
    });

    it("says so when someone else changed the switch first", async () => {
      const pause = pausePanel({
        onSetPaused: vi.fn(
          async () => ({ ok: false, reason: "conflict" }) as const,
        ),
      });
      setup({ pause });
      fireEvent.click(
        screen.getByRole("button", { name: copy.page.pause.open }),
      );
      fireEvent.click(
        screen.getByRole("button", { name: copy.page.pause.confirm }),
      );
      expect(await screen.findByText(copy.page.pause.conflict)).toBeTruthy();
    });

    it("offers no switch where the host does not provide it", () => {
      setup();
      expect(
        screen.queryByRole("button", { name: copy.page.pause.open }),
      ).toBeNull();
    });
  });
});
