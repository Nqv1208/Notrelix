import * as React from "react";
import { Lock, RotateCw, TriangleAlert } from "lucide-react";
import {
  AlertDialog,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
  cn,
} from "@notrelix/ui-web";

import {
  archiveTargetLock,
  grantedActions,
  moveDifference,
  roleArchiveFailureOf,
  type ArchiveDestination,
  type CustomRole,
  type PermissionCatalogAction,
  type RoleArchiveFailure,
} from "../../core/roles";
import { BTN, BTN_PRIMARY, FOCUS } from "../shared/account-parts";
import { fillCopy, pluralCopy } from "../shared/account-surface-model";
import type { AccountAdminCopy } from "./account-admin.copy";

export interface RoleArchiveDialogProps {
  readonly copy: AccountAdminCopy;
  /** Absent while closed. */
  readonly role: CustomRole | null;
  readonly roles: readonly CustomRole[];
  readonly catalog: readonly PermissionCatalogAction[];
  readonly onClose: () => void;
  readonly onArchive: (
    role: CustomRole,
    destination: ArchiveDestination | null,
    idempotencyKey: string,
  ) => Promise<unknown>;
  readonly onArchived: (role: CustomRole, targetName: string | null) => void;
}

function newKey(): string {
  return typeof crypto !== "undefined" && "randomUUID" in crypto
    ? crypto.randomUUID()
    : `${Date.now()}-${Math.random().toString(16).slice(2)}`;
}

const BASE = "base";

export function RoleArchiveDialog({
  copy,
  role,
  roles,
  catalog,
  onClose,
  onArchive,
  onArchived,
}: RoleArchiveDialogProps) {
  const a = copy.archive;
  const [choice, setChoice] = React.useState<string>(BASE);
  const [busy, setBusy] = React.useState(false);
  const [failure, setFailure] = React.useState<RoleArchiveFailure | null>(null);
  const key = React.useRef<{ shape: string; key: string } | null>(null);

  // A fresh dialog for each role starts from the base role, which changes the least.
  React.useEffect(() => {
    setChoice(BASE);
    setFailure(null);
    key.current = null;
  }, [role?.id]);

  if (!role) return null;

  const held = role.memberCount;
  const baseName = copy.roles.builtIn[role.baseRole].name;
  const targets = roles.filter(
    (r) => r.status === "Active" && r.id !== role.id,
  );
  const target = targets.find((r) => r.id === choice) ?? null;
  const destination: ArchiveDestination | null =
    held === 0
      ? null
      : target
        ? { kind: "role", roleId: target.id }
        : { kind: "base" };
  const from = grantedActions(
    catalog,
    role.baseRole,
    role.addedActions,
    role.removedActions,
  );
  const to = target
    ? grantedActions(
        catalog,
        target.baseRole,
        target.addedActions,
        target.removedActions,
      )
    : grantedActions(catalog, role.baseRole);
  const difference = moveDifference(from, to);
  const people = (count: number) =>
    pluralCopy({ one: a.held_one, other: a.held_other }, count);

  const submit = async () => {
    const shape = JSON.stringify([role.id, role.version, destination]);
    if (key.current?.shape !== shape) key.current = { shape, key: newKey() };
    setBusy(true);
    setFailure(null);
    try {
      await onArchive(role, destination, key.current.key);
      onArchived(role, held === 0 ? null : (target?.name ?? baseName));
    } catch (error) {
      const kind = roleArchiveFailureOf(error);
      // A new list of holders needs a new choice, so the next try is a new request.
      if (kind === "stale") key.current = null;
      setFailure(kind);
    } finally {
      setBusy(false);
    }
  };

  return (
    <AlertDialog
      open
      onOpenChange={(open) => {
        if (!open && !busy) onClose();
      }}
    >
      <AlertDialogContent className="sm:max-w-[520px]">
        <AlertDialogHeader>
          <AlertDialogTitle>
            {fillCopy(a.title, { role: role.name })}
          </AlertDialogTitle>
          <AlertDialogDescription>
            {held === 0 ? a.nobody : people(held)}
          </AlertDialogDescription>
        </AlertDialogHeader>

        {failure ? (
          <div
            role="alert"
            className="flex items-start gap-2.5 rounded-[10px] bg-danger-subtle px-3.5 py-[11px] text-compact leading-[1.5] text-danger-text [&>svg]:mt-0.5 [&>svg]:size-4 [&>svg]:flex-none"
          >
            <TriangleAlert aria-hidden="true" />
            <span>
              {failure === "failed" ? (
                <>
                  <b className="font-semibold text-foreground">
                    {a.failedStrong}
                  </b>
                  {a.failed}
                </>
              ) : failure === "stale" ? (
                a.stale
              ) : failure === "billing-owner" ? (
                a.billingOwner
              ) : (
                a.forbidden
              )}
            </span>
          </div>
        ) : null}

        {held === 0 ? (
          <p className="m-0 text-compact leading-[1.55]">
            {fillCopy(a.emptyBody, { role: role.name })}
          </p>
        ) : (
          <div className="flex flex-col gap-3 text-compact leading-[1.55]">
            <p className="m-0">
              {pluralCopy({ one: a.body_one, other: a.body_other }, held)}
            </p>
            <fieldset disabled={busy} className="m-0 border-0 p-0">
              <legend className="mb-1.5 p-0 font-semibold">
                {pluralCopy({ one: a.moveTo_one, other: a.moveTo_other }, held)}
              </legend>
              <div
                role="radiogroup"
                className="flex max-h-[260px] flex-col overflow-auto rounded-[10px] border border-line-strong"
              >
                <TargetOption
                  name={fillCopy(a.baseOption, { base: baseName })}
                  detail={fillCopy(a.baseTag, { role: role.name })}
                  checked={choice === BASE}
                  onSelect={() => setChoice(BASE)}
                />
                {targets.map((option) => {
                  const lock = archiveTargetLock(role, option);
                  const optionBase = copy.roles.builtIn[option.baseRole].name;
                  return (
                    <TargetOption
                      key={option.id}
                      name={option.name}
                      detail={
                        lock === "higher-base"
                          ? fillCopy(a.lockHigher, { base: optionBase })
                          : lock === "other-kind"
                            ? fillCopy(a.lockKind, {
                                from: baseName.toLowerCase(),
                                to: optionBase,
                              })
                            : fillCopy(a.roleOption, {
                                base: optionBase,
                                people: people(option.memberCount),
                              })
                      }
                      locked={lock !== null}
                      checked={choice === option.id}
                      onSelect={() => setChoice(option.id)}
                    />
                  );
                })}
              </div>
            </fieldset>
            <p className="m-0">
              <b className="font-semibold">{a.compareStrong}</b>
              {fillCopy(a.compare, difference)}
            </p>
            <p className="m-0 text-crumb text-meta-foreground">{a.note}</p>
          </div>
        )}

        <AlertDialogFooter>
          <button
            type="button"
            disabled={busy}
            onClick={onClose}
            className={cn(BTN, FOCUS)}
          >
            {a.cancel}
          </button>
          <button
            type="button"
            disabled={busy || failure === "forbidden"}
            onClick={() => void submit()}
            className={cn(BTN_PRIMARY, FOCUS, "[&_svg]:size-[15px]")}
          >
            {failure === "failed" && !busy ? (
              <RotateCw aria-hidden="true" />
            ) : null}
            {busy
              ? a.archiving
              : failure === "failed"
                ? a.retry
                : held === 0
                  ? a.confirmEmpty
                  : pluralCopy(
                      { one: a.confirm_one, other: a.confirm_other },
                      held,
                    )}
          </button>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  );
}

function TargetOption({
  name,
  detail,
  checked,
  locked = false,
  onSelect,
}: {
  name: string;
  detail: string;
  checked: boolean;
  locked?: boolean;
  onSelect: () => void;
}) {
  return (
    <label
      className={cn(
        "flex items-start gap-2.5 border-t border-line px-3 py-2.5 first:border-t-0",
        locked
          ? "cursor-not-allowed text-meta-foreground"
          : "cursor-pointer hover:bg-state-hover",
        checked && "bg-brand-subtle",
      )}
    >
      {locked ? (
        <Lock aria-hidden="true" className="mt-0.5 size-3.5 flex-none" />
      ) : null}
      <input
        type="radio"
        name="archive-target"
        checked={checked}
        disabled={locked}
        onChange={onSelect}
        className={cn(
          "mt-1 size-3.5 flex-none accent-primary",
          locked && "sr-only",
        )}
      />
      <span className="min-w-0">
        <b className={cn("block font-semibold", !locked && "text-foreground")}>
          {name}
        </b>
        <small className="block text-crumb leading-[1.45] text-meta-foreground">
          {detail}
        </small>
      </span>
    </label>
  );
}
