import * as React from "react";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogTitle,
  cn,
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@notrelix/ui-web";
import { formatCopy } from "../shell/shell-models";
import { FOCUS } from "../spaces/space-page-parts";
import {
  BILLING_BTN,
  BILLING_BTN_PRIMARY,
  BILLING_BTN_SM,
  BillingGlyph,
  DIALOG_OVERLAY,
  DIALOG_PANEL,
  FIELD_LABEL,
} from "./billing-parts";
import { type BillingSeatSummaryDto } from "./billing-models";
import type { BillingCopy } from "./billing.copy";

function DialogHead({
  id,
  title,
  closeLabel,
  onClose,
}: {
  id: string;
  title: string;
  closeLabel: string;
  onClose: () => void;
}) {
  return (
    <div className="flex items-center gap-2.5 px-5 pt-[18px] pb-1.5">
      <DialogTitle
        id={id}
        className="m-0 text-dialog-title leading-[1.45] font-[650] text-foreground"
      >
        {title}
      </DialogTitle>
      <button
        type="button"
        aria-label={closeLabel}
        onClick={onClose}
        className={cn(
          "ml-auto grid size-8 shrink-0 cursor-pointer place-items-center rounded-[7px] border-0 bg-transparent text-meta-foreground hover:bg-state-hover-strong hover:text-foreground",
          FOCUS,
        )}
      >
        <BillingGlyph name="x" />
      </button>
    </div>
  );
}

const FOOT =
  "flex items-center gap-2 border-t border-line bg-background px-5 py-3.5";
const FOOT_NOTE =
  "text-caption tracking-normal leading-[1.45] text-meta-foreground";

export function CalcSub({ children }: { children: React.ReactNode }) {
  return (
    <small className="mt-0.5 block text-caption tracking-normal leading-[1.45] font-normal text-meta-foreground">
      {children}
    </small>
  );
}

// ── Invite beyond the seats (Final-Billing `het-cho`) ───────────────────

export interface BillingSeatInviteDialogProps {
  readonly copy: BillingCopy;
  readonly open: boolean;
  readonly workspaceName: string;
  readonly seats: BillingSeatSummaryDto | null;
  readonly emails: readonly string[];
  readonly role: "member" | "guest";
  readonly sending: boolean;
  readonly error: string | null;
  readonly onEmails: (emails: readonly string[]) => void;
  readonly onRole: (role: "member" | "guest") => void;
  readonly onSend: () => void;
  readonly onClose: () => void;
}

const EMAIL = /^[^\s@]+@[^\s@.]+(?:\.[^\s@.]+)+$/;

/** The invitation dialog that stops at the seats the account owns. */
export function BillingSeatInviteDialog(props: BillingSeatInviteDialogProps) {
  const { copy, seats, emails } = props;
  const c = copy.invite;
  const [draft, setDraft] = React.useState("");
  const [invalid, setInvalid] = React.useState<string | null>(null);
  const left = seats ? seats.total - seats.used : 0;
  const over = seats !== null && emails.length > left;
  const commit = (raw: string) => {
    const parts = raw
      .split(/[\s,;]+/)
      .map((part) => part.trim())
      .filter(Boolean);
    if (parts.length === 0) return;
    const bad = parts.find((part) => !EMAIL.test(part));
    if (bad) {
      setInvalid(bad);
      return;
    }
    setInvalid(null);
    setDraft("");
    const next = [...emails];
    for (const part of parts) if (!next.includes(part)) next.push(part);
    props.onEmails(next);
  };
  return (
    <Dialog
      open={props.open}
      onOpenChange={(next) => (next ? undefined : props.onClose())}
    >
      <DialogContent
        showCloseButton={false}
        overlayClassName={DIALOG_OVERLAY}
        aria-labelledby="inv-dlg-t"
        className={cn(DIALOG_PANEL, "dark:bg-popover")}
      >
        <DialogHead
          id="inv-dlg-t"
          title={formatCopy(c.title, { workspace: props.workspaceName })}
          closeLabel={c.close}
          onClose={props.onClose}
        />
        <DialogDescription className="sr-only">
          {c.limitDetail}
        </DialogDescription>
        <div className="flex flex-col gap-3.5 px-5 pt-3 pb-4">
          <div className="flex flex-col gap-1.5">
            <label htmlFor="inv-mail" className={FIELD_LABEL}>
              {formatCopy(c.email, { count: emails.length })}
            </label>
            <div className="box-border flex min-h-[42px] flex-wrap items-center gap-1.5 rounded-[8px] border border-line-strong px-2 py-1.5">
              {emails.map((email) => (
                <span
                  key={email}
                  className="inline-flex h-7 items-center gap-1.5 rounded-[7px] bg-state-hover-strong pr-1 pl-2 text-compact leading-[1.45] font-medium text-foreground"
                >
                  {email}
                  <button
                    type="button"
                    aria-label={formatCopy(c.remove, { email })}
                    onClick={() =>
                      props.onEmails(emails.filter((entry) => entry !== email))
                    }
                    className={cn(
                      "grid size-[18px] cursor-pointer place-items-center rounded-[4px] border-0 bg-transparent p-0 text-meta-foreground",
                      FOCUS,
                    )}
                  >
                    <BillingGlyph name="x" className="size-3" />
                  </button>
                </span>
              ))}
              <input
                id="inv-mail"
                type="text"
                value={draft}
                placeholder={c.add}
                aria-describedby="seat-msg"
                onChange={(event) => setDraft(event.target.value)}
                onKeyDown={(event) => {
                  if (event.key === "Enter" || event.key === ",") {
                    event.preventDefault();
                    commit(draft);
                  }
                }}
                onBlur={() => commit(draft)}
                className="box-content h-[26px] min-w-[100px] flex-1 border-0 bg-transparent px-0.5 py-px text-nav leading-[1.45] font-normal text-foreground outline-none placeholder:text-meta-foreground"
              />
            </div>
            {invalid ? (
              <p role="alert" className="m-0 text-crumb text-danger-text">
                {formatCopy(c.invalid, { email: invalid })}
              </p>
            ) : null}
          </div>
          <div className="flex flex-col gap-1.5">
            <label htmlFor="inv-role" className={FIELD_LABEL}>
              {c.role}
            </label>
            <Select
              value={props.role}
              onValueChange={(value) =>
                props.onRole(value === "guest" ? "guest" : "member")
              }
            >
              <SelectTrigger
                id="inv-role"
                className="w-full rounded-[8px] text-nav font-normal"
              >
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="member">{c.roles.member}</SelectItem>
                <SelectItem value="guest">{c.roles.guest}</SelectItem>
              </SelectContent>
            </Select>
          </div>
          {/* The dark wash is the artboard's amber at 12%: the product's amber token is a few levels off it. */}
          {over && seats ? (
            <div
              role="alert"
              id="seat-msg"
              className="flex items-start gap-2.5 rounded-[10px] border border-warning-text/40 bg-warning-subtle p-3 dark:bg-[rgb(242_193_78/0.12)] text-compact leading-[1.45] text-foreground"
            >
              <BillingGlyph name="warn" className="mt-0.5 text-warning-text" />
              <div>
                <b className="block font-[650]">
                  {formatCopy(c.limit, { left: Math.max(0, left) })}
                </b>
                <small className="mt-[3px] block text-caption tracking-normal leading-[1.5] text-muted-foreground">
                  {formatCopy(c.limitDetail, {
                    others: seats.sharedWith.join(", "),
                    used: seats.used,
                    total: seats.total,
                  })}
                </small>
                <div className="mt-2.5 flex gap-2">
                  <button
                    type="button"
                    onClick={() =>
                      props.onEmails(emails.slice(0, Math.max(0, left)))
                    }
                    className={cn(BILLING_BTN_SM, "dark:bg-popover")}
                  >
                    {c.trim}
                  </button>
                </div>
              </div>
            </div>
          ) : null}
          {props.error ? (
            <p role="alert" className="m-0 text-compact text-danger-text">
              {props.error}
            </p>
          ) : null}
        </div>
        <div className={FOOT}>
          <small className={FOOT_NOTE}>
            {formatCopy(c.foot, { count: emails.length })}
          </small>
          <span className="grow" />
          <button
            type="button"
            onClick={props.onClose}
            className={cn(BILLING_BTN, "dark:bg-popover")}
          >
            {c.cancel}
          </button>
          <button
            type="button"
            disabled={emails.length === 0 || over || props.sending}
            aria-describedby={over ? "seat-msg" : undefined}
            onClick={props.onSend}
            className={BILLING_BTN_PRIMARY}
          >
            {formatCopy(c.send, { count: emails.length })}
          </button>
        </div>
      </DialogContent>
    </Dialog>
  );
}
