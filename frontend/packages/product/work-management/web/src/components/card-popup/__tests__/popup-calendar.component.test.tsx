import { describe, expect, it, vi } from "vitest";
import { I18nProvider } from "@notrelix/i18n";
import { fireEvent, renderPureUi, screen } from "@notrelix/testing";
import { en } from "../card-popup.copy";
import type { CardPopupModel } from "../card-popup-context";
import { PopupCalendar } from "../popup-calendar";

const state = vi.hoisted(() => ({
  model: null as unknown,
  links: [] as unknown[],
  result: { ok: true } as unknown,
  push: null as unknown as ReturnType<typeof vi.fn>,
}));

vi.mock("../card-popup-context", () => ({
  useCardPopup: () => state.model,
  useCanEdit: () => (state.model as { readOnly: unknown }).readOnly === null,
}));
vi.mock("@notrelix/work-management-state", () => ({
  useItemCalendarLinks: () => state.links,
  usePushItemToCalendar: () => ({
    mutateAsync: state.push,
    isPending: false,
  }),
}));

function show(options: {
  links: unknown[];
  readOnly?: "permission" | null;
  result?: unknown;
}) {
  state.model = {
    copy: en,
    board: { id: "b-1", workspaceId: "ws-1" },
    card: { id: "i-1" },
    readOnly: options.readOnly ?? null,
  } as unknown as CardPopupModel;
  state.links = options.links;
  state.push = vi.fn(async () => options.result ?? { ok: true });
  renderPureUi(
    <I18nProvider catalogs={[]} initialLocale="en">
      <PopupCalendar />
    </I18nProvider>,
  );
}

const link = (extra: object) => ({
  integrationId: "cal-1",
  calendarId: "team@example.com",
  direction: "Both",
  linked: false,
  providerDeleted: false,
  conflict: null,
  ...extra,
});

describe("Calendar of a card", () => {
  it("adds the card to a binding that could take it and says it is done", async () => {
    show({ links: [link({})] });
    fireEvent.click(screen.getByRole("button", { name: "Calendar" }));
    fireEvent.click(
      await screen.findByRole("button", { name: "Add to calendar" }),
    );
    expect(state.push).toHaveBeenCalledWith("cal-1");
    expect((await screen.findByRole("status")).textContent).toBe(
      en.shell.calendar.done,
    );
  });

  it("marks a card the calendar holds, offers an update, and offers again one the provider removed", async () => {
    show({ links: [link({ linked: true })] });
    fireEvent.click(
      screen.getByRole("button", { name: en.shell.calendar.linked }),
    );
    expect(
      await screen.findByRole("button", { name: "Update the calendar" }),
    ).toBeTruthy();
  });

  it("offers adding again for a link the provider removed, and words a refusal by its rule code", async () => {
    show({
      links: [link({ linked: true, providerDeleted: true })],
      result: { ok: false, reason: "Integrations_Calendar_ItemNeedsDate" },
    });
    fireEvent.click(screen.getByRole("button", { name: "Calendar" }));
    expect(await screen.findByText(en.shell.calendar.removed)).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: "Add again" }));
    expect((await screen.findByRole("status")).textContent).toBe(
      en.shell.calendar.failures.Integrations_Calendar_ItemNeedsDate,
    );
  });

  it("shows nothing without a binding that takes the card, or to a person who cannot edit it", () => {
    show({ links: [link({ direction: "Pull" })] });
    expect(screen.queryByRole("button")).toBeNull();
  });

  it("shows nothing to a person who cannot edit the card", () => {
    show({ links: [link({})], readOnly: "permission" });
    expect(screen.queryByRole("button")).toBeNull();
  });
});
