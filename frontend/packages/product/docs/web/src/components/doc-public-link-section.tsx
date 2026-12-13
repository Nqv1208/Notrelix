import { useEffect, useState, type ReactNode } from "react";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
  cn,
} from "@notrelix/ui-web";
import { fillDocCopy, type DocPageCopy } from "./doc-page.copy";
import type { DocPageCallbacks, DocPublicLinkView } from "./doc-page-models";

const BUTTON =
  "inline-flex h-8 items-center gap-1.5 rounded-[7px] border border-line-strong bg-doc-panel px-3 text-compact leading-[1.45] font-medium text-foreground outline-none hover:bg-state-hover-strong focus-visible:ring-2 focus-visible:ring-focus-ring disabled:cursor-default disabled:opacity-60";

const PRIMARY =
  "border-primary bg-brand-solid text-brand-solid-foreground hover:bg-brand-solid";

const DAYS = [7, 30, 90] as const;

function dayOf(iso: string | null): string {
  if (!iso) return "—";
  const date = new Date(iso);
  const pad = (value: number) => String(value).padStart(2, "0");
  return `${pad(date.getDate())}/${pad(date.getMonth() + 1)}/${date.getFullYear()}`;
}

/**
 * The public page link of the Share dialog (owner decision 2026-12-06): off when the workspace turned public links off,
 * otherwise the page's open links with Turn off, and a Create that grows in place into the address, shown once, with
 * Copy. Only a person who may share the page is offered it.
 */
export function DocPublicLinkSection({
  copy,
  view,
  callbacks,
}: {
  readonly copy: DocPageCopy;
  readonly view: DocPublicLinkView;
  readonly callbacks?: DocPageCallbacks;
}): ReactNode {
  const c = copy.share.publicLink;
  const [days, setDays] = useState<number>(7);
  const [confirming, setConfirming] = useState<{
    readonly id: string;
    readonly action: "revoke" | "rotate";
  } | null>(null);
  const [copied, setCopied] = useState(false);

  useEffect(() => {
    if (!copied) return undefined;
    const timer = window.setTimeout(() => setCopied(false), 2500);
    return () => window.clearTimeout(timer);
  }, [copied]);

  const copyAddress = () => {
    if (!view.createdUrl) return;
    void Promise.resolve(callbacks?.onPublicLinkCopy?.(view.createdUrl)).then(
      () => setCopied(true),
      () => undefined,
    );
  };

  let body: ReactNode;
  if (view.status === "loading" || view.allowed === null) {
    body = (
      <p role="status" className="m-0 text-crumb text-meta-foreground">
        {c.loading}
      </p>
    );
  } else if (view.status === "error") {
    body = (
      <p
        role="alert"
        className="m-0 flex items-center gap-2 text-crumb text-danger-text"
      >
        {c.error}
        <button
          type="button"
          onClick={callbacks?.onPublicLinkRetry}
          className={BUTTON}
        >
          {c.retry}
        </button>
      </p>
    );
  } else if (!view.allowed && view.links.length === 0) {
    body = <p className="m-0 text-crumb text-meta-foreground">{c.off}</p>;
  } else {
    body = (
      <div className="flex flex-col gap-2.5">
        {!view.allowed ? (
          <p className="m-0 text-crumb text-meta-foreground">{c.off}</p>
        ) : null}
        {view.createdUrl ? (
          <div className="flex flex-col gap-1.5 rounded-[9px] bg-doc-notice p-3">
            <div className="flex gap-2">
              <input
                type="text"
                readOnly
                aria-label={c.address}
                value={view.createdUrl}
                onFocus={(event) => event.currentTarget.select()}
                className="box-border h-8 min-w-0 flex-1 rounded-[7px] border border-line-strong bg-doc-panel px-2.5 text-compact text-foreground outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
              />
              <button
                type="button"
                onClick={copyAddress}
                className={cn(BUTTON, PRIMARY)}
              >
                {copied ? c.copied : c.copy}
              </button>
            </div>
            <p
              role="status"
              className="m-0 text-crumb leading-[1.5] text-doc-body"
            >
              {c.created}
            </p>
            <div>
              <button
                type="button"
                onClick={callbacks?.onPublicLinkDismiss}
                className={BUTTON}
              >
                {c.doneCreated}
              </button>
            </div>
          </div>
        ) : null}
        {view.links.length === 0 && !view.createdUrl ? (
          <p className="m-0 text-crumb text-meta-foreground">{c.none}</p>
        ) : null}
        {view.links.map((link) => (
          <div
            key={link.id}
            className="flex flex-wrap items-center gap-2 rounded-[9px] border border-line-strong px-3 py-2"
          >
            <span className="text-compact text-foreground">
              {fillDocCopy(c.active, { date: dayOf(link.expiresAt) })}
            </span>
            <span className="flex-1" />
            {confirming?.id === link.id ? (
              <span className="flex flex-wrap items-center gap-2">
                <span role="alert" className="text-crumb text-foreground">
                  {confirming.action === "rotate" ? c.rotateAsk : c.revokeAsk}
                </span>
                <button
                  type="button"
                  disabled={view.busy}
                  onClick={() => {
                    if (confirming.action === "rotate")
                      callbacks?.onPublicLinkRotate?.(link.id);
                    else callbacks?.onPublicLinkRevoke?.(link.id);
                    setConfirming(null);
                  }}
                  className={cn(BUTTON, PRIMARY)}
                >
                  {confirming.action === "rotate"
                    ? c.rotateConfirm
                    : c.revokeConfirm}
                </button>
                <button
                  type="button"
                  onClick={() => setConfirming(null)}
                  className={BUTTON}
                >
                  {c.revokeCancel}
                </button>
              </span>
            ) : (
              <span className="flex flex-wrap items-center gap-2">
                {callbacks?.onPublicLinkRotate ? (
                  <button
                    type="button"
                    disabled={view.busy}
                    onClick={() =>
                      setConfirming({ id: link.id, action: "rotate" })
                    }
                    className={BUTTON}
                  >
                    {c.rotate}
                  </button>
                ) : null}
                <button
                  type="button"
                  disabled={view.busy}
                  onClick={() =>
                    setConfirming({ id: link.id, action: "revoke" })
                  }
                  className={BUTTON}
                >
                  {c.revoke}
                </button>
              </span>
            )}
          </div>
        ))}
        {view.allowed && !view.createdUrl ? (
          <div className="flex flex-wrap items-center gap-2">
            <label
              htmlFor="doc-public-days"
              className="text-crumb text-meta-foreground"
            >
              {c.expiryLabel}
            </label>
            <Select
              value={String(days)}
              onValueChange={(value) => setDays(Number(value))}
            >
              <SelectTrigger
                id="doc-public-days"
                size="sm"
                className="rounded-[7px] bg-doc-panel px-2 shadow-none"
              >
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                {DAYS.map((value) => (
                  <SelectItem key={value} value={String(value)}>
                    {value === 7 ? c.days7 : value === 30 ? c.days30 : c.days90}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
            <button
              type="button"
              disabled={view.busy}
              onClick={() => callbacks?.onPublicLinkCreate?.(days)}
              className={cn(BUTTON, PRIMARY)}
            >
              {view.busy ? c.creating : c.create}
            </button>
          </div>
        ) : null}
        {view.failed ? (
          <p role="alert" className="m-0 text-crumb text-danger-text">
            {view.failed === "create"
              ? c.createFailed
              : view.failed === "rotate"
                ? c.rotateFailed
                : c.revokeFailed}
          </p>
        ) : null}
      </div>
    );
  }

  return (
    <section
      aria-labelledby="doc-public-title"
      className="flex flex-col gap-2 rounded-[10px] bg-background p-3"
    >
      <div>
        <h3
          id="doc-public-title"
          className="m-0 text-nav leading-[1.45] font-semibold"
        >
          {c.title}
        </h3>
        <p className="m-0 text-metadata leading-[1.45] text-meta-foreground tracking-normal">
          {c.hint}
        </p>
      </div>
      {body}
    </section>
  );
}
