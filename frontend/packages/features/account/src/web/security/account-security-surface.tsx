import * as React from "react";
import {
  KeyRound,
  Laptop,
  Lock,
  ShieldCheck,
  Smartphone,
  Tablet,
  type LucideIcon,
} from "lucide-react";
import { Skeleton, cn, useIsMobile } from "@notrelix/ui-web";
import {
  BTN_DANGER,
  BTN_PRIMARY,
  BTN_SM,
  FOCUS,
  INPUT,
  LINK_BUTTON_DANGER,
  LoadError,
  PageHead,
  Tag,
  Toast,
} from "../shared/account-parts";
import {
  fillCopy,
  pluralCopy,
  type AccountSection,
} from "../shared/account-surface-model";
import {
  AccountPasswordChangedPanel,
  AccountPasswordPanel,
  AccountSetPasswordPanel,
  type AccountPasswordError,
  type AccountPasswordSubmission,
} from "./account-password-panel";
import { AccountQrCode } from "./account-qr-code";
import type { AccountSecurityCopy } from "./account-security.copy";

export type {
  AccountPasswordError,
  AccountPasswordSubmission,
} from "./account-password-panel";

export interface AccountSessionView {
  readonly id: string;
  readonly device: string;
  readonly kind: "desktop" | "phone" | "tablet";
  /** The device in your hands, in use right now. */
  readonly isCurrent: boolean;
  /** ISO timestamp of the sign-in; the producer has no place and no last-active time. */
  readonly signedInAt: string;
}

/** One line of the person's own security history. */
export interface AccountActivityView {
  readonly id: string;
  readonly type: string;
  readonly occurredAt: string;
  readonly device: string;
  readonly ipAddress: string | null;
}

/**
 * A step of turning two-factor on or of a sensitive change. `wait` is the
 * seconds a throttled step must wait (429); never a count of tries left.
 */
export type AccountSecurityFlow =
  | {
      readonly kind: "enroll";
      readonly secret: string;
      readonly otpAuthUri: string;
      readonly error:
        "wrong" | "wait" | "failed" | "expired" | "requiredByAccount" | null;
      readonly wait?: number;
    }
  | {
      readonly kind: "stepUp";
      /** What the proof is for: two-factor on or off, fresh backup codes, or ending every other device. */
      readonly purpose:
        | "enroll"
        | "disable"
        | "renew"
        | "others"
        | "link"
        | "unlink"
        | "setPassword"
        | "changeEmail";
      /** `link` and `unlink`: the provider the proof is for. */
      readonly provider?: string;
      readonly factor: "code" | "password" | "provider";
      /** `provider`: the linked providers the person can confirm with (the producer names them). */
      readonly providers?: readonly string[];
      /** `expired`: the earlier verification is gone (out of tries or too old); a fresh one is open. `requiredByAccount`: turning two-factor off is refused while an Account requires it. */
      readonly error:
        "wrong" | "wait" | "failed" | "expired" | "requiredByAccount" | null;
      readonly wait?: number;
    }
  | {
      readonly kind: "codes";
      readonly codes: readonly string[];
      /** Turning two-factor on signed out this many other devices; absent for fresh codes alone. */
      readonly othersEnded?: number;
    }
  | {
      /** Changing the password; `needsCode` while two-factor is on. */
      readonly kind: "password";
      readonly needsCode: boolean;
      readonly error: AccountPasswordError | null;
      readonly wait?: number;
    }
  /** Choosing a first password, the proof of presence already in hand. */
  | {
      readonly kind: "setPassword";
      readonly error: AccountPasswordError | null;
      readonly wait?: number;
    }
  /** The password changed and every session, this one too, was ended. */
  | { readonly kind: "passwordChanged" }
  /** Two-factor is off and every session, this one too, was ended. */
  | { readonly kind: "twoFactorOff" }
  /** Asking before this device is signed out. */
  | { readonly kind: "signOutThis" };

export interface AccountSecurityData {
  /** The person has a password to sign in with (absent = yes). */
  readonly hasPassword?: boolean;
  /** The providers the person signed in with ("Google", "GitHub"); absent = none. */
  readonly linkedProviders?: readonly string[];
  /** The single sign-on provider that owns the password; `null` = none. */
  readonly ssoProvider: string | null;
  readonly email: string;
  readonly workspaceName: string;
  readonly twoFactorEnabled: boolean;
  readonly backupCodesLeft: number;
  readonly sessions: readonly AccountSessionView[];
  /** "Now" for the relative times; the producer's clock. */
  readonly now: string;
  /** The person's own recent security history, newest first. */
  readonly activity?: readonly AccountActivityView[];
  /** More activity lines can be loaded. */
  readonly activityHasMore?: boolean;
  /** The Account's MFA requirement; absent = the page could not read it, so no block is drawn. */
  readonly accountMfaPolicy?: {
    readonly required: boolean;
    /** Only the Account Owner turns it on or off; anyone else reads it. */
    readonly canChange: boolean;
  };
}

export interface AccountSecuritySurfaceProps {
  readonly copy: AccountSecurityCopy;
  readonly security: AccountSection<AccountSecurityData>;
  /** An action is running: its buttons wait. */
  readonly busy: boolean;
  readonly actionError: boolean;
  /** The text of the toast at the foot of the page; `null` = none. */
  readonly notice: string | null;
  /** The step of two-factor or a sensitive change in progress; `null`/absent = none. */
  readonly flow?: AccountSecurityFlow | null;
  readonly onSetTwoFactor: (enabled: boolean) => void;
  /** The Owner requires (or stops requiring) two-factor for the whole Account. */
  readonly onSetAccountMfaPolicy?: (required: boolean) => void;
  /** The Account's single sign-on block (`AccountSsoSection`), drawn under the two-factor policy; absent = none. */
  readonly ssoSlot?: React.ReactNode;
  /** Opens the change of password; absent = the account cannot change it here. */
  readonly onChangePassword?: () => void;
  /** Starts setting a first password (the proof comes first); absent = the page cannot do it. */
  readonly onSetPassword?: () => void;
  readonly onSubmitFirstPassword?: (next: string) => void;
  readonly onSubmitNewPassword?: (
    submission: AccountPasswordSubmission,
  ) => void;
  /** After a change of password or turning two-factor off: leaves for the sign-in page. */
  readonly onPasswordChangedContinue?: () => void;
  /** Answers the open step: the authenticator's digits or a backup code. */
  readonly onSubmitCode?: (code: string) => void;
  readonly onSubmitPassword?: (password: string) => void;
  /** Leaves for the provider to confirm there (the step's `factor` is `provider`). */
  readonly onStartProviderStepUp?: (provider: string) => void;
  readonly onCloseFlow?: () => void;
  /** Signs this device out after the confirmation. */
  readonly onConfirmSignOutThis?: () => void;
  readonly onLoadMoreActivity?: () => void;
  readonly onRenewBackupCodes: () => void;
  readonly onSignOut: (sessionId: string) => void;
  readonly onSignOutOthers: () => void;
  readonly onRetry: () => void;
}

const SESSION_ICON: Record<AccountSessionView["kind"], LucideIcon> = {
  desktop: Laptop,
  phone: Smartphone,
  tablet: Tablet,
};

/** "2 giờ trước": the age of an instant against the producer's now. */
export function relativeAge(
  copy: AccountSecurityCopy,
  at: string,
  now: string,
): string {
  const minutes = Math.max(
    0,
    Math.round((Date.parse(now) - Date.parse(at)) / 60_000),
  );
  if (minutes < 1) return copy.time.now;
  if (minutes < 60)
    return pluralCopy(
      { one: copy.time.minutes_one, other: copy.time.minutes_other },
      minutes,
    );
  const hours = Math.round(minutes / 60);
  if (hours < 24)
    return pluralCopy(
      { one: copy.time.hours_one, other: copy.time.hours_other },
      hours,
    );
  return pluralCopy(
    { one: copy.time.days_one, other: copy.time.days_other },
    Math.round(hours / 24),
  );
}

function Icon({ icon: Glyph }: { icon: LucideIcon }) {
  return (
    <span
      aria-hidden="true"
      className="grid size-9 shrink-0 place-items-center rounded-[9px] border border-line bg-background text-muted-foreground max-sm:hidden"
    >
      <Glyph className="size-4" strokeWidth={1.8} />
    </span>
  );
}

/** Phone (`Account-Security`): an outline button is 44 px with a 12 px corner, a text action has no frame. */
const PHONE_OUT =
  "max-md:h-11 max-md:rounded-[12px] max-md:px-4 max-md:text-(length:--type-scale-15) max-md:font-medium";
/** Phone (`.stt`): a 24 px status pill. */
const PHONE_CHIP =
  "max-md:h-6 max-md:rounded-[12px] max-md:px-2.5 max-md:text-xs";
const PHONE_PRIMARY =
  "max-md:border-primary max-md:bg-primary max-md:dark:bg-primary max-md:font-semibold max-md:text-primary-foreground";
const PHONE_TEXT_ACTION =
  "max-md:h-11 max-md:rounded-[12px] max-md:border-0 max-md:bg-transparent max-md:dark:bg-transparent max-md:px-3.5 max-md:text-(length:--type-scale-15) max-md:font-semibold max-md:text-link";

function Block({
  titleId,
  title,
  aside,
  phoneAside = "chip",
  children,
}: {
  titleId: string;
  title: string;
  aside: React.ReactNode;
  /** Phone: the aside is the status chip of the first row (`chip`) or ends the group label (`label`). */
  phoneAside?: "chip" | "label";
  children: React.ReactNode;
}) {
  const phone = useIsMobile();
  if (phone) {
    return (
      <section aria-labelledby={titleId} className="flex flex-col">
        <h3
          id={titleId}
          className="m-0 px-8 pt-5 pb-2 text-(length:--type-scale-13) leading-[18px] font-medium text-muted-foreground first:pt-3"
        >
          {title}
          {phoneAside === "label" ? <> · {aside}</> : null}
        </h3>
        <div className="mx-4 overflow-hidden rounded-[14px] bg-popover dark:bg-card">
          {children}
        </div>
      </section>
    );
  }
  return (
    <section
      aria-labelledby={titleId}
      className="rounded-[12px] border border-line bg-popover dark:bg-card"
    >
      <div className="flex items-center gap-2.5 border-b border-line px-4 py-[13px] max-sm:flex-wrap max-sm:gap-y-1">
        <h3
          id={titleId}
          className="m-0 text-body leading-[1.45] font-semibold text-foreground"
        >
          {title}
        </h3>
        {aside}
      </div>
      <div>{children}</div>
    </section>
  );
}

function Row({
  icon,
  title,
  text,
  control,
  chip,
  phoneLayout = "stack",
}: {
  icon: LucideIcon;
  title: React.ReactNode;
  text: string;
  control: React.ReactNode;
  /** Phone: the status chip beside the title. */
  chip?: React.ReactNode;
  /** Phone: the action under the text (`stack`), beside it (`side`), or the text on the right (`meta`). */
  phoneLayout?: "stack" | "side" | "meta";
}) {
  const phone = useIsMobile();
  if (phone) {
    const rule =
      "relative not-first:before:absolute not-first:before:top-0 not-first:before:right-0 not-first:before:left-4 not-first:before:h-px not-first:before:bg-line";
    if (phoneLayout === "stack")
      return (
        <div data-f="row" className={cn("px-4 py-4", rule)}>
          <div className="flex items-center gap-2">
            <b className="flex-1 text-base leading-[22px] font-semibold text-foreground">
              {title}
            </b>
            {chip}
          </div>
          <p className="m-0 mt-0.5 text-sm leading-5 text-muted-foreground">
            {text}
          </p>
          {control ? (
            <div className="mt-3 flex [&>*]:w-full [&>*]:justify-center">
              {control}
            </div>
          ) : null}
        </div>
      );
    if (phoneLayout === "meta")
      return (
        <div
          data-f="row"
          className={cn("flex min-h-[52px] items-center gap-3 px-4 py-2", rule)}
        >
          <b className="min-w-0 flex-1 text-base leading-[22px] font-normal text-foreground">
            {title}
          </b>
          <small className="max-w-[60%] text-right text-(length:--type-scale-13) leading-[18px] text-muted-foreground">
            {text}
          </small>
        </div>
      );
    return (
      <div
        data-f="row"
        className={cn("flex min-h-16 items-center gap-3 px-4 py-2", rule)}
      >
        <span className="min-w-0 flex-1">
          <b className="block truncate text-base leading-[22px] font-semibold text-foreground">
            {title}
          </b>
          <small className="mt-0.5 block truncate text-(length:--type-scale-13) leading-[18px] text-muted-foreground">
            {text}
          </small>
        </span>
        {control}
      </div>
    );
  }
  return (
    <div
      data-f="row"
      className="flex items-center gap-3 border-t border-line px-4 py-[11px] first:border-t-0 max-sm:flex-wrap max-sm:gap-y-2"
    >
      <Icon icon={icon} />
      <span className="min-w-0 flex-1 max-sm:basis-full">
        <b className="block text-nav leading-[1.45] font-semibold text-foreground">
          {title}
        </b>
        <small className="block text-xs leading-[1.45] text-meta-foreground">
          {text}
        </small>
      </span>
      {/* Narrow screens: the icon tile is gone and the action drops under the text. */}
      {control ? (
        <div className="contents max-sm:flex max-sm:min-h-11 max-sm:items-center max-sm:gap-2">
          {control}
        </div>
      ) : null}
    </div>
  );
}

/** The step in progress: add the authenticator, prove who is asking, or keep the new backup codes. */
export function FlowPanel({
  copy,
  flow,
  busy,
  onSubmitCode,
  onSubmitPassword,
  onStartProvider,
  onClose,
}: {
  copy: AccountSecurityCopy;
  flow: Exclude<
    AccountSecurityFlow,
    | { kind: "password" }
    | { kind: "setPassword" }
    | { kind: "passwordChanged" }
    | { kind: "twoFactorOff" }
    | { kind: "signOutThis" }
  >;
  busy: boolean;
  onSubmitCode?: (code: string) => void;
  onSubmitPassword?: (password: string) => void;
  onStartProvider?: (provider: string) => void;
  onClose?: () => void;
}) {
  const [value, setValue] = React.useState("");
  const inputId = React.useId();
  const inputRef = React.useRef<HTMLInputElement>(null);
  const providerRef = React.useRef<HTMLButtonElement>(null);
  const usesProvider = flow.kind === "stepUp" && flow.factor === "provider";
  const doneRef = React.useRef<HTMLButtonElement>(null);
  const t = copy.flow;
  // The step opens in place: focus lands on what the person does next (the code field, or the
  // button that confirms the backup codes were saved).
  const focusKey =
    flow.kind === "stepUp" ? `stepUp-${flow.purpose}` : flow.kind;
  const confirmsCodes = flow.kind === "codes";
  React.useEffect(() => {
    (confirmsCodes
      ? doneRef
      : usesProvider
        ? providerRef
        : inputRef
    ).current?.focus();
  }, [focusKey, confirmsCodes, usesProvider]);
  if (flow.kind === "codes")
    return (
      <section
        aria-label={t.codesTitle}
        className="rounded-[12px] border border-line bg-popover p-4 dark:bg-card"
      >
        <b className="block text-body font-semibold text-foreground">
          {t.codesTitle}
        </b>
        <p className="m-0 mt-1 text-crumb text-muted-foreground">
          {t.codesText}
        </p>
        {flow.othersEnded === undefined ? null : (
          <p
            role="status"
            className="m-0 mt-1 text-crumb text-muted-foreground"
          >
            {flow.othersEnded > 0
              ? pluralCopy(
                  { one: t.codesOthers_one, other: t.codesOthers_other },
                  flow.othersEnded,
                )
              : copy.others.nobody}
          </p>
        )}
        <ul className="m-0 mt-2.5 grid list-none grid-cols-2 gap-1.5 p-0 font-mono text-nav">
          {flow.codes.map((code) => (
            <li key={code}>{code}</li>
          ))}
        </ul>
        <button
          ref={doneRef}
          type="button"
          onClick={onClose}
          className={cn(BTN_SM, FOCUS, "mt-3")}
        >
          {t.done}
        </button>
      </section>
    );
  const usesPassword = flow.kind === "stepUp" && flow.factor === "password";
  const providers = flow.kind === "stepUp" ? (flow.providers ?? []) : [];
  const failure =
    flow.error === "wrong"
      ? usesPassword
        ? t.wrongPassword
        : t.wrongCode
      : flow.error === "expired" && !usesProvider
        ? t.expired
        : flow.error === "wait"
          ? fillCopy(t.wait, { seconds: flow.wait ?? 0 })
          : flow.error === "requiredByAccount"
            ? t.requiredByAccount
            : flow.error === "failed" || flow.error === "expired"
              ? usesProvider && providers.length > 0
                ? fillCopy(t.providerFailed, {
                    provider: providers.join(" / "),
                  })
                : copy.actionError
              : null;
  const title =
    flow.kind === "enroll"
      ? t.enrollTitle
      : flow.purpose === "enroll"
        ? t.enrollProofTitle
        : flow.purpose === "disable"
          ? t.disableTitle
          : flow.purpose === "others"
            ? t.othersTitle
            : flow.purpose === "link"
              ? fillCopy(t.linkTitle, { provider: flow.provider ?? "" })
              : flow.purpose === "unlink"
                ? fillCopy(t.unlinkTitle, { provider: flow.provider ?? "" })
                : flow.purpose === "setPassword"
                  ? t.setPasswordTitle
                  : flow.purpose === "changeEmail"
                    ? copy.email.proofTitle
                    : t.renewTitle;
  return (
    <section
      aria-label={title}
      className="rounded-[12px] border border-line bg-popover p-4 dark:bg-card"
    >
      <b className="block text-body font-semibold text-foreground">{title}</b>
      {flow.kind === "enroll" ? (
        <>
          <p className="m-0 mt-1 text-crumb text-muted-foreground">
            {t.enrollText}
          </p>
          {flow.otpAuthUri ? (
            <AccountQrCode
              value={flow.otpAuthUri}
              label={t.qrLabel}
              className="mt-3 size-[168px] rounded-[8px] border border-line"
            />
          ) : null}
          <p className="m-0 mt-3 text-xs text-meta-foreground">
            {t.secretLabel}
          </p>
          <p
            data-f="secret"
            className="m-0 mt-1 font-mono text-nav break-all select-all"
          >
            {flow.secret}
          </p>
        </>
      ) : (
        <p className="m-0 mt-1 text-crumb text-muted-foreground">
          {flow.purpose === "disable" ? `${t.disableText} ` : null}
          {flow.purpose === "enroll" ? `${t.enrollProofText} ` : null}
          {flow.purpose === "unlink"
            ? `${fillCopy(t.unlinkText, { provider: flow.provider ?? "" })} `
            : null}
          {usesProvider
            ? providers.length > 0
              ? t.providerText
              : t.providerNone
            : usesPassword
              ? t.passwordText
              : t.codeText}
        </p>
      )}
      {usesProvider ? (
        <div className="mt-2.5 flex flex-wrap items-center gap-2.5">
          {providers.map((provider, index) => (
            <button
              key={provider}
              ref={index === 0 ? providerRef : undefined}
              type="button"
              disabled={busy}
              onClick={() => onStartProvider?.(provider)}
              className={cn(BTN_PRIMARY, FOCUS)}
            >
              {fillCopy(t.providerButton, { provider })}
            </button>
          ))}
          <button type="button" onClick={onClose} className={cn(BTN_SM, FOCUS)}>
            {t.cancel}
          </button>
        </div>
      ) : (
        <form
          noValidate
          className="mt-2.5 flex flex-wrap items-end gap-2.5"
          onSubmit={(event) => {
            event.preventDefault();
            if (!value) return;
            if (usesPassword) onSubmitPassword?.(value);
            else onSubmitCode?.(value);
            setValue("");
          }}
        >
          <div className="flex flex-col gap-1">
            <label htmlFor={inputId} className="text-xs font-semibold">
              {usesPassword ? t.passwordLabel : t.codeLabel}
            </label>
            <input
              ref={inputRef}
              id={inputId}
              type={usesPassword ? "password" : "text"}
              autoComplete={usesPassword ? "current-password" : "one-time-code"}
              inputMode={usesPassword ? undefined : "numeric"}
              value={value}
              aria-invalid={failure ? true : undefined}
              onChange={(event) => setValue(event.target.value)}
              className={cn(INPUT, "min-w-[200px]")}
            />
          </div>
          <button
            type="submit"
            disabled={busy || !value || flow.error === "wait"}
            className={cn(
              flow.kind === "stepUp" &&
                (flow.purpose === "disable" || flow.purpose === "unlink")
                ? BTN_DANGER
                : BTN_PRIMARY,
              FOCUS,
            )}
          >
            {t.confirm}
          </button>
          <button type="button" onClick={onClose} className={cn(BTN_SM, FOCUS)}>
            {t.cancel}
          </button>
        </form>
      )}
      {failure ? (
        <p role="alert" className="m-0 mt-2 text-crumb text-danger-text">
          {failure}
        </p>
      ) : null}
    </section>
  );
}

/** Two-factor is off; the producer ended every session, this one too, so the next step is signing in again. */
function TwoFactorOffPanel({
  copy,
  onContinue,
}: {
  copy: AccountSecurityCopy;
  onContinue?: () => void;
}) {
  const t = copy.flow;
  const continueRef = React.useRef<HTMLButtonElement>(null);
  React.useEffect(() => {
    continueRef.current?.focus();
  }, []);
  return (
    <section
      aria-label={t.disabledTitle}
      className="rounded-[12px] border border-line bg-popover p-4 dark:bg-card"
    >
      <b className="block text-body font-semibold text-foreground">
        {t.disabledTitle}
      </b>
      <p role="status" className="m-0 mt-1 text-crumb text-muted-foreground">
        {t.disabledText}
      </p>
      <button
        ref={continueRef}
        type="button"
        onClick={onContinue}
        className={cn(BTN_PRIMARY, FOCUS, "mt-3")}
      >
        {t.signInAgain}
      </button>
    </section>
  );
}

/** Signing out of the device in hand ends the session at once: ask first, with the safe answer focused. */
function SignOutThisPanel({
  copy,
  busy,
  onConfirm,
  onClose,
}: {
  copy: AccountSecurityCopy;
  busy: boolean;
  onConfirm?: () => void;
  onClose?: () => void;
}) {
  const cancelRef = React.useRef<HTMLButtonElement>(null);
  React.useEffect(() => {
    cancelRef.current?.focus();
  }, []);
  const t = copy.flow;
  return (
    <section
      aria-label={t.signOutThisTitle}
      className="rounded-[12px] border border-line bg-popover p-4 dark:bg-card"
    >
      <b className="block text-body font-semibold text-foreground">
        {t.signOutThisTitle}
      </b>
      <p className="m-0 mt-1 text-crumb text-muted-foreground">
        {t.signOutThisText}
      </p>
      <div className="mt-3 flex flex-wrap items-center gap-2.5">
        <button
          type="button"
          disabled={busy}
          onClick={onConfirm}
          className={cn(BTN_DANGER, FOCUS)}
        >
          {t.signOutThisConfirm}
        </button>
        <button
          ref={cancelRef}
          type="button"
          onClick={onClose}
          className={cn(BTN_SM, FOCUS)}
        >
          {t.cancel}
        </button>
      </div>
    </section>
  );
}

function SecurityBody({
  copy,
  data,
  busy,
  actionError,
  notice,
  flow,
  onChangePassword,
  onSetPassword,
  onSubmitFirstPassword,
  onSubmitNewPassword,
  onPasswordChangedContinue,
  onSetTwoFactor,
  onSetAccountMfaPolicy,
  ssoSlot,
  onSubmitCode,
  onSubmitPassword,
  onStartProviderStepUp,
  onCloseFlow,
  onConfirmSignOutThis,
  onLoadMoreActivity,
  onRenewBackupCodes,
  onSignOut,
  onSignOutOthers,
}: Omit<AccountSecuritySurfaceProps, "security" | "onRetry"> & {
  data: AccountSecurityData;
}) {
  const ids = {
    password: React.useId(),
    twoFactor: React.useId(),
    policy: React.useId(),
    sessions: React.useId(),
    others: React.useId(),
    othersText: React.useId(),
    activity: React.useId(),
  };
  const others = data.sessions.filter((session) => !session.isCurrent);
  const current = data.sessions.find((session) => session.isCurrent);
  // Signs in with a provider only: there is no password to change, one can be set.
  const noPassword =
    data.hasPassword === false && (data.linkedProviders ?? []).length > 0;
  const phone = useIsMobile();
  const othersText =
    others.length > 0
      ? fillCopy(copy.others.text, {
          others: others
            .map((session) => shortName(session))
            .join(copy.others.and),
          current: current ? shortName(current) : "",
        })
      : copy.others.nobody;
  return (
    <>
      <Block
        titleId={ids.password}
        title={copy.password.title}
        aside={
          data.ssoProvider ? (
            <Tag>
              {fillCopy(copy.password.managed, {
                workspace: data.workspaceName,
              })}
            </Tag>
          ) : null
        }
      >
        <Row
          icon={Lock}
          chip={
            data.ssoProvider ? (
              <Tag className={PHONE_CHIP}>
                {fillCopy(copy.password.managed, {
                  workspace: data.workspaceName,
                })}
              </Tag>
            ) : null
          }
          title={
            data.ssoProvider
              ? fillCopy(copy.password.ssoTitle, {
                  provider: data.ssoProvider,
                })
              : noPassword
                ? copy.password.noneTitle
                : copy.password.localTitle
          }
          text={
            data.ssoProvider
              ? fillCopy(copy.password.ssoText, {
                  email: data.email,
                  provider: data.ssoProvider,
                })
              : noPassword
                ? fillCopy(copy.password.noneText, {
                    providers: (data.linkedProviders ?? []).join(" / "),
                    email: data.email,
                  })
                : copy.password.localText
          }
          control={
            data.ssoProvider ? (
              <a
                href="https://mysignins.microsoft.com"
                target="_blank"
                rel="noopener"
                className={cn(
                  "text-compact leading-[1.45] font-semibold text-link underline underline-offset-2",
                  FOCUS,
                )}
              >
                {copy.password.ssoLink}
                <span className="sr-only">{copy.password.ssoLinkOpens}</span>
              </a>
            ) : noPassword && onSetPassword ? (
              <button
                type="button"
                disabled={busy}
                onClick={onSetPassword}
                className={cn(BTN_SM, PHONE_OUT, FOCUS)}
              >
                {copy.password.set}
              </button>
            ) : onChangePassword ? (
              <button
                type="button"
                disabled={busy}
                onClick={onChangePassword}
                className={cn(BTN_SM, PHONE_OUT, FOCUS)}
              >
                {copy.password.change}
              </button>
            ) : (
              <span className="text-xs text-meta-foreground">
                {copy.password.unavailable}
              </span>
            )
          }
        />
      </Block>

      <Block
        titleId={ids.twoFactor}
        title={copy.twoFactor.title}
        aside={
          <Tag tone={data.twoFactorEnabled ? "ok" : "neutral"}>
            {data.twoFactorEnabled
              ? copy.twoFactor.enabled
              : copy.twoFactor.disabled}
          </Tag>
        }
      >
        <Row
          icon={Smartphone}
          chip={
            <Tag
              tone={data.twoFactorEnabled ? "ok" : "neutral"}
              className={PHONE_CHIP}
            >
              {data.twoFactorEnabled
                ? copy.twoFactor.enabled
                : copy.twoFactor.disabled}
            </Tag>
          }
          title={copy.twoFactor.appTitle}
          text={
            data.twoFactorEnabled
              ? copy.twoFactor.appText
              : copy.twoFactor.offText
          }
          control={
            data.twoFactorEnabled ? (
              <button
                type="button"
                disabled={busy}
                onClick={() => onSetTwoFactor(false)}
                className={cn(LINK_BUTTON_DANGER, FOCUS)}
              >
                {copy.twoFactor.disable}
              </button>
            ) : (
              <button
                type="button"
                disabled={busy}
                onClick={() => onSetTwoFactor(true)}
                className={cn(BTN_SM, PHONE_OUT, PHONE_PRIMARY, FOCUS)}
              >
                {copy.twoFactor.enable}
              </button>
            )
          }
        />
        {data.twoFactorEnabled ? (
          <Row
            icon={KeyRound}
            title={copy.twoFactor.backupTitle}
            text={pluralCopy(
              {
                one: copy.twoFactor.backupText_one,
                other: copy.twoFactor.backupText_other,
              },
              data.backupCodesLeft,
            )}
            control={
              <button
                type="button"
                disabled={busy}
                onClick={onRenewBackupCodes}
                className={cn(BTN_SM, PHONE_OUT, FOCUS)}
              >
                {copy.twoFactor.backupRenew}
              </button>
            }
          />
        ) : null}
      </Block>

      {data.accountMfaPolicy ? (
        <Block
          titleId={ids.policy}
          title={copy.policy.title}
          aside={
            <Tag tone={data.accountMfaPolicy.required ? "ok" : "neutral"}>
              {data.accountMfaPolicy.required
                ? copy.policy.required
                : copy.policy.notRequired}
            </Tag>
          }
        >
          <Row
            icon={ShieldCheck}
            chip={
              <Tag
                tone={data.accountMfaPolicy.required ? "ok" : "neutral"}
                className={PHONE_CHIP}
              >
                {data.accountMfaPolicy.required
                  ? copy.policy.required
                  : copy.policy.notRequired}
              </Tag>
            }
            title={copy.policy.rowTitle}
            text={
              data.accountMfaPolicy.canChange
                ? copy.policy.ownerText
                : copy.policy.memberText
            }
            control={
              data.accountMfaPolicy.canChange && onSetAccountMfaPolicy ? (
                <button
                  type="button"
                  disabled={busy}
                  onClick={() =>
                    onSetAccountMfaPolicy(!data.accountMfaPolicy?.required)
                  }
                  className={cn(
                    data.accountMfaPolicy.required
                      ? LINK_BUTTON_DANGER
                      : BTN_SM,
                    FOCUS,
                  )}
                >
                  {data.accountMfaPolicy.required
                    ? copy.policy.stop
                    : copy.policy.require}
                </button>
              ) : null
            }
          />
        </Block>
      ) : null}

      {ssoSlot}

      {flow?.kind === "setPassword" ? (
        <AccountSetPasswordPanel
          copy={copy}
          email={data.email}
          error={flow.error}
          wait={flow.wait}
          busy={busy}
          onSubmit={onSubmitFirstPassword}
          onClose={onCloseFlow}
        />
      ) : flow?.kind === "password" ? (
        <AccountPasswordPanel
          copy={copy}
          needsCode={flow.needsCode}
          error={flow.error}
          wait={flow.wait}
          busy={busy}
          onSubmit={onSubmitNewPassword}
          onClose={onCloseFlow}
        />
      ) : flow?.kind === "passwordChanged" ? (
        <AccountPasswordChangedPanel
          copy={copy}
          onContinue={onPasswordChangedContinue}
        />
      ) : flow?.kind === "twoFactorOff" ? (
        <TwoFactorOffPanel copy={copy} onContinue={onPasswordChangedContinue} />
      ) : flow?.kind === "signOutThis" ? (
        <SignOutThisPanel
          copy={copy}
          busy={busy}
          onConfirm={onConfirmSignOutThis}
          onClose={onCloseFlow}
        />
      ) : flow ? (
        <FlowPanel
          copy={copy}
          flow={flow}
          busy={busy}
          onSubmitCode={onSubmitCode}
          onSubmitPassword={onSubmitPassword}
          onStartProvider={onStartProviderStepUp}
          onClose={onCloseFlow}
        />
      ) : null}

      <Block
        titleId={ids.sessions}
        title={copy.sessions.title}
        phoneAside="label"
        aside={
          <span className="text-crumb leading-[1.45] text-meta-foreground max-md:text-inherit max-md:leading-[inherit]">
            {pluralCopy(
              {
                one: copy.sessions.count_one,
                other: copy.sessions.count_other,
              },
              data.sessions.length,
            )}
          </span>
        }
      >
        {data.sessions.map((session) => {
          const current = session.isCurrent;
          const where = current
            ? copy.sessions.active
            : fillCopy(copy.sessions.signedIn, {
                age: relativeAge(copy, session.signedInAt, data.now),
              });
          return (
            <Row
              key={session.id}
              phoneLayout="side"
              icon={SESSION_ICON[session.kind]}
              title={
                <>
                  {session.device}
                  {current ? (
                    <Tag tone="accent" className="ml-1">
                      {copy.sessions.thisDevice}
                    </Tag>
                  ) : null}
                </>
              }
              text={where}
              control={
                <button
                  type="button"
                  disabled={busy}
                  aria-label={fillCopy(
                    current
                      ? copy.sessions.signOutThisLabel
                      : copy.sessions.signOutLabel,
                    { device: session.device },
                  )}
                  onClick={() => onSignOut(session.id)}
                  className={cn(BTN_SM, PHONE_TEXT_ACTION, FOCUS)}
                >
                  {copy.sessions.signOut}
                </button>
              }
            />
          );
        })}
      </Block>

      {data.activity && data.activity.length > 0 ? (
        <Block titleId={ids.activity} title={copy.activity.title} aside={null}>
          {data.activity.map((line) => (
            <Row
              key={line.id}
              phoneLayout="meta"
              icon={KeyRound}
              title={
                copy.activity.types[
                  line.type as keyof typeof copy.activity.types
                ] ?? line.type
              }
              text={[
                relativeAge(copy, line.occurredAt, data.now),
                line.device,
                line.ipAddress,
              ]
                .filter(Boolean)
                .join(" · ")}
              control={null}
            />
          ))}
          {data.activityHasMore && onLoadMoreActivity ? (
            <div className="border-t border-line px-4 py-2.5">
              <button
                type="button"
                onClick={onLoadMoreActivity}
                className={cn(BTN_SM, PHONE_OUT, FOCUS)}
              >
                {copy.activity.more}
              </button>
            </div>
          ) : null}
        </Block>
      ) : null}

      {phone ? (
        <div className="flex flex-col">
          <div className="mx-4 mt-3 overflow-hidden rounded-[14px] bg-popover dark:bg-card">
            <button
              type="button"
              disabled={busy || others.length === 0}
              aria-describedby={ids.othersText}
              onClick={onSignOutOthers}
              className={cn(
                "flex min-h-[52px] w-full items-center justify-center text-base leading-[22px] font-semibold text-danger-text disabled:text-meta-foreground disabled:opacity-70",
                FOCUS,
              )}
            >
              {copy.others.action}
            </button>
          </div>
          <p
            id={ids.othersText}
            className="m-0 px-8 pt-2 text-(length:--type-scale-13) leading-[18px] text-muted-foreground"
          >
            {othersText}
          </p>
        </div>
      ) : (
        <div
          data-f="dz"
          className="flex items-center gap-3.5 rounded-[12px] border border-danger-text bg-danger-subtle px-4 py-[13px] max-sm:flex-wrap max-sm:gap-y-2"
        >
          <span className="min-w-0 flex-1">
            <b
              id={ids.others}
              className="block text-nav leading-[1.45] font-semibold text-danger-text"
            >
              {copy.others.title}
            </b>
            <small
              id={ids.othersText}
              className="block text-crumb leading-[1.45] text-foreground"
            >
              {othersText}
            </small>
          </span>
          <button
            type="button"
            disabled={busy || others.length === 0}
            aria-describedby={ids.othersText}
            onClick={onSignOutOthers}
            className={cn(BTN_DANGER, FOCUS)}
          >
            {copy.others.action}
          </button>
        </div>
      )}
      {actionError ? (
        <p role="alert" className="m-0 text-crumb text-danger-text">
          {copy.actionError}
        </p>
      ) : null}
      {notice ? <Toast>{notice}</Toast> : null}
    </>
  );
}

/** "iPhone 15" of "iPhone 15 · ứng dụng Notrelix". */
function shortName(session: AccountSessionView): string {
  return session.device.split(" · ")[0] ?? session.device;
}

/**
 * Account security (Final-Account `bao-mat`): how the password is managed,
 * two-factor and its backup codes, the signed-in devices and the sign-out of
 * every other device. The container owns the writes.
 */
export function AccountSecuritySurface(props: AccountSecuritySurfaceProps) {
  const { copy, security } = props;
  const titleId = React.useId();
  return (
    <section
      aria-labelledby={titleId}
      className="flex min-w-0 flex-col gap-4 max-md:-mx-4 max-md:-mb-8 max-md:gap-0 max-md:bg-state-hover max-md:pb-8 max-md:dark:bg-background"
    >
      <PageHead
        id={titleId}
        title={copy.title}
        description={copy.description}
        className="max-md:px-4 max-md:pb-1"
      />
      {security.status === "loading" ? (
        <div
          role="status"
          aria-label={copy.loading}
          className="flex flex-col gap-3"
        >
          <Skeleton className="h-24 w-full rounded-[12px]" />
          <Skeleton className="h-36 w-full rounded-[12px]" />
          <Skeleton className="h-44 w-full rounded-[12px]" />
        </div>
      ) : security.status === "error" ? (
        <LoadError
          message={copy.loadError}
          retry={copy.retry}
          onRetry={props.onRetry}
        />
      ) : (
        <SecurityBody {...props} data={security.data} />
      )}
    </section>
  );
}
