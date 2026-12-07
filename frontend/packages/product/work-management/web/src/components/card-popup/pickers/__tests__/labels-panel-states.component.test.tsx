import { describe, expect, it, vi } from "vitest";
import { I18nProvider } from "@notrelix/i18n";
import { fireEvent, renderPureUi, screen } from "@notrelix/testing";
import { en } from "../../card-popup.copy";
import {
  CardPopupProvider,
  type CardPopupModel,
} from "../../card-popup-context";
import { LabelsPanel } from "../labels-panel";

vi.mock("@notrelix/work-management-state", async (importOriginal) => ({
  ...(await importOriginal<object>()),
  useFullBoard: () => ({ groups: [] }),
}));

function show(labels: { id: string; name: string; color: string }[]) {
  const model = {
    mode: "view",
    copy: en,
    readOnly: null,
    capabilities: { canEditFields: true },
    card: { id: "i1", boardId: "b1", workspaceId: "w1", labels: [] },
    data: { boardLabels: labels },
    saves: {},
    slots: {},
    actions: {},
    callbacks: {},
  } as unknown as CardPopupModel;
  renderPureUi(
    <I18nProvider catalogs={[]} initialLocale="en">
      <CardPopupProvider value={model}>
        <LabelsPanel onClose={() => undefined} />
      </CardPopupProvider>
    </I18nProvider>,
  );
}

describe("the label picker states", () => {
  it("says there are no labels yet on an empty board, never an empty quote", () => {
    show([]);
    expect(screen.getByText("No labels yet")).toBeTruthy();
    expect(screen.queryByText(/No label matches/)).toBeNull();
  });

  it("names the typed text only when a search is running and finds nothing", () => {
    show([{ id: "l1", name: "Urgent", color: "#1666CC" }]);
    const search = screen.getByLabelText("Find labels");
    fireEvent.change(search, { target: { value: "zzz" } });
    expect(screen.getByText("No label matches “zzz”.")).toBeTruthy();
    fireEvent.change(search, { target: { value: "" } });
    expect(screen.queryByText(/No label matches/)).toBeNull();
    expect(screen.queryByText("No labels yet")).toBeNull();
  });
});
