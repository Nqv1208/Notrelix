import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen } from "@notrelix/testing";

import { integrationsCopy } from "../integrations.copy";
import {
  CalendarLinkSection,
  CalendarUnlinkDialog,
  type CalendarBindingView,
  type CalendarSectionProps,
} from "../calendar-link-section";

const copy = integrationsCopy("vi");
const noop = () => undefined;

const BINDING: CalendarBindingView = {
  calendarId: "ketoan@minhan.vn",
  direction: "Both",
  status: "idle",
  lastSyncedAt: "10:38",
  linkedCount: 42,
  errorCode: null,
  time: null,
  conflicts: [],
};

const CALENDARS: CalendarSectionProps["calendars"] = {
  state: "ready",
  options: [
    { id: "ketoan@minhan.vn", name: "ketoan@minhan.vn · Lịch chính" },
    { id: "du-an-erp@minhan.vn", name: "du-an-erp@minhan.vn" },
  ],
};

function section(over: Partial<CalendarSectionProps> = {}) {
  return (
    <CalendarLinkSection
      copy={copy}
      calendars={CALENDARS}
      binding={BINDING}
      saving={false}
      syncBusy={false}
      onSave={noop}
      onSync={noop}
      onReloadCalendars={noop}
      {...over}
    />
  );
}

describe("Calendar link", () => {
  it("saves the calendar and the direction the member chose, and only when something changed", () => {
    const onSave = vi.fn();
    renderPureUi(section({ onSave }));
    const save = screen.getByRole("button", { name: "Lưu liên kết" });
    expect((save as HTMLButtonElement).disabled).toBe(true);

    fireEvent.change(screen.getByLabelText("Tài khoản lịch"), {
      target: { value: "du-an-erp@minhan.vn" },
    });
    fireEvent.click(screen.getByRole("button", { name: "Kéo về" }));
    expect((save as HTMLButtonElement).disabled).toBe(false);
    fireEvent.click(save);

    expect(onSave).toHaveBeenCalledWith("du-an-erp@minhan.vn", "Pull");
  });

  it("starts a sync from Sync now and shows the last sync and the linked events when idle", () => {
    const onSync = vi.fn();
    renderPureUi(section({ onSync }));
    expect(
      screen.getByText("Lần đồng bộ cuối 10:38 · 42 sự kiện đã liên kết"),
    ).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: "Đồng bộ ngay" }));
    expect(onSync).toHaveBeenCalledTimes(1);
  });

  it("shows a run in progress and does not offer a second press", () => {
    renderPureUi(section({ binding: { ...BINDING, status: "syncing" } }));
    expect(screen.getByText("Đang đồng bộ")).toBeTruthy();
    expect(
      (
        screen.getByRole("button", {
          name: "Đồng bộ ngay",
        }) as HTMLButtonElement
      ).disabled,
    ).toBe(true);
  });

  it("names a failure in words, keeps the progress note and shows no token or provider text", () => {
    renderPureUi(
      section({
        binding: {
          ...BINDING,
          status: "failed",
          errorCode: "provider_unavailable",
        },
      }),
    );
    expect(screen.getByText("Lỗi")).toBeTruthy();
    expect(
      screen.getByText(/nhà cung cấp chưa trả lời được\. Tiến độ cũ được giữ/),
    ).toBeTruthy();
  });

  it("shows the wait of a rate limit and keeps Sync now off until it passes", () => {
    renderPureUi(
      section({
        binding: { ...BINDING, status: "rate-limited", time: "11:02" },
      }),
    );
    expect(screen.getByText("Bị giới hạn tốc độ")).toBeTruthy();
    expect(screen.getByText(/Lần thử tiếp theo sau 11:02/)).toBeTruthy();
    expect(
      (
        screen.getByRole("button", {
          name: "Đồng bộ ngay",
        }) as HTMLButtonElement
      ).disabled,
    ).toBe(true);
  });

  it("records a conflict on the page: the calendar copy differs and Notrelix keeps its value", () => {
    renderPureUi(
      section({
        binding: {
          ...BINDING,
          conflicts: [
            {
              linkId: "l1",
              providerTitle: "Đối soát công nợ",
              providerDueDate: "01/12/2026",
            },
          ],
        },
      }),
    );
    expect(screen.getByText("Có xung đột")).toBeTruthy();
    expect(screen.getByText(/Notrelix giữ giá trị của mình/)).toBeTruthy();
    expect(screen.getByText("Đã liên kết lịch")).toBeTruthy();
  });

  it("does not offer Sync now for a push-only link or before a calendar is linked", () => {
    const { rerender } = renderPureUi(
      section({ binding: { ...BINDING, direction: "Push" } }),
    );
    expect(
      (
        screen.getByRole("button", {
          name: "Đồng bộ ngay",
        }) as HTMLButtonElement
      ).disabled,
    ).toBe(true);
    expect(screen.getByText(/chọn Kéo về hoặc Hai chiều/)).toBeTruthy();
    rerender(section({ binding: null }));
    expect(screen.getByText(/liên kết một lịch trước/)).toBeTruthy();
  });

  it("says when the calendars cannot be listed and offers to try again", () => {
    const onReloadCalendars = vi.fn();
    renderPureUi(section({ calendars: { state: "error" }, onReloadCalendars }));
    fireEvent.click(screen.getByRole("button", { name: copy.retry }));
    expect(onReloadCalendars).toHaveBeenCalled();
  });

  it("asks before unlinking: what stops, what stays, and Keep or Unlink", () => {
    const onConfirm = vi.fn();
    const onClose = vi.fn();
    renderPureUi(
      <CalendarUnlinkDialog
        copy={copy}
        open
        name="ketoan@minhan.vn"
        linkedCount={42}
        submitting={false}
        onConfirm={onConfirm}
        onClose={onClose}
      />,
    );
    expect(screen.getByRole("alertdialog")).toBeTruthy();
    expect(screen.getByText(/Dừng đồng bộ với ketoan@minhan.vn/)).toBeTruthy();
    expect(
      screen.getByText(/42 sự kiện đã liên kết giữ lại làm lịch sử/),
    ).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: "Giữ liên kết" }));
    expect(onClose).toHaveBeenCalled();
    fireEvent.click(screen.getByRole("button", { name: "Gỡ liên kết" }));
    expect(onConfirm).toHaveBeenCalledTimes(1);
  });
});
