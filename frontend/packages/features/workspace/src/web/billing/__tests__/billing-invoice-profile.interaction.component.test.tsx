import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen } from "@notrelix/testing";
import {
  BillingInvoiceProfileSurface,
  type BillingInvoiceProfileDto,
} from "../billing-invoice-profile-surface";
import { billingCopy } from "../billing.copy";

const copy = billingCopy("en").invoiceProfile;
const profile = {
  company: "Acme",
  taxId: "0101234567",
  addressLine: "1 Road",
  city: "Hanoi",
  country: "VN",
  billingEmail: "bill@acme.test",
};

function show(data: BillingInvoiceProfileDto, onSave = vi.fn()) {
  renderPureUi(
    <BillingInvoiceProfileSurface
      copy={copy}
      state={{ status: "ready", data }}
      saving={false}
      notice={null}
      onSave={onSave}
      onRetry={vi.fn()}
    />,
  );
  return onSave;
}

describe("BillingInvoiceProfileSurface", () => {
  it("saves the edited values", () => {
    const onSave = show({ profile, version: 2, canManage: true });
    const taxId = screen.getByLabelText(copy.fields.taxId);
    fireEvent.change(taxId, { target: { value: "0109999999" } });
    fireEvent.click(screen.getByRole("button", { name: copy.save }));
    expect(onSave).toHaveBeenCalledWith({ ...profile, taxId: "0109999999" });
  });

  it("shows a reader the values without a form", () => {
    show({ profile, version: 2, canManage: false });
    expect(screen.getByText("Acme")).toBeTruthy();
    expect(screen.queryByRole("button")).toBeNull();
  });
});
