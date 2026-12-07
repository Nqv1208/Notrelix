import * as React from "react";
import { AlertTriangle, Check, Info } from "lucide-react";
import {
  AlertDialog,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
  Button,
  Field,
  FieldDescription as UiFieldDescription,
  FieldError,
  FieldLabel as UiFieldLabel,
  Input,
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
  Skeleton,
  Switch,
  Textarea,
  cn,
  useIsMobile,
} from "@notrelix/ui-web";
import { ASSIGNABLE_ROLES } from "../../core/model/members";
import {
  allTimeZones,
  resolveTimeZone,
  WORKSPACE_TIME_ZONES,
  type WorkspaceSettings,
} from "../../core/types/workspace";
import type { SectionState } from "../home/home-models";
import { formatCopy } from "../shell/shell-models";
import type { WorkspaceSettingsCopy } from "./workspace-settings.copy";
import {
  TransferOwnershipFlow,
  type TransferCandidate,
  type TransferFailure,
} from "./transfer-ownership-flow";
import type { OwnershipStepUp } from "./ownership-step-up";

/** Phone (`Workspace-Settings`): a field label is 13 px muted, its help 13 px, an input 52 px with a 12 px corner. */
function FieldLabel({
  className,
  ...props
}: React.ComponentProps<typeof UiFieldLabel>) {
  return (
    <UiFieldLabel
      {...props}
      className={cn(
        "max-md:text-(length:--type-scale-13) max-md:leading-[18px] max-md:font-semibold max-md:text-muted-foreground",
        className,
      )}
    />
  );
}
function FieldDescription({
  className,
  ...props
}: React.ComponentProps<typeof UiFieldDescription>) {
  return (
    <UiFieldDescription
      {...props}
      className={cn(
        "max-md:text-(length:--type-scale-13) max-md:leading-[18px]",
        className,
      )}
    />
  );
}
const PHONE_INPUT =
  "max-md:h-[52px] max-md:rounded-[12px] max-md:border-line-strong max-md:px-3.5 max-md:text-(length:--type-scale-17) max-md:leading-6";
/** A row of the `Mặc định` group: 16 px inset, a rule from 16 px under it (a pseudo element, no box). */
const PHONE_ROW =
  "max-md:relative max-md:px-4 max-md:py-3 max-md:not-last:after:absolute max-md:not-last:after:right-0 max-md:not-last:after:bottom-0 max-md:not-last:after:left-4 max-md:not-last:after:h-px max-md:not-last:after:bg-line";
/** The 51 x 31 switch of the board with its 27 px knob. */
const PHONE_SWITCH =
  "max-md:data-[size=default]:h-[31px] max-md:data-[size=default]:w-[51px] max-md:[&_[data-slot=switch-thumb]]:size-[27px] max-md:[&_[data-slot=switch-thumb]]:ml-px max-md:data-checked:[&_[data-slot=switch-thumb]]:translate-x-[20px]";
/** The form is one card of the grouped page. */
const PHONE_CARD =
  "max-md:rounded-[14px] max-md:bg-popover max-md:p-4 dark:max-md:bg-card";

/** Phone: a locked field reads as plain text (no grey box), so it does not look broken. */
const READ_ONLY_PHONE =
  "max-md:disabled:border-transparent max-md:disabled:bg-transparent max-md:disabled:px-0 max-md:disabled:text-foreground max-md:disabled:opacity-100 max-md:disabled:shadow-none";

export interface WorkspaceProfileValues {
  readonly name: string;
  readonly description: string;
}

/** The outcome of the last write of one section. */
export type SaveStatus =
  | { readonly state: "idle" }
  | { readonly state: "saving" }
  | { readonly state: "saved" }
  | { readonly state: "conflict" }
  /** The address change was refused because another workspace of the Account holds it. */
  | { readonly state: "taken" }
  | { readonly state: "error"; readonly message: string };

/** What the address check answers for a well-formed address. */
export interface AddressCheckResult {
  readonly available: boolean;
  readonly reason: "taken" | "invalid" | null;
  readonly suggestion: string | null;
}

/** The workspace address field (`ChangeWorkspaceSlug`): only the Owner edits it. */
export interface WorkspaceAddressProps {
  readonly slug: string;
  /** Only the Owner changes the address (`ManageWorkspace`); anyone else sees it read-only. */
  readonly canChange: boolean;
  readonly status: SaveStatus;
  readonly onCheck: (slug: string) => Promise<AddressCheckResult>;
  readonly onSave: (slug: string) => void;
}

export interface WorkspaceSettingsSurfaceProps {
  readonly copy: WorkspaceSettingsCopy;
  /** `null` while the workspace record loads. */
  readonly workspaceName: string | null;
  /** Admins and owners manage the workspace (`ManageWorkspace`). */
  readonly canManage: boolean;
  /**
   * The producer requires the workspace version on every write; when it is
   * not reported, saving is explained and turned off (open item WX-SET-001).
   */
  readonly versionAvailable: boolean;
  readonly profile: SectionState<WorkspaceProfileValues>;
  readonly defaults: SectionState<WorkspaceSettings>;
  readonly profileStatus: SaveStatus;
  readonly defaultsStatus: SaveStatus;
  /** The address field under the profile; left out when the host has no address to show. */
  readonly address?: WorkspaceAddressProps;
  readonly archiving: boolean;
  /** The workspace is archived: the Danger zone offers Unarchive instead of Archive. */
  readonly archived?: boolean;
  /** Only the Owner unarchives (lifecycle is Owner-only, GOV-013). */
  readonly canUnarchive?: boolean;
  readonly unarchiving?: boolean;
  readonly onUnarchive?: () => void;
  /** Only a workspace Owner deletes the workspace (`DeleteWorkspace`, owner decision 2026-11-01). */
  readonly canDelete: boolean;
  /** A personal workspace is never deleted: the action is explained and off. */
  readonly isPersonal: boolean;
  readonly deleting: boolean;
  /** Only an Owner hands the workspace over (`TransferOwnership`, LD-05). */
  readonly canTransfer: boolean;
  /** Active members who are not Guests and not yet Owners; empty offers the invite path. */
  readonly transferCandidates: readonly TransferCandidate[];
  /** The host's proof of presence the handover asks for after the Owner confirms the choice. */
  readonly ownershipStepUp: OwnershipStepUp;
  readonly onTransfer: (
    userId: string,
    stepUpToken: string,
  ) => Promise<TransferFailure | null>;
  readonly onInviteForTransfer: () => void;
  readonly onSaveProfile: (values: WorkspaceProfileValues) => void;
  readonly onSaveDefaults: (settings: WorkspaceSettings) => void;
  readonly onArchive: () => void;
  readonly onDelete: () => void;
  /** Re-reads the workspace after a conflict. */
  readonly onReload: () => void;
  readonly onRetryDefaults: () => void;
}

const NAME_MAX = 160;
const DESCRIPTION_MAX = 1024;

function SettingsSection({
  id,
  title,
  description,
  tone = "default",
  summarized = false,
  children,
}: {
  id: string;
  title: string;
  description: string;
  tone?: "default" | "danger";
  /** Phone, read-only: the summary above shows these values, the section is left out. */
  summarized?: boolean;
  children: React.ReactNode;
}) {
  if (summarized) return null;
  return (
    <section
      aria-labelledby={id}
      className="grid gap-4 border-t border-border py-8 first:border-t-0 first:pt-0 max-md:gap-0 max-md:border-0 max-md:py-0 lg:grid-cols-[16rem_minmax(0,1fr)] lg:gap-10"
    >
      <div className="flex flex-col gap-1 max-md:gap-0">
        <h2
          id={id}
          className={cn(
            "text-subheading max-md:px-4 max-md:pt-5 max-md:pb-2 max-md:text-(length:--type-scale-13) max-md:leading-[18px] max-md:font-medium max-md:text-muted-foreground",
            tone === "danger" ? "text-danger-text" : "text-foreground",
          )}
        >
          {title}
        </h2>
        <p className="text-metadata text-muted-foreground max-md:sr-only">
          {description}
        </p>
      </div>
      <div className="flex min-w-0 flex-col gap-5 max-md:gap-3">{children}</div>
    </section>
  );
}

function SectionSkeleton({ label, fields }: { label: string; fields: number }) {
  return (
    <div role="status" aria-label={label} className="flex flex-col gap-5">
      {Array.from({ length: fields }, (_, index) => (
        <div key={index} className="flex flex-col gap-2">
          <Skeleton className="h-3.5 w-32" />
          <Skeleton className="h-9 w-full max-w-md" />
        </div>
      ))}
    </div>
  );
}

function SaveBar({
  copy,
  status,
  dirty,
  invalid,
  disabled,
  onDiscard,
  onReload,
}: {
  copy: WorkspaceSettingsCopy;
  status: SaveStatus;
  dirty: boolean;
  invalid: boolean;
  disabled: boolean;
  onDiscard: () => void;
  onReload: () => void;
}) {
  const saving = status.state === "saving";
  return (
    <div className="flex flex-col gap-3">
      {status.state === "conflict" ? (
        <div
          role="alert"
          className="flex flex-wrap items-center gap-3 rounded-md bg-warning-subtle px-3 py-2 text-metadata text-warning-subtle-foreground"
        >
          <AlertTriangle aria-hidden="true" className="size-4 shrink-0" />
          <span className="min-w-0 flex-1">{copy.conflict}</span>
          <Button
            size="xs"
            variant="outline"
            onClick={onReload}
            className="max-md:h-touch!"
          >
            {copy.reload}
          </Button>
        </div>
      ) : status.state === "error" ? (
        <p
          role="alert"
          className="rounded-md bg-danger-subtle px-3 py-2 text-metadata text-danger-subtle-foreground"
        >
          {status.message}
        </p>
      ) : null}
      <div className="flex flex-wrap items-center gap-2">
        <Button
          type="submit"
          size="sm"
          disabled={disabled || saving || !dirty || invalid}
          className="max-md:h-[52px]! max-md:rounded-[14px] max-md:text-(length:--type-scale-17) max-md:font-semibold"
        >
          {saving ? copy.saving : copy.save}
        </Button>
        {dirty && !saving ? (
          <Button
            type="button"
            size="sm"
            variant="ghost"
            onClick={onDiscard}
            className="max-md:h-touch!"
          >
            {copy.discard}
          </Button>
        ) : null}
        {status.state === "saved" && !dirty ? (
          <span
            role="status"
            className="inline-flex items-center gap-1 text-metadata text-success-text"
          >
            <Check aria-hidden="true" className="size-3.5" />
            {copy.saved}
          </span>
        ) : null}
      </div>
    </div>
  );
}

function ProfileForm({
  copy,
  values,
  status,
  locked,
  onSave,
  onReload,
}: {
  copy: WorkspaceSettingsCopy;
  values: WorkspaceProfileValues;
  status: SaveStatus;
  locked: boolean;
  onSave: (values: WorkspaceProfileValues) => void;
  onReload: () => void;
}) {
  const [name, setName] = React.useState(values.name);
  const [description, setDescription] = React.useState(values.description);
  const nameId = React.useId();
  const nameHelpId = React.useId();
  const nameErrorId = React.useId();
  const descriptionId = React.useId();
  const descriptionHelpId = React.useId();
  const descriptionErrorId = React.useId();

  React.useEffect(() => {
    setName(values.name);
    setDescription(values.description);
  }, [values.name, values.description]);

  const nameError =
    name.trim() === ""
      ? copy.profile.nameRequired
      : name.trim().length > NAME_MAX
        ? copy.profile.nameTooLong
        : null;
  const descriptionError =
    description.trim().length > DESCRIPTION_MAX
      ? copy.profile.descriptionTooLong
      : null;
  const dirty =
    name.trim() !== values.name.trim() ||
    description.trim() !== values.description.trim();
  const saving = status.state === "saving";

  return (
    <form
      noValidate
      aria-label={copy.profile.title}
      onSubmit={(event) => {
        event.preventDefault();
        if (locked || nameError || descriptionError || !dirty || saving) return;
        onSave({ name: name.trim(), description: description.trim() });
      }}
      className={cn("flex flex-col gap-5 max-md:gap-4", PHONE_CARD)}
    >
      <Field
        data-invalid={dirty && nameError ? true : undefined}
        className="gap-2 max-md:gap-1.5"
      >
        <FieldLabel htmlFor={nameId}>{copy.profile.nameLabel}</FieldLabel>
        <Input
          id={nameId}
          value={name}
          disabled={locked || saving}
          maxLength={NAME_MAX + 50}
          aria-invalid={dirty && nameError ? true : undefined}
          aria-describedby={cn(nameHelpId, dirty && nameError && nameErrorId)}
          onChange={(event) => setName(event.target.value)}
          className={cn("max-w-md", PHONE_INPUT, READ_ONLY_PHONE)}
        />
        <FieldDescription id={nameHelpId}>
          {copy.profile.nameHelp}
        </FieldDescription>
        {dirty && nameError ? (
          <FieldError id={nameErrorId}>{nameError}</FieldError>
        ) : null}
      </Field>
      <Field
        data-invalid={descriptionError ? true : undefined}
        className="gap-2 max-md:gap-1.5"
      >
        <FieldLabel htmlFor={descriptionId}>
          {copy.profile.descriptionLabel}
        </FieldLabel>
        <Textarea
          id={descriptionId}
          value={description}
          rows={4}
          disabled={locked || saving}
          placeholder={copy.profile.descriptionPlaceholder}
          aria-invalid={descriptionError ? true : undefined}
          aria-describedby={cn(
            descriptionHelpId,
            descriptionError && descriptionErrorId,
          )}
          onChange={(event) => setDescription(event.target.value)}
          className={cn(
            "max-w-xl resize-y max-md:min-h-[104px] max-md:rounded-[12px] max-md:border-line-strong max-md:px-3.5 max-md:py-3 max-md:text-(length:--type-scale-17) max-md:leading-6",
            READ_ONLY_PHONE,
          )}
        />
        <div className="flex max-w-xl items-start justify-between gap-3 max-md:flex-col max-md:gap-1">
          <FieldDescription id={descriptionHelpId}>
            {copy.profile.descriptionHelp}
          </FieldDescription>
          <span
            aria-hidden="true"
            className={cn(
              "shrink-0 text-metadata tabular-nums",
              descriptionError ? "text-danger-text" : "text-muted-foreground",
            )}
          >
            {formatCopy(copy.profile.counter, {
              count: description.trim().length,
              max: DESCRIPTION_MAX,
            })}
          </span>
        </div>
        {descriptionError ? (
          <FieldError id={descriptionErrorId}>{descriptionError}</FieldError>
        ) : null}
      </Field>
      {locked ? null : (
        <SaveBar
          copy={copy}
          status={status}
          dirty={dirty}
          invalid={Boolean(nameError || descriptionError)}
          disabled={locked}
          onDiscard={() => {
            setName(values.name);
            setDescription(values.description);
          }}
          onReload={onReload}
        />
      )}
    </form>
  );
}

const SLUG_SHAPE = /^[a-z0-9]+(?:-[a-z0-9]+)*$/;
const SLUG_MIN = 3;
const SLUG_MAX = 63;
const SLUG_DELAY_MS = 350;

type AddressAvailability =
  | { readonly kind: "idle" }
  | { readonly kind: "checking" }
  | { readonly kind: "free" }
  | { readonly kind: "invalid" }
  | { readonly kind: "taken"; readonly suggestion: string | null };

function AddressForm({
  copy,
  address,
  locked,
  onReload,
}: {
  copy: WorkspaceSettingsCopy;
  address: WorkspaceAddressProps;
  locked: boolean;
  onReload: () => void;
}) {
  const [value, setValue] = React.useState(address.slug);
  const [tried, setTried] = React.useState<string | null>(null);
  const [availability, setAvailability] = React.useState<AddressAvailability>({
    kind: "idle",
  });
  const inputId = React.useId();
  const helpId = React.useId();
  const messageId = React.useId();
  const readOnly = locked || !address.canChange;
  const { onCheck } = address;

  React.useEffect(() => {
    setValue(address.slug);
  }, [address.slug]);

  const normalized = value.trim().toLowerCase();
  const dirty = normalized !== address.slug;
  const wellFormed =
    normalized.length >= SLUG_MIN &&
    normalized.length <= SLUG_MAX &&
    SLUG_SHAPE.test(normalized);
  const saving = address.status.state === "saving";

  React.useEffect(() => {
    if (!dirty || readOnly) {
      setAvailability({ kind: "idle" });
      return;
    }
    if (!wellFormed) {
      setAvailability({ kind: "invalid" });
      return;
    }
    setAvailability({ kind: "checking" });
    let stale = false;
    const timer = setTimeout(() => {
      onCheck(normalized).then(
        (result) => {
          if (stale) return;
          setAvailability(
            result.available
              ? { kind: "free" }
              : result.reason === "invalid"
                ? { kind: "invalid" }
                : { kind: "taken", suggestion: result.suggestion },
          );
        },
        () => {
          // The check is a convenience: the save still answers for itself.
          if (!stale) setAvailability({ kind: "idle" });
        },
      );
    }, SLUG_DELAY_MS);
    return () => {
      stale = true;
      clearTimeout(timer);
    };
  }, [normalized, dirty, wellFormed, readOnly, onCheck]);

  const refusedOnSave =
    address.status.state === "taken" && tried === normalized;
  const taken =
    refusedOnSave || (availability.kind === "taken" && !refusedOnSave);
  const suggestion =
    availability.kind === "taken" ? availability.suggestion : null;
  const invalid = dirty && availability.kind === "invalid";
  const blocked = invalid || taken;

  return (
    <form
      noValidate
      aria-label={copy.address.title}
      onSubmit={(event) => {
        event.preventDefault();
        if (readOnly || !dirty || !wellFormed || blocked || saving) return;
        setTried(normalized);
        address.onSave(normalized);
      }}
      className={cn("flex flex-col gap-5", PHONE_CARD)}
    >
      <Field
        data-invalid={blocked ? true : undefined}
        className="gap-2 max-md:gap-1.5"
      >
        <FieldLabel htmlFor={inputId}>{copy.address.label}</FieldLabel>
        <div className="flex max-w-md items-center gap-2 max-md:h-[52px] max-md:gap-0 max-md:rounded-[12px] max-md:border max-md:border-line-strong max-md:bg-popover max-md:px-3.5 dark:max-md:bg-card">
          <span
            aria-hidden="true"
            className="text-body text-muted-foreground max-md:text-(length:--type-scale-17) max-md:leading-[22px]"
          >
            {copy.address.prefix}
          </span>
          <Input
            id={inputId}
            value={value}
            disabled={readOnly || saving}
            maxLength={SLUG_MAX + 10}
            autoCapitalize="none"
            spellCheck={false}
            aria-invalid={blocked ? true : undefined}
            aria-describedby={cn(helpId, (blocked || dirty) && messageId)}
            onChange={(event) => setValue(event.target.value)}
            className={cn(
              "min-w-0 flex-1 max-md:h-auto max-md:rounded-none max-md:border-0 max-md:bg-transparent max-md:p-0 max-md:text-(length:--type-scale-17) max-md:shadow-none max-md:focus-visible:ring-0 dark:max-md:bg-transparent",
              READ_ONLY_PHONE,
            )}
          />
        </div>
        <FieldDescription id={helpId}>
          {address.canChange ? copy.address.help : copy.address.ownerOnly}
        </FieldDescription>
        <div id={messageId} className="flex flex-col gap-2">
          {invalid ? (
            <FieldError>{copy.address.invalid}</FieldError>
          ) : taken ? (
            <FieldError>
              {formatCopy(copy.address.taken, { slug: normalized })}
            </FieldError>
          ) : dirty && availability.kind === "checking" ? (
            <p role="status" className="text-metadata text-muted-foreground">
              {copy.address.checking}
            </p>
          ) : dirty && availability.kind === "free" ? (
            <p
              role="status"
              className="inline-flex items-center gap-1 text-metadata text-success-text"
            >
              <Check aria-hidden="true" className="size-3.5" />
              {copy.address.free}
            </p>
          ) : null}
          {taken && suggestion ? (
            <div className="flex flex-wrap items-center gap-2">
              <span className="text-metadata text-muted-foreground">
                {copy.address.suggestion}
              </span>
              <Button
                type="button"
                size="xs"
                variant="outline"
                onClick={() => setValue(suggestion)}
                className="max-md:h-touch!"
              >
                {suggestion}
              </Button>
            </div>
          ) : null}
        </div>
      </Field>
      {readOnly ? null : (
        <SaveBar
          copy={copy}
          status={
            address.status.state === "taken"
              ? { state: "idle" }
              : address.status
          }
          dirty={dirty}
          invalid={!wellFormed || blocked}
          disabled={readOnly}
          onDiscard={() => setValue(address.slug)}
          onReload={onReload}
        />
      )}
    </form>
  );
}

function SwitchField({
  label,
  help,
  checked,
  disabled,
  onCheckedChange,
}: {
  label: string;
  help: string;
  checked: boolean;
  disabled: boolean;
  onCheckedChange: (checked: boolean) => void;
}) {
  const id = React.useId();
  const helpId = React.useId();
  return (
    <Field
      orientation="horizontal"
      className={cn(
        "items-start justify-between gap-4 max-md:min-h-16 max-md:items-center",
        PHONE_ROW,
      )}
    >
      <div className="flex min-w-0 flex-col gap-0.5">
        <FieldLabel
          htmlFor={id}
          className="max-md:text-base max-md:leading-[22px] max-md:font-normal max-md:text-foreground"
        >
          {label}
        </FieldLabel>
        <FieldDescription id={helpId}>{help}</FieldDescription>
      </div>
      <Switch
        id={id}
        checked={checked}
        disabled={disabled}
        aria-describedby={helpId}
        onCheckedChange={onCheckedChange}
        className={PHONE_SWITCH}
      />
    </Field>
  );
}

function DefaultsForm({
  copy,
  values,
  status,
  locked,
  onSave,
  onReload,
}: {
  copy: WorkspaceSettingsCopy;
  values: WorkspaceSettings;
  status: SaveStatus;
  locked: boolean;
  onSave: (settings: WorkspaceSettings) => void;
  onReload: () => void;
}) {
  const [draft, setDraft] = React.useState<WorkspaceSettings>(values);
  const [expiryText, setExpiryText] = React.useState(
    String(values.invitationExpiryDays),
  );
  const roleId = React.useId();
  const roleHelpId = React.useId();
  const expiryId = React.useId();
  const expiryHelpId = React.useId();
  const expiryErrorId = React.useId();
  const zoneId = React.useId();
  const zoneHelpId = React.useId();
  const zoneListId = React.useId();
  const weekId = React.useId();

  React.useEffect(() => {
    setDraft(values);
    setExpiryText(String(values.invitationExpiryDays));
  }, [values]);

  const expiry = Number(expiryText);
  const expiryValid =
    /^\d+$/.test(expiryText.trim()) && expiry >= 1 && expiry <= 30;
  const resolvedZone = resolveTimeZone(draft.timeZone);
  const zoneValid = resolvedZone !== null;
  const next: WorkspaceSettings = {
    ...draft,
    timeZone: resolvedZone ?? draft.timeZone,
    invitationExpiryDays: expiryValid ? expiry : draft.invitationExpiryDays,
  };
  const dirty =
    next.defaultMemberRole !== values.defaultMemberRole ||
    next.invitationExpiryDays !== values.invitationExpiryDays ||
    next.allowGuestInvites !== values.allowGuestInvites ||
    next.allowPublicSharing !== values.allowPublicSharing ||
    next.timeZone !== values.timeZone ||
    next.weekStart !== values.weekStart ||
    expiryText.trim() !== String(values.invitationExpiryDays);
  const saving = status.state === "saving";
  const disabled = locked || saving;

  return (
    <form
      noValidate
      aria-label={copy.defaults.title}
      onSubmit={(event) => {
        event.preventDefault();
        if (locked || !expiryValid || !zoneValid || !dirty || saving) return;
        onSave(next);
      }}
      className="flex flex-col gap-5 max-md:gap-0 max-md:overflow-hidden max-md:rounded-[14px] max-md:bg-popover dark:max-md:bg-card"
    >
      <Field className={cn("gap-2 max-md:gap-0.5", PHONE_ROW)}>
        <FieldLabel htmlFor={roleId} className="max-md:font-normal">
          {copy.defaults.roleLabel}
        </FieldLabel>
        <Select
          value={draft.defaultMemberRole}
          disabled={disabled}
          onValueChange={(value) =>
            setDraft((current) => ({
              ...current,
              defaultMemberRole:
                value as WorkspaceSettings["defaultMemberRole"],
            }))
          }
        >
          <SelectTrigger
            id={roleId}
            aria-describedby={roleHelpId}
            className="max-w-48 max-md:relative max-md:h-auto! max-md:w-full max-md:max-w-none max-md:after:absolute max-md:after:inset-x-0 max-md:after:-inset-y-3 max-md:after:content-[''] max-md:text-base! max-md:min-h-0 max-md:border-0 max-md:bg-transparent max-md:p-0 max-md:text-base max-md:shadow-none dark:max-md:bg-transparent"
          >
            <SelectValue />
          </SelectTrigger>
          <SelectContent>
            {ASSIGNABLE_ROLES.map((role) => (
              <SelectItem key={role} value={role}>
                {copy.roles[role]}
              </SelectItem>
            ))}
          </SelectContent>
        </Select>
        <FieldDescription id={roleHelpId}>
          {copy.defaults.roleHelp}
        </FieldDescription>
      </Field>
      <Field
        data-invalid={!expiryValid ? true : undefined}
        className={cn("gap-2 max-md:gap-1.5", PHONE_ROW)}
      >
        <FieldLabel htmlFor={expiryId}>{copy.defaults.expiryLabel}</FieldLabel>
        <Input
          id={expiryId}
          inputMode="numeric"
          value={expiryText}
          disabled={disabled}
          aria-invalid={!expiryValid ? true : undefined}
          aria-describedby={cn(expiryHelpId, !expiryValid && expiryErrorId)}
          onChange={(event) => setExpiryText(event.target.value)}
          className={cn("max-w-24 tabular-nums", PHONE_INPUT, READ_ONLY_PHONE)}
        />
        <FieldDescription id={expiryHelpId}>
          {copy.defaults.expiryHelp}
        </FieldDescription>
        {!expiryValid ? (
          <FieldError id={expiryErrorId}>
            {copy.defaults.expiryInvalid}
          </FieldError>
        ) : null}
      </Field>
      <Field className={cn("gap-2 max-md:gap-0.5", PHONE_ROW)}>
        <FieldLabel htmlFor={zoneId} className="max-md:font-normal">
          {copy.defaults.timeZoneLabel}
        </FieldLabel>
        <Input
          id={zoneId}
          list={zoneListId}
          value={draft.timeZone}
          disabled={disabled}
          autoComplete="off"
          placeholder={copy.defaults.timeZonePlaceholder}
          aria-describedby={zoneHelpId}
          aria-invalid={!zoneValid ? true : undefined}
          className={cn("max-w-64", PHONE_INPUT, READ_ONLY_PHONE)}
          onChange={(event) =>
            setDraft((current) => ({
              ...current,
              timeZone: event.target.value,
            }))
          }
        />
        <datalist id={zoneListId}>
          {allTimeZones().map((zone) => (
            <option
              key={zone}
              value={zone}
              label={
                (WORKSPACE_TIME_ZONES as readonly string[]).includes(zone)
                  ? copy.timeZones[zone as keyof typeof copy.timeZones]
                  : undefined
              }
            />
          ))}
        </datalist>
        {!zoneValid ? (
          <FieldError>{copy.defaults.timeZoneInvalid}</FieldError>
        ) : null}
        <FieldDescription id={zoneHelpId}>
          {copy.defaults.timeZoneHelp}
        </FieldDescription>
      </Field>
      <Field className={cn("gap-2 max-md:gap-0.5", PHONE_ROW)}>
        <FieldLabel htmlFor={weekId} className="max-md:font-normal">
          {copy.defaults.weekStartLabel}
        </FieldLabel>
        <Select
          value={draft.weekStart}
          disabled={disabled}
          onValueChange={(value) =>
            setDraft((current) => ({
              ...current,
              weekStart: value as WorkspaceSettings["weekStart"],
            }))
          }
        >
          <SelectTrigger
            id={weekId}
            className="max-w-48 max-md:relative max-md:h-auto! max-md:w-full max-md:max-w-none max-md:after:absolute max-md:after:inset-x-0 max-md:after:-inset-y-3 max-md:after:content-[''] max-md:text-base! max-md:border-0 max-md:bg-transparent max-md:p-0 max-md:text-base max-md:shadow-none dark:max-md:bg-transparent"
          >
            <SelectValue />
          </SelectTrigger>
          <SelectContent>
            <SelectItem value="monday">{copy.weekDays.monday}</SelectItem>
            <SelectItem value="sunday">{copy.weekDays.sunday}</SelectItem>
          </SelectContent>
        </Select>
      </Field>
      <div className="flex max-w-xl flex-col gap-4 max-md:max-w-none max-md:gap-0">
        <SwitchField
          label={copy.defaults.guestsLabel}
          help={copy.defaults.guestsHelp}
          checked={draft.allowGuestInvites}
          disabled={disabled}
          onCheckedChange={(checked) =>
            setDraft((current) => ({ ...current, allowGuestInvites: checked }))
          }
        />
        <SwitchField
          label={copy.defaults.sharingLabel}
          help={copy.defaults.sharingHelp}
          checked={draft.allowPublicSharing}
          disabled={disabled}
          onCheckedChange={(checked) =>
            setDraft((current) => ({ ...current, allowPublicSharing: checked }))
          }
        />
        {/* The Account owns the requirement: this is its fact, read-only (the Owner changes it in Account settings). */}
        <Field
          orientation="horizontal"
          data-f="account-mfa"
          className={cn(
            "items-start justify-between gap-4 max-md:min-h-16 max-md:items-center",
            PHONE_ROW,
          )}
        >
          <div className="flex min-w-0 flex-col gap-0.5">
            <FieldLabel>{copy.defaults.mfaLabel}</FieldLabel>
            <FieldDescription>{copy.defaults.mfaHelp}</FieldDescription>
          </div>
          <span
            role="status"
            className="shrink-0 text-item-small font-medium text-muted-foreground"
          >
            {values.enforceMfa ? copy.defaults.mfaOn : copy.defaults.mfaOff}
          </span>
        </Field>
      </div>
      {locked ? null : (
        <SaveBar
          copy={copy}
          status={status}
          dirty={dirty}
          invalid={!expiryValid || !zoneValid}
          disabled={locked}
          onDiscard={() => {
            setDraft(values);
            setExpiryText(String(values.invitationExpiryDays));
          }}
          onReload={onReload}
        />
      )}
    </form>
  );
}

interface DangerFlowCopy {
  readonly title: string;
  readonly description: string;
  readonly action: string;
  readonly pending: string;
  readonly confirmTitle: string;
  readonly confirmDescription: string;
  readonly confirmAction: string;
}

/**
 * One destructive workspace action behind a typed-name confirmation. Archive and delete share it:
 * the button opens a dialog whose confirm button stays off until the workspace name is typed exactly.
 */
function DangerFlow({
  copy,
  texts,
  workspaceName,
  disabled,
  pending,
  note,
  onConfirm,
}: {
  copy: WorkspaceSettingsCopy;
  texts: DangerFlowCopy;
  workspaceName: string;
  disabled: boolean;
  pending: boolean;
  /** Why the action is not offered (shown instead of the button's promise), or null. */
  note?: string | null;
  onConfirm: () => void;
}) {
  const [open, setOpen] = React.useState(false);
  const [typed, setTyped] = React.useState("");
  const inputId = React.useId();
  const mismatchId = React.useId();
  const noteId = React.useId();
  const matches = typed.trim() === workspaceName.trim() && workspaceName !== "";
  const values = { workspace: workspaceName };

  return (
    <div className="flex flex-col gap-3 rounded-lg border border-danger-subtle p-4 sm:flex-row sm:items-center sm:justify-between">
      <div className="flex min-w-0 flex-col gap-0.5">
        <h3 className="text-label text-foreground">{texts.title}</h3>
        <p className="text-metadata text-muted-foreground">
          {formatCopy(texts.description, values)}
        </p>
        {note ? (
          <p id={noteId} className="text-metadata text-muted-foreground">
            {note}
          </p>
        ) : null}
      </div>
      <Button
        variant="destructive"
        size="sm"
        disabled={disabled || pending}
        aria-describedby={note ? noteId : undefined}
        onClick={() => {
          setTyped("");
          setOpen(true);
        }}
        className="shrink-0 max-md:h-touch!"
      >
        {pending ? texts.pending : texts.action}
      </Button>
      <AlertDialog open={open} onOpenChange={setOpen}>
        <AlertDialogContent>
          <form
            noValidate
            onSubmit={(event) => {
              event.preventDefault();
              if (!matches) return;
              setOpen(false);
              onConfirm();
            }}
            className="flex flex-col gap-4"
          >
            <AlertDialogHeader>
              <AlertDialogTitle>
                {formatCopy(texts.confirmTitle, values)}
              </AlertDialogTitle>
              <AlertDialogDescription>
                {texts.confirmDescription}
              </AlertDialogDescription>
            </AlertDialogHeader>
            <Field data-invalid={typed && !matches ? true : undefined}>
              <FieldLabel htmlFor={inputId}>
                {copy.danger.confirmLabel}
              </FieldLabel>
              <Input
                id={inputId}
                value={typed}
                autoComplete="off"
                placeholder={workspaceName}
                aria-describedby={typed && !matches ? mismatchId : undefined}
                onChange={(event) => setTyped(event.target.value)}
                className="max-md:h-touch"
              />
              {typed && !matches ? (
                <FieldError id={mismatchId}>
                  {formatCopy(copy.danger.confirmMismatch, values)}
                </FieldError>
              ) : null}
            </Field>
            <AlertDialogFooter>
              <AlertDialogCancel type="button" className="max-md:h-touch">
                {copy.danger.cancel}
              </AlertDialogCancel>
              <Button
                type="submit"
                variant="destructive"
                disabled={!matches}
                className="max-md:h-touch!"
              >
                {texts.confirmAction}
              </Button>
            </AlertDialogFooter>
          </form>
        </AlertDialogContent>
      </AlertDialog>
    </div>
  );
}

/**
 * The Danger zone of an archived workspace (`Wsp-Var-Danger-Archived`): the Archive card gives way to
 * Unarchive, a plain confirmation without a typed name because nothing is lost by it. Only the Owner
 * holds the action; an Admin reads why it is not theirs.
 */
function UnarchiveCard({
  copy,
  workspaceName,
  canUnarchive,
  disabled,
  pending,
  onConfirm,
}: {
  copy: WorkspaceSettingsCopy;
  workspaceName: string;
  canUnarchive: boolean;
  disabled: boolean;
  pending: boolean;
  onConfirm: () => void;
}) {
  const [open, setOpen] = React.useState(false);
  const values = { workspace: workspaceName };
  return (
    <div className="flex flex-col gap-3 rounded-lg border border-border p-4 sm:flex-row sm:items-center sm:justify-between">
      <div className="flex min-w-0 flex-col gap-0.5">
        <h3 className="text-label text-foreground">
          {copy.danger.unarchiveTitle}
        </h3>
        <p className="text-metadata text-muted-foreground">
          {formatCopy(copy.danger.unarchiveDescription, values)}
        </p>
        {canUnarchive ? null : (
          <p className="text-metadata text-muted-foreground">
            {copy.danger.unarchiveOwnerOnly}
          </p>
        )}
      </div>
      {canUnarchive ? (
        <>
          <Button
            size="sm"
            disabled={disabled || pending}
            aria-busy={pending || undefined}
            onClick={() => setOpen(true)}
            className="shrink-0 max-md:h-touch!"
          >
            {pending ? copy.danger.unarchiving : copy.danger.unarchiveAction}
          </Button>
          <AlertDialog open={open} onOpenChange={setOpen}>
            <AlertDialogContent>
              <AlertDialogHeader>
                <AlertDialogTitle>
                  {formatCopy(copy.danger.unarchiveConfirmTitle, values)}
                </AlertDialogTitle>
                <AlertDialogDescription>
                  {copy.danger.unarchiveConfirmDescription}
                </AlertDialogDescription>
              </AlertDialogHeader>
              <AlertDialogFooter>
                <AlertDialogCancel type="button" className="max-md:h-touch">
                  {copy.danger.cancel}
                </AlertDialogCancel>
                <Button
                  type="button"
                  className="max-md:h-touch!"
                  onClick={() => {
                    setOpen(false);
                    onConfirm();
                  }}
                >
                  {copy.danger.unarchiveAction}
                </Button>
              </AlertDialogFooter>
            </AlertDialogContent>
          </AlertDialog>
        </>
      ) : null}
    </div>
  );
}

/**
 * Phone, read-only (`Workspace-Settings-ReadOnly`): the values as label and value rows of grouped lists, so a
 * locked page reads as a summary and not as a form with its fields greyed out.
 */
function ReadOnlySummary({
  copy,
  profile,
  address,
  defaults,
}: {
  copy: WorkspaceSettingsCopy;
  profile: WorkspaceProfileValues | null;
  address: WorkspaceAddressProps | undefined;
  defaults: WorkspaceSettings | null;
}) {
  const group = "overflow-hidden rounded-[14px] bg-popover dark:bg-card";
  const rule =
    "relative not-last:after:absolute not-last:after:right-0 not-last:after:bottom-0 not-last:after:left-4 not-last:after:h-px not-last:after:bg-line";
  const label =
    "px-4 pt-5 pb-2 text-(length:--type-scale-13) leading-[18px] font-medium text-muted-foreground";
  const kv = (k: string, v: string) => (
    <div key={k} className={cn("flex flex-col gap-0.5 px-4 py-3", rule)}>
      <span className="text-(length:--type-scale-13) leading-[18px] text-muted-foreground">
        {k}
      </span>
      <span className="text-base leading-[22px] [overflow-wrap:anywhere]">
        {v}
      </span>
    </div>
  );
  const row = (title: string, help: string | null, value: string) => (
    <div
      key={title}
      className={cn("flex min-h-16 items-center gap-3 px-4 py-2", rule)}
    >
      <div className="min-w-0 flex-1">
        <div className="text-base leading-[22px]">{title}</div>
        {help ? (
          <div className="text-(length:--type-scale-13) leading-[18px] text-muted-foreground">
            {help}
          </div>
        ) : null}
      </div>
      <span className="max-w-[104px] text-right text-(length:--type-scale-15) text-muted-foreground">
        {value}
      </span>
    </div>
  );
  return (
    <div data-f="settings-summary" className="flex flex-col">
      {profile ? (
        <>
          <h2 className={cn(label, "pt-2")}>{copy.profile.title}</h2>
          <div className={group}>
            {kv(copy.profile.nameLabel, profile.name)}
            {kv(copy.profile.descriptionLabel, profile.description || "-")}
          </div>
        </>
      ) : null}
      {address ? (
        <div className={cn(group, "mt-3")}>
          {kv(copy.address.label, `${copy.address.prefix}${address.slug}`)}
        </div>
      ) : null}
      {defaults ? (
        <>
          <h2 className={label}>{copy.defaults.title}</h2>
          <div className={group}>
            {kv(
              copy.defaults.roleLabel,
              copy.roles[defaults.defaultMemberRole],
            )}
            {kv(
              copy.defaults.expiryLabel,
              String(defaults.invitationExpiryDays),
            )}
            {row(
              copy.defaults.guestsLabel,
              copy.defaults.guestsHelp,
              defaults.allowGuestInvites
                ? copy.defaults.switchOn
                : copy.defaults.switchOff,
            )}
            {row(
              copy.defaults.sharingLabel,
              copy.defaults.sharingHelp,
              defaults.allowPublicSharing
                ? copy.defaults.switchOn
                : copy.defaults.switchOff,
            )}
            {row(
              copy.defaults.mfaLabel,
              copy.defaults.mfaHelp,
              defaults.enforceMfa ? copy.defaults.mfaOn : copy.defaults.mfaOff,
            )}
            {kv(copy.defaults.timeZoneLabel, defaults.timeZone)}
            {kv(
              copy.defaults.weekStartLabel,
              copy.weekDays[defaults.weekStart],
            )}
          </div>
        </>
      ) : null}
    </div>
  );
}

/**
 * Workspace settings (WX-SET-001) in grouped sections — Profile, Defaults,
 * Danger zone — each saved on its own with bound labels, inline validation
 * and conflict recovery. Archiving and deleting (Owner only) confirm by typing the workspace name.
 */
export function WorkspaceSettingsSurface({
  copy,
  workspaceName,
  canManage,
  versionAvailable,
  profile,
  defaults,
  profileStatus,
  defaultsStatus,
  address,
  archiving,
  archived = false,
  canUnarchive = false,
  unarchiving = false,
  onUnarchive,
  canDelete,
  isPersonal,
  deleting,
  canTransfer,
  transferCandidates,
  ownershipStepUp,
  onTransfer,
  onInviteForTransfer,
  onSaveProfile,
  onSaveDefaults,
  onArchive,
  onDelete,
  onReload,
  onRetryDefaults,
}: WorkspaceSettingsSurfaceProps) {
  const locked = !canManage || !versionAvailable || archived;
  const summary = useIsMobile() && locked && profile.status === "ready";
  const notice = !canManage
    ? copy.readOnly
    : archived
      ? copy.archivedReadOnly
      : !versionAvailable
        ? copy.versionUnavailable
        : null;

  return (
    <div className="flex w-full max-w-5xl flex-col gap-6">
      <header className="flex flex-col gap-1">
        <h2 className="text-page-title text-foreground max-md:sr-only">
          {copy.title}
        </h2>
        <p className="text-body text-muted-foreground">
          {workspaceName
            ? formatCopy(copy.description, { workspace: workspaceName })
            : copy.descriptionLoading}
        </p>
      </header>

      {notice ? (
        <p className="flex items-start gap-2 rounded-md bg-info-subtle px-3 py-2 text-metadata text-info-subtle-foreground">
          <Info aria-hidden="true" className="mt-0.5 size-4 shrink-0" />
          {notice}
        </p>
      ) : null}

      {summary ? (
        <ReadOnlySummary
          copy={copy}
          profile={profile.data}
          address={address}
          defaults={defaults.status === "ready" ? defaults.data : null}
        />
      ) : null}
      <div className="flex flex-col">
        <SettingsSection
          id="settings-profile"
          summarized={summary}
          title={copy.profile.title}
          description={copy.profile.description}
        >
          {profile.status === "loading" ? (
            <SectionSkeleton label={copy.profile.title} fields={2} />
          ) : profile.status === "error" ? (
            <p role="alert" className="text-body text-muted-foreground">
              {copy.loadError}
            </p>
          ) : (
            <>
              <ProfileForm
                copy={copy}
                values={profile.data}
                status={profileStatus}
                locked={locked}
                onSave={onSaveProfile}
                onReload={onReload}
              />
              {address ? (
                <AddressForm
                  copy={copy}
                  address={address}
                  locked={locked}
                  onReload={onReload}
                />
              ) : null}
            </>
          )}
        </SettingsSection>

        <SettingsSection
          id="settings-defaults"
          summarized={summary}
          title={copy.defaults.title}
          description={copy.defaults.description}
        >
          {defaults.status === "loading" ? (
            <SectionSkeleton label={copy.defaults.title} fields={3} />
          ) : defaults.status === "error" ? (
            <div
              role="alert"
              className="flex flex-wrap items-center justify-between gap-3 rounded-md border border-border px-3 py-2"
            >
              <p className="text-metadata text-muted-foreground">
                {copy.loadError}
              </p>
              <Button
                size="xs"
                variant="outline"
                onClick={onRetryDefaults}
                className="max-md:h-touch!"
              >
                {copy.retry}
              </Button>
            </div>
          ) : (
            <DefaultsForm
              copy={copy}
              values={defaults.data}
              status={defaultsStatus}
              locked={locked}
              onSave={onSaveDefaults}
              onReload={onReload}
            />
          )}
        </SettingsSection>

        {canManage ? (
          <SettingsSection
            id="settings-danger"
            title={copy.danger.title}
            description={copy.danger.description}
            tone="danger"
          >
            {archived ? (
              <UnarchiveCard
                copy={copy}
                workspaceName={workspaceName ?? ""}
                canUnarchive={canUnarchive && !!onUnarchive}
                disabled={!versionAvailable || !workspaceName}
                pending={unarchiving}
                onConfirm={() => onUnarchive?.()}
              />
            ) : (
              <DangerFlow
                copy={copy}
                texts={{
                  title: copy.danger.archiveTitle,
                  description: copy.danger.archiveDescription,
                  action: copy.danger.archiveAction,
                  pending: copy.danger.archiving,
                  confirmTitle: copy.danger.confirmTitle,
                  confirmDescription: copy.danger.confirmDescription,
                  confirmAction: copy.danger.confirmAction,
                }}
                workspaceName={workspaceName ?? ""}
                disabled={!versionAvailable || !workspaceName}
                pending={archiving}
                onConfirm={onArchive}
              />
            )}
            {canTransfer ? (
              <TransferOwnershipFlow
                copy={copy}
                workspaceName={workspaceName ?? ""}
                candidates={transferCandidates}
                disabled={!versionAvailable || !workspaceName}
                stepUp={ownershipStepUp}
                onTransfer={onTransfer}
                onReload={onReload}
                onInvite={onInviteForTransfer}
              />
            ) : null}
            {canDelete ? (
              <DangerFlow
                copy={copy}
                texts={{
                  title: copy.danger.deleteTitle,
                  description: copy.danger.deleteDescription,
                  action: copy.danger.deleteAction,
                  pending: copy.danger.deleting,
                  confirmTitle: copy.danger.deleteConfirmTitle,
                  confirmDescription: copy.danger.deleteConfirmDescription,
                  confirmAction: copy.danger.deleteConfirmAction,
                }}
                workspaceName={workspaceName ?? ""}
                disabled={!versionAvailable || !workspaceName || isPersonal}
                pending={deleting}
                note={isPersonal ? copy.danger.deletePersonal : null}
                onConfirm={onDelete}
              />
            ) : null}
          </SettingsSection>
        ) : null}
      </div>
    </div>
  );
}
