import { describe, expect, it, vi } from "vitest";
import { I18nProvider } from "@notrelix/i18n";
import { fireEvent, renderPureUi, screen, waitFor } from "@notrelix/testing";
import { en } from "../card-popup.copy";
import type { CardPopupModel } from "../card-popup-context";
import { PopupRunAutomation } from "../popup-run-automation";

const state = vi.hoisted(() => ({
  model: null as unknown,
  hook: null as unknown,
}));

vi.mock("../card-popup-context", () => ({
  useCardPopup: () => state.model,
  useCanEdit: () => (state.model as { readOnly: unknown }).readOnly === null,
}));
vi.mock("@notrelix/work-management-state", () => ({
  useManualAutomations: () => state.hook,
}));

function show(options: {
  readOnly?: "permission" | null;
  rules?: { id: string; name: string }[];
  result?: unknown;
}) {
  const run = vi.fn(
    async () => options.result ?? { ok: true, run: { status: "queued" } },
  );
  state.model = {
    copy: en,
    board: { id: "b-1", workspaceId: "ws-1" },
    card: { id: "i-1" },
    readOnly: options.readOnly ?? null,
  } as unknown as CardPopupModel;
  state.hook = {
    rules: options.rules ?? [{ id: "r-1", name: "Hand over" }],
    isLoading: false,
    isError: false,
    isRunning: false,
    run,
  };
  renderPureUi(
    <I18nProvider catalogs={[]} initialLocale="en">
      <PopupRunAutomation />
    </I18nProvider>,
  );
  return { run };
}

describe("Run automation on a card", () => {
  it("lists the manual rules, runs the chosen one and tells it started", async () => {
    const { run } = show({});
    fireEvent.click(screen.getByRole("button", { name: "Run automation" }));
    fireEvent.click(await screen.findByRole("button", { name: "Hand over" }));
    expect(run).toHaveBeenCalledWith("r-1");
    expect(await screen.findByRole("status")).toHaveTextContent(
      en.shell.runAutomation.started,
    );
  });

  it("tells a run that was skipped by the rule's conditions, and a refusal by its reason", async () => {
    show({ result: { ok: true, run: { status: "skipped" } } });
    fireEvent.click(screen.getByRole("button", { name: "Run automation" }));
    fireEvent.click(await screen.findByRole("button", { name: "Hand over" }));
    await waitFor(() =>
      expect(screen.getByRole("status")).toHaveTextContent(
        en.shell.runAutomation.skipped,
      ),
    );
  });

  it("tells a rule that was switched off since the list was read", async () => {
    show({ result: { ok: false, reason: "rule-off" } });
    fireEvent.click(screen.getByRole("button", { name: "Run automation" }));
    fireEvent.click(await screen.findByRole("button", { name: "Hand over" }));
    await waitFor(() =>
      expect(screen.getByRole("status")).toHaveTextContent(
        en.shell.runAutomation.failures["rule-off"],
      ),
    );
  });

  it("shows no button when the board has no manual rule or the card cannot be edited", () => {
    show({ rules: [] });
    expect(screen.queryByRole("button")).toBeNull();
  });

  it("shows no button to a person who cannot edit the card", () => {
    show({ readOnly: "permission" });
    expect(screen.queryByRole("button")).toBeNull();
  });
});
