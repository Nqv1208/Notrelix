import * as React from "react";
import { cn } from "@notrelix/ui-web";

import type { AccountService } from "../../core/api/account.service";
import { adminFailureOf } from "../../core/administration";
import { BTN, BTN_PRIMARY, FOCUS } from "../shared/account-parts";
import type { AccountAdminCopy } from "./account-admin.copy";
import { PANEL } from "./account-admin-frame";

type State =
  | { status: "loading" }
  | { status: "joined"; accountId: string; alreadyMember: boolean }
  | { status: "invalid" }
  | { status: "error" };

export interface AccountInvitationAcceptSurfaceProps {
  readonly copy: AccountAdminCopy;
  readonly service: AccountService;
  /** The token of the link; the person is signed in already (the route guards it). */
  readonly token: string;
  readonly onOpen: (accountId: string) => void;
  readonly onHome: () => void;
}

/** The page behind an invitation link: accepts once, then says joined, or one generic refusal. */
export function AccountInvitationAcceptSurface({
  copy,
  service,
  token,
  onOpen,
  onHome,
}: AccountInvitationAcceptSurfaceProps) {
  const t = copy.administration.accept;
  const [state, setState] = React.useState<State>(
    token ? { status: "loading" } : { status: "invalid" },
  );
  const [attempt, setAttempt] = React.useState(0);
  // The token is single use: a repeated effect must not spend it twice.
  const spent = React.useRef<string | null>(null);

  React.useEffect(() => {
    const key = `${token}#${attempt}`;
    if (!token || spent.current === key) return;
    spent.current = key;
    setState({ status: "loading" });
    service.acceptInvitation(token).then(
      (answer) => setState({ status: "joined", ...answer }),
      (error: unknown) =>
        setState({
          status: adminFailureOf(error) === "not-found" ? "invalid" : "error",
        }),
    );
  }, [service, token, attempt]);

  let body: React.ReactNode;
  if (state.status === "loading")
    body = (
      <p
        role="status"
        aria-busy="true"
        className="m-0 text-nav text-muted-foreground"
      >
        {t.loading}
      </p>
    );
  else if (state.status === "joined")
    body = (
      <>
        <h1 className="m-0 text-section-heading font-[650]">
          {state.alreadyMember ? t.alreadyMemberTitle : t.successTitle}
        </h1>
        <button
          type="button"
          onClick={() => onOpen(state.accountId)}
          className={cn(BTN_PRIMARY, FOCUS)}
        >
          {t.open}
        </button>
      </>
    );
  else if (state.status === "invalid")
    body = (
      <>
        <h1 className="m-0 text-section-heading font-[650]">
          {t.invalidTitle}
        </h1>
        <p
          role="alert"
          className="m-0 max-w-[44ch] text-nav leading-[1.55] text-meta-foreground"
        >
          {token ? t.invalidBody : t.missingToken}
        </p>
        <button type="button" onClick={onHome} className={cn(BTN, FOCUS)}>
          {t.home}
        </button>
      </>
    );
  else
    body = (
      <>
        <h1 className="m-0 text-section-heading font-[650]">{t.errorTitle}</h1>
        <p role="alert" className="m-0 text-nav text-meta-foreground">
          {t.errorBody}
        </p>
        <button
          type="button"
          onClick={() => setAttempt((n) => n + 1)}
          className={cn(BTN_PRIMARY, FOCUS)}
        >
          {t.retry}
        </button>
      </>
    );

  return (
    <main className="flex min-h-screen items-center justify-center p-7 max-sm:p-4">
      <div
        className={cn(
          "flex max-w-[520px] flex-col items-center gap-3 rounded-[14px] border border-line-strong px-6 py-11 text-center",
          PANEL,
        )}
      >
        {body}
      </div>
    </main>
  );
}
