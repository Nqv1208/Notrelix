import * as React from "react";
import { cn } from "@notrelix/ui-web";
import type { SectionState } from "../home/home-models";
import type { BillingCopy } from "./billing.copy";
import {
  BILLING_BTN,
  BILLING_BTN_PRIMARY,
  BOX,
  BOX_TEXT,
  BOX_TITLE,
  FIELD_LABEL,
} from "./billing-parts";

/** The buyer details printed on invoices. */
export interface BillingInvoiceProfileFields {
  readonly company: string;
  readonly taxId: string;
  readonly addressLine: string;
  readonly city: string;
  /** Two-letter country code. */
  readonly country: string;
  readonly billingEmail: string;
}

/** `version` is 0 until the details are first saved. */
export interface BillingInvoiceProfileDto {
  readonly profile: BillingInvoiceProfileFields | null;
  readonly version: number;
  readonly canManage: boolean;
}

export type BillingInvoiceProfileNotice =
  keyof BillingCopy["invoiceProfile"]["notices"];

export interface BillingInvoiceProfileSurfaceProps {
  readonly copy: BillingCopy["invoiceProfile"];
  readonly state: SectionState<BillingInvoiceProfileDto>;
  readonly saving: boolean;
  readonly notice: BillingInvoiceProfileNotice | null;
  readonly onSave: (fields: BillingInvoiceProfileFields) => void;
  readonly onRetry: () => void;
}

const EMPTY: BillingInvoiceProfileFields = {
  company: "",
  taxId: "",
  addressLine: "",
  city: "",
  country: "",
  billingEmail: "",
};

const FIELDS: readonly {
  readonly name: keyof BillingInvoiceProfileFields;
  readonly max: number;
  readonly autoComplete: string;
  readonly type?: "email";
  readonly pattern?: string;
}[] = [
  { name: "company", max: 200, autoComplete: "organization" },
  { name: "taxId", max: 50, autoComplete: "off" },
  { name: "addressLine", max: 200, autoComplete: "street-address" },
  { name: "city", max: 100, autoComplete: "address-level2" },
  { name: "country", max: 2, autoComplete: "country", pattern: "[A-Za-z]{2}" },
  { name: "billingEmail", max: 254, autoComplete: "email", type: "email" },
];

function Form({
  copy,
  initial,
  saving,
  onSave,
}: {
  copy: BillingCopy["invoiceProfile"];
  initial: BillingInvoiceProfileFields;
  saving: boolean;
  onSave: (fields: BillingInvoiceProfileFields) => void;
}) {
  const [fields, setFields] = React.useState(initial);
  return (
    <form
      className="flex flex-col gap-2.5"
      onSubmit={(event) => {
        event.preventDefault();
        onSave(fields);
      }}
    >
      {FIELDS.map((field) => (
        <label key={field.name} className="flex flex-col gap-1">
          <span className={FIELD_LABEL}>{copy.fields[field.name]}</span>
          <input
            name={field.name}
            type={field.type ?? "text"}
            value={fields[field.name]}
            maxLength={field.max}
            pattern={field.pattern}
            required={field.name !== "taxId"}
            autoComplete={field.autoComplete}
            onChange={(event) =>
              setFields({ ...fields, [field.name]: event.target.value })
            }
            className="box-border h-9 rounded-[8px] border border-line-strong bg-background px-2.5 text-compact text-foreground focus-visible:outline-2 focus-visible:outline-ring"
          />
        </label>
      ))}
      <button
        type="submit"
        disabled={saving}
        className={cn(BILLING_BTN_PRIMARY, "self-start")}
      >
        {saving ? copy.saving : copy.save}
      </button>
    </form>
  );
}

/**
 * The company, tax id, address and billing email of the account, printed on invoices issued after they are saved. A person who
 * may only read billing sees them without a form.
 */
export function BillingInvoiceProfileSurface({
  copy,
  state,
  saving,
  notice,
  onSave,
  onRetry,
}: BillingInvoiceProfileSurfaceProps) {
  return (
    <section
      aria-labelledby="billing-invoice-profile"
      className="flex max-w-[560px] flex-col gap-2.5"
    >
      <div className={BOX}>
        <h3 id="billing-invoice-profile" className={BOX_TITLE}>
          {copy.title}
        </h3>
        {state.status === "loading" ? (
          <p role="status" className={BOX_TEXT}>
            {copy.loading}
          </p>
        ) : state.status === "error" ? (
          <div role="alert" className="flex flex-col gap-2">
            <p className={BOX_TEXT}>{copy.error}</p>
            <button
              type="button"
              onClick={onRetry}
              className={cn(BILLING_BTN, "self-start")}
            >
              {copy.retry}
            </button>
          </div>
        ) : state.data.canManage ? (
          <>
            <p className={BOX_TEXT}>{copy.note}</p>
            {/* A new version is the server's: the form starts again from it. */}
            <Form
              key={state.data.version}
              copy={copy}
              initial={state.data.profile ?? EMPTY}
              saving={saving}
              onSave={onSave}
            />
          </>
        ) : state.data.profile ? (
          <dl className="m-0 flex flex-col gap-1.5">
            {FIELDS.map(({ name }) =>
              state.data.profile?.[name] ? (
                <div key={name}>
                  <dt className={FIELD_LABEL}>{copy.fields[name]}</dt>
                  <dd className="m-0 text-compact text-foreground">
                    {state.data.profile[name]}
                  </dd>
                </div>
              ) : null,
            )}
          </dl>
        ) : (
          <p className={BOX_TEXT}>{copy.empty}</p>
        )}
        {notice ? (
          <p
            role={notice === "saved" ? "status" : "alert"}
            className="m-0 text-crumb font-semibold text-foreground"
          >
            {copy.notices[notice]}
          </p>
        ) : null}
      </div>
    </section>
  );
}
