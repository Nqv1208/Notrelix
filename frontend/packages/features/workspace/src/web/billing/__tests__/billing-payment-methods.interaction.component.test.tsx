import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen } from "@notrelix/testing";

import { BILLING_FIXTURE_COPY as copy } from "../../../verification/workspace-billing-fixtures";
import {
  BillingPaymentMethodsSurface,
  type BillingPaymentMethodBusy,
  type BillingPaymentMethodDto,
  type BillingPaymentMethodNotice,
} from "../billing-payment-methods-surface";

const noop = () => undefined;

const VISA: BillingPaymentMethodDto = {
  id: "pm-1",
  brand: "visa",
  last4: "4821",
  expiryMonth: 8,
  expiryYear: 2028,
  isDefault: true,
  warning: "None",
  version: 2,
};
const MASTERCARD: BillingPaymentMethodDto = {
  id: "pm-2",
  brand: "mastercard",
  last4: "4444",
  expiryMonth: 12,
  expiryYear: 2029,
  isDefault: false,
  warning: "None",
  version: 1,
};

function draw(
  items: readonly BillingPaymentMethodDto[],
  options: {
    busy?: BillingPaymentMethodBusy | null;
    notice?: BillingPaymentMethodNotice | null;
    onAdd?: () => void;
    onSetDefault?: (m: BillingPaymentMethodDto) => void;
    onRemove?: (m: BillingPaymentMethodDto) => void;
    onRetrySave?: () => void;
    canManage?: boolean;
    declineShown?: boolean;
  } = {},
) {
  return renderPureUi(
    <BillingPaymentMethodsSurface
      copy={copy.paymentMethods}
      state={{
        status: "ready",
        data: { items, canManage: options.canManage ?? true },
      }}
      busy={options.busy ?? null}
      notice={options.notice ?? null}
      onAdd={options.onAdd ?? noop}
      onSetDefault={options.onSetDefault ?? noop}
      onRemove={options.onRemove ?? noop}
      onRetry={noop}
      onRetrySave={options.onRetrySave}
      declineShown={options.declineShown}
    />,
  );
}

describe("Billing payment methods", () => {
  it("FUI[workspace.billing-payment-methods:list] shows the brand, last four digits and expiry, and marks the default", () => {
    draw([VISA, MASTERCARD]);
    expect(screen.getByText("Visa •••• 4821")).toBeTruthy();
    expect(screen.getByText("Mastercard •••• 4444")).toBeTruthy();
    expect(screen.getByText("Hết hạn 08/2028")).toBeTruthy();
    expect(screen.getAllByText(copy.paymentMethods.isDefault)).toHaveLength(1);
  });

  it("FUI[workspace.billing-payment-methods:add] leaves for the provider's page without any card field on this page", () => {
    const onAdd = vi.fn();
    draw([VISA], { onAdd });
    fireEvent.click(
      screen.getByRole("button", { name: copy.paymentMethods.addAnother }),
    );
    expect(onAdd).toHaveBeenCalledTimes(1);
    expect(screen.queryByRole("textbox")).toBeNull();
    expect(screen.getByText(copy.paymentMethods.addNote)).toBeTruthy();
  });

  it("FUI[workspace.billing-payment-methods:default] offers Set as default on a card that is not the default only", () => {
    const onSetDefault = vi.fn();
    draw([VISA, MASTERCARD], { onSetDefault });
    expect(
      screen.getAllByRole("button", {
        name: new RegExp(copy.paymentMethods.setDefault),
      }),
    ).toHaveLength(1);
    fireEvent.click(
      screen.getByRole("button", {
        name: new RegExp(copy.paymentMethods.setDefault),
      }),
    );
    expect(onSetDefault).toHaveBeenCalledWith(MASTERCARD);
  });

  it("FUI[workspace.billing-payment-methods:remove] grows the confirmation in place and removes only once confirmed", () => {
    const onRemove = vi.fn();
    draw([VISA, MASTERCARD], { onRemove });
    fireEvent.click(
      screen.getByRole("button", {
        name: `${copy.paymentMethods.remove}: Mastercard •••• 4444`,
      }),
    );
    expect(onRemove).not.toHaveBeenCalled();
    fireEvent.click(
      screen.getByRole("button", { name: copy.paymentMethods.removeConfirm }),
    );
    expect(onRemove).toHaveBeenCalledWith(MASTERCARD);
  });

  it("FUI[workspace.billing-payment-methods:warning] names the card that expires, and says who can fix it", () => {
    draw([
      { ...VISA, warning: "ExpiringSoon", expiryMonth: 1, expiryYear: 2027 },
    ]);
    expect(screen.getByText("Visa •••• 4821 hết hạn 01/2027")).toBeTruthy();
    expect(
      screen.getByText(/Chủ sở hữu không gian làm việc có thể làm việc này/),
    ).toBeTruthy();
    expect(screen.getByText(copy.paymentMethods.tagExpiring)).toBeTruthy();
  });

  it("FUI[workspace.billing-payment-methods:declined] warns about a declined charge on the default card", () => {
    draw([{ ...VISA, warning: "Declined" }]);
    expect(
      screen.getByText("Một khoản thanh toán bằng Visa •••• 4821 bị từ chối"),
    ).toBeTruthy();
  });

  it("FUI[workspace.billing-payment-methods:declined-once] leaves the declined charge to the overdue banner when it says so above", () => {
    draw([{ ...VISA, warning: "Declined" }], { declineShown: true });
    expect(
      screen.queryByText("Một khoản thanh toán bằng Visa •••• 4821 bị từ chối"),
    ).toBeNull();
    expect(screen.getByText(copy.paymentMethods.tagDeclined)).toBeTruthy();
  });

  it("FUI[workspace.billing-payment-methods:refusal] says why the last card of a paid plan stays", () => {
    draw([VISA], { notice: "lastPaid" });
    expect(screen.getByRole("alert").textContent).toBe(
      copy.paymentMethods.notices.lastPaid,
    );
  });

  it("FUI[workspace.billing-payment-methods:busy] disables every action while a request is in flight", () => {
    draw([VISA, MASTERCARD], { busy: { kind: "default", id: "pm-2" } });
    for (const button of screen.getAllByRole("button"))
      expect((button as HTMLButtonElement).disabled).toBe(true);
  });

  it("FUI[workspace.billing-payment-methods:read-only] shows the cards without any action to a person who may only read billing", () => {
    draw([VISA, { ...MASTERCARD, warning: "Declined" }], { canManage: false });
    expect(screen.getByText("Visa •••• 4821")).toBeTruthy();
    expect(screen.queryByRole("button")).toBeNull();
    expect(screen.getByText(copy.paymentMethods.readOnly)).toBeTruthy();
  });

  it("FUI[workspace.billing-payment-methods:save-again] offers to save a card that was entered but not stored", () => {
    const onRetrySave = vi.fn();
    draw([VISA], { notice: "notSaved", onRetrySave });
    fireEvent.click(
      screen.getByRole("button", { name: copy.paymentMethods.saveAgain }),
    );
    expect(onRetrySave).toHaveBeenCalledTimes(1);
  });
});
