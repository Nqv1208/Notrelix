import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen } from "@notrelix/testing";

import {
  BILLING_FIXTURE_COPY as copy,
  BILLING_FIXTURE_FORMATTERS as formatters,
  BILLING_FIXTURE_OVERDUE as OVERDUE,
} from "../../../verification/workspace-billing-fixtures";
import {
  BillingOverdueBanner,
  type BillingOverdueBannerProps,
} from "../billing-past-due-banner";

const noop = () => undefined;

function draw(options: Partial<BillingOverdueBannerProps> = {}) {
  return renderPureUi(
    <BillingOverdueBanner
      copy={copy}
      formatters={formatters}
      overdue={OVERDUE}
      canManage
      payment={{ state: "idle", actionUrl: null, onPay: noop }}
      card={{ opening: false, onChange: noop }}
      {...options}
    />,
  );
}

const paying = (
  payment: Partial<BillingOverdueBannerProps["payment"]>,
): Partial<BillingOverdueBannerProps> => ({
  payment: { state: "idle", actionUrl: null, onPay: noop, ...payment },
});

describe("Overdue banner", () => {
  it("FUI[workspace.billing-overdue:grace] names the invoice, the card, the last day of the grace and what then stops", () => {
    draw();
    const banner = screen.getByRole("status", {
      name: "Hoá đơn HĐ-2026-0131 quá hạn thanh toán",
    });
    expect(banner.textContent).toContain(
      "Thẻ Visa •••• 4821 bị từ chối khi thanh toán hoá đơn 1.938.541 đ này (ngày 28/09, hạn 05/10).",
    );
    expect(banner.textContent).toContain(
      "Đến hết 19/10: mọi thứ vẫn chạy như cũ.",
    );
    expect(banner.textContent).toContain(
      "Từ 20/10, nếu chưa thanh toán: không thêm được thành viên hoặc khách mới",
    );
    expect(banner.textContent).toContain(copy.banner.safeDetail);
  });

  it("FUI[workspace.billing-overdue:restricted] says since when nobody new can join", () => {
    draw({ overdue: { ...OVERDUE, newMembersRefused: true } });
    const banner = screen.getByRole("status");
    expect(banner.textContent).toContain("Từ 20/10: không thêm được");
    expect(banner.textContent).not.toContain("Đến hết");
  });

  it("FUI[workspace.billing-overdue:unknown-invoice] still says what stops when no invoice or start is known", () => {
    draw({
      overdue: {
        restrictedFrom: null,
        newMembersRefused: true,
        invoice: null,
        card: null,
      },
    });
    expect(
      screen.getByRole("status", { name: copy.overdue.titleNoInvoice })
        .textContent,
    ).toContain(copy.overdue.nowLead);
    expect(
      screen.queryByRole("button", { name: copy.banner.payNow }),
    ).toBeNull();
    expect(
      screen.getByRole("button", { name: copy.banner.changeCard }),
    ).toBeTruthy();
  });

  it("FUI[workspace.billing-overdue:pay] pays the invoice it names and opens the card page", () => {
    const onPay = vi.fn();
    const onChange = vi.fn();
    draw({ ...paying({ onPay }), card: { opening: false, onChange } });
    fireEvent.click(screen.getByRole("button", { name: copy.banner.payNow }));
    expect(onPay).toHaveBeenCalledWith(OVERDUE.invoice!.id);
    fireEvent.click(
      screen.getByRole("button", { name: copy.banner.changeCard }),
    );
    expect(onChange).toHaveBeenCalledTimes(1);
  });

  it("FUI[workspace.billing-overdue:waiting] cannot be paid again while a payment is on its way or waits for the bank", () => {
    const { unmount } = draw(paying({ state: "sending" }));
    const button = (name: string) =>
      screen.getByRole("button", { name }) as HTMLButtonElement;
    expect(button(copy.invoices.detail.paying).disabled).toBe(true);
    unmount();
    draw({
      overdue: {
        ...OVERDUE,
        invoice: { ...OVERDUE.invoice!, canPay: false, paymentPending: true },
      },
    });
    expect(button(copy.invoices.detail.processing).disabled).toBe(true);
    expect(screen.getByText(copy.invoices.detail.sent)).toBeTruthy();
  });

  it.each([
    ["declined", copy.invoices.detail.declined],
    ["failed", copy.invoices.detail.payFailed],
    ["unknown", copy.invoices.detail.unknown],
    ["notPayable", copy.invoices.detail.notPayable],
  ] as const)(
    "FUI[workspace.billing-overdue:pay-refused] says how a payment that ended as %s went",
    (state, text) => {
      draw(paying({ state }));
      expect(screen.getByText(text)).toBeTruthy();
    },
  );

  it("FUI[workspace.billing-overdue:bank-action] links to the bank's page when it asks for the person", () => {
    draw(
      paying({ state: "action", actionUrl: "https://invoice.stripe.com/i/1" }),
    );
    expect(
      screen
        .getByRole("link", { name: copy.invoices.detail.openAction })
        .getAttribute("href"),
    ).toBe("https://invoice.stripe.com/i/1");
  });

  it("FUI[workspace.billing-overdue:read-only] tells a reader who can fix it and offers no action", () => {
    draw({ canManage: false });
    expect(screen.getByText(copy.overdue.askOwner)).toBeTruthy();
    expect(screen.queryByRole("button")).toBeNull();
  });
});
