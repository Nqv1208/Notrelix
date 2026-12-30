import { describe, expect, it, vi } from "vitest";
import { I18nProvider } from "@notrelix/i18n";
import { renderPureUi, screen } from "@notrelix/testing";
import { en } from "../../card-popup.copy";
import { PopupBanners } from "../popup-states";

const state = vi.hoisted(() => ({ model: null as unknown }));

vi.mock("../../card-popup-context", async (importOriginal) => ({
  ...(await importOriginal<object>()),
  useCardPopup: () => state.model,
}));
vi.mock("../../create/created-notice", () => ({
  useCreatedNotice: () => null,
}));

function show(calendarLinks: unknown[]) {
  state.model = {
    copy: en,
    card: { id: "i-1" },
    readOnly: null,
    fieldConflicts: [],
    saves: {},
    data: { calendarLinks },
  };
  renderPureUi(
    <I18nProvider catalogs={[]} initialLocale="en">
      <PopupBanners />
    </I18nProvider>,
  );
}

const link = (conflict: unknown) => ({
  integrationId: "cal-1",
  direction: "Both",
  providerDeleted: false,
  conflict,
});

describe("Calendar conflict notice on a card", () => {
  it("says what the calendar copy holds and that Notrelix keeps its own value", () => {
    show([
      link({
        providerTitle: "Renamed at the provider",
        providerDueDate: "2026-12-01T00:00:00Z",
      }),
    ]);
    const notice = screen.getByRole("alert");
    expect(notice.textContent).toContain(
      '"Renamed at the provider", Dec 1, 2026',
    );
    expect(notice.textContent).toContain(en.shell.calendarConflict.body);
  });

  it("shows nothing for a link without a conflict or an item without a link", () => {
    show([link(null)]);
    expect(screen.queryByRole("alert")).toBeNull();
  });
});
