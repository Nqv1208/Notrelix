import type { ComponentProps } from "react";
import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen, within } from "@notrelix/testing";

import {
  BILLING_FIXTURE_COPY as copy,
  BILLING_FIXTURE_FORMATTERS as formatters,
  BILLING_FIXTURE_LINKS as links,
  INVOICES_FIXTURE,
  INVOICE_DETAIL_FIXTURE,
  OPEN_INVOICE_DETAIL_FIXTURE,
  OPEN_INVOICE_ROW_FIXTURE,
} from "../../../verification/workspace-billing-fixtures";
import { BillingInvoicesSurface } from "../billing-invoices-surface";
import type { BillingInvoiceDetailDto } from "../billing-models";

type Props = ComponentProps<typeof BillingInvoicesSurface>;
const noop = () => undefined;

function surface(props: Partial<Props> = {}) {
  return renderPureUi(
    <BillingInvoicesSurface
      copy={copy}
      formatters={formatters}
      links={links}
      accountName="Tập đoàn Minh An"
      state={{ status: "ready", data: INVOICES_FIXTURE }}
      selectedId={INVOICES_FIXTURE.invoices[0]!.id}
      detail={{ status: "ready", data: INVOICE_DETAIL_FIXTURE }}
      more="idle"
      onMore={noop}
      payment={{ state: "idle", actionUrl: null, onPay: noop }}
      document={{ state: "idle", onDownload: noop }}
      onRetry={noop}
      onRetryDetail={noop}
      {...props}
    />,
  );
}

const open = (
  facts: Partial<BillingInvoiceDetailDto> = {},
  payment: Partial<Props["payment"]> = {},
) =>
  surface({
    state: {
      status: "ready",
      data: { invoices: [OPEN_INVOICE_ROW_FIXTURE], hasMore: false },
    },
    selectedId: OPEN_INVOICE_ROW_FIXTURE.id,
    detail: {
      status: "ready",
      data: { ...OPEN_INVOICE_DETAIL_FIXTURE, ...facts },
    },
    payment: { state: "idle", actionUrl: null, onPay: noop, ...payment },
  });

describe("BillingInvoicesSurface", () => {
  it("FUI[workspace.billing:invoices] lists the invoices and draws the chosen one as it was issued", () => {
    const onDownload = vi.fn();
    surface({ document: { state: "idle", onDownload } });
    const list = screen.getByRole("table", { name: "Hoá đơn" });
    expect(within(list).getByText("Thêm 4 chỗ gói Business")).toBeTruthy();
    expect(
      within(list).getByText("01/01 – 31/12/2026 · và 2 dòng khác"),
    ).toBeTruthy();
    expect(within(list).getAllByText("Đã thanh toán")).toHaveLength(2);
    const amounts = screen.getByRole("table", {
      name: "Chi tiết tiền hoá đơn HĐ-2026-0112",
    });
    expect(
      within(amounts)
        .getAllByRole("row")
        .map((row) => row.textContent),
    ).toEqual([
      "Thêm 4 chỗ gói Business05/09 – 31/12/20264 × 616.833 đ2.467.332 đ",
      "Cộng trước thuế2.467.332 đ",
      "Thuế197.387 đ",
      "Tổng cộng2.664.719 đ",
    ]);
    expect(
      screen.getByText("Công ty CP Tập đoàn Minh An · MST 0101234567"),
    ).toBeTruthy();
    expect(
      screen.queryByRole("button", { name: "Thanh toán ngay" }),
    ).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: "Tải PDF" }));
    expect(onDownload).toHaveBeenCalledWith(INVOICE_DETAIL_FIXTURE.id);
  });

  it("FUI[workspace.billing:invoice-tax] draws no tax or buyer row the provider did not report", () => {
    surface({
      detail: {
        status: "ready",
        data: {
          ...INVOICE_DETAIL_FIXTURE,
          tax: null,
          subtotal: null,
          buyerName: null,
          buyerTaxId: null,
        },
      },
    });
    expect(screen.queryByText("Thuế")).toBeNull();
    expect(screen.queryByText("Cộng trước thuế")).toBeNull();
    expect(screen.queryByText("Bên mua")).toBeNull();
  });

  it("FUI[workspace.billing:invoice-pay] pays once and shows a sent payment as waiting, never as paid", () => {
    const onPay = vi.fn();
    const view = open({}, { onPay });
    fireEvent.click(screen.getByRole("button", { name: "Thanh toán ngay" }));
    expect(onPay).toHaveBeenCalledExactlyOnceWith(OPEN_INVOICE_ROW_FIXTURE.id);
    view.unmount();

    open({ paymentPending: true, canPay: false }, { state: "sent", onPay });
    const button = screen.getByRole("button", { name: "Đang chờ ngân hàng" });
    expect((button as HTMLButtonElement).disabled).toBe(true);
    expect(
      screen.getByRole("status").textContent?.startsWith("Đã gửi thanh toán"),
    ).toBe(true);
    expect(screen.queryByText("Đã thanh toán")).toBeNull();
  });

  it("FUI[workspace.billing:invoice-pay-results] tells a declined, an unknown and a bank-confirmed payment apart", () => {
    const declined = open({}, { state: "declined" });
    expect(screen.getByRole("alert").textContent).toContain("bị từ chối");
    expect(
      screen.getByRole("button", { name: "Thanh toán ngay" }),
    ).toBeTruthy();
    declined.unmount();

    const unknown = open({ canPay: false }, { state: "unknown" });
    expect(screen.getByRole("alert").textContent).toContain(
      "Đừng thanh toán lại",
    );
    expect(
      screen.queryByRole("button", { name: "Thanh toán ngay" }),
    ).toBeNull();
    unknown.unmount();

    open(
      { paymentPending: true, canPay: false },
      { state: "action", actionUrl: "https://invoice.stripe.com/i/test_1" },
    );
    const link = screen.getByRole("link", { name: "Mở trang thanh toán" });
    expect(link.getAttribute("href")).toBe(
      "https://invoice.stripe.com/i/test_1",
    );
    expect(link.getAttribute("rel")).toContain("noopener");
  });

  it("FUI[workspace.billing:invoice-read-only] gives a reader without the right to pay no pay button", () => {
    open({ canPay: false });
    expect(
      screen.queryByRole("button", { name: "Thanh toán ngay" }),
    ).toBeNull();
    expect(screen.getByRole("button", { name: "Tải PDF" })).toBeTruthy();
  });

  it("FUI[workspace.billing:invoice-balance] shows what a payment charges when the account holds a balance", () => {
    open({ amountDue: 2_000_000 });
    const amounts = screen.getByRole("table", { name: /Chi tiết tiền/ });
    expect(
      within(amounts).getByText("Đã trừ số dư tài khoản").closest("[role=row]")
        ?.textContent,
    ).toContain("-664.719 đ");
    expect(
      within(amounts).getByText("Cần thanh toán").closest("[role=row]")
        ?.textContent,
    ).toContain("2.000.000 đ");
  });

  it("FUI[workspace.billing:invoices-states] tells empty, forbidden, failed and missing apart, and loads older invoices", () => {
    const empty = surface({
      state: { status: "ready", data: { invoices: [], hasMore: false } },
      selectedId: null,
      detail: null,
    });
    expect(screen.getByText("Chưa có hoá đơn nào.")).toBeTruthy();
    empty.unmount();

    const forbidden = surface({ state: { status: "forbidden" }, detail: null });
    expect(screen.getByText("Bạn không xem được hoá đơn")).toBeTruthy();
    expect(screen.queryByRole("button", { name: "Thử lại" })).toBeNull();
    forbidden.unmount();

    const onRetry = vi.fn();
    const failed = surface({ state: { status: "error" }, onRetry });
    fireEvent.click(screen.getByRole("button", { name: "Thử lại" }));
    expect(onRetry).toHaveBeenCalledOnce();
    failed.unmount();

    const onMore = vi.fn();
    surface({
      state: { status: "ready", data: { ...INVOICES_FIXTURE, hasMore: true } },
      detail: { status: "missing" },
      onMore,
    });
    expect(screen.getByText("Không có hoá đơn này.")).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: "Xem hoá đơn cũ hơn" }));
    expect(onMore).toHaveBeenCalledOnce();
  });
});
