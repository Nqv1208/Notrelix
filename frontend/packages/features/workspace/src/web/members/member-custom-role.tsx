import * as React from "react";
import { ArrowRight } from "lucide-react";
import {
  AlertDialog,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
  Badge,
  Button,
  Checkbox,
  SelectGroup,
  SelectItem,
  SelectLabel,
  SelectSeparator,
  Spinner,
  cn,
} from "@notrelix/ui-web";

import { identityToneFor } from "../../core/model/navigation";
import type {
  WorkspaceMember,
  WorkspaceRole,
} from "../../core/types/workspace";
import { IdentityMark } from "../shell/shell-link";
import { formatCopy, pluralCopy } from "../shell/shell-models";
import type { WorkspaceMembersCopy } from "./workspace-members.copy";

/** A custom role this workspace may give, as the role menu shows it. */
export interface CustomRoleChoice {
  readonly id: string;
  readonly name: string;
  readonly base: WorkspaceRole;
  /** Members holding it in this workspace. */
  readonly here: number;
  /** Its difference from the base, such as "+2 −8"; empty when it matches the base. */
  readonly diff: string;
  /** Delegates billing; the only kind of role a workspace Owner can be given. */
  readonly billing?: boolean;
}

export type RoleTarget =
  | { readonly kind: "custom"; readonly role: CustomRoleChoice }
  | { readonly kind: "builtin"; readonly role: WorkspaceRole };

export type CustomRoleFailure =
  | "gone"
  | "frozen"
  | "archived"
  | "no-seat"
  | "seats-on-hold"
  | "billing-owner-only"
  | "forbidden"
  | "failed";

/** `custom-kept`: the new built-in role is saved, but the custom role could not be taken off and still applies. */
export type RoleChangeFailure =
  CustomRoleFailure | "custom-kept" | "custom-kept-billing";

/** The plan's member seats; `limit` is null when the plan has no limit. */
export interface SeatCheck {
  readonly used: number;
  readonly limit: number | null;
}

/** Free member seats, or null when the plan has no limit. */
export function seatsLeft(seats: SeatCheck): number | null {
  return seats.limit === null ? null : Math.max(seats.limit - seats.used, 0);
}

/** A Guest given a role based on Member or Admin becomes a member and takes a seat. */
export function takesSeat(
  member: WorkspaceMember,
  role: CustomRoleChoice,
): boolean {
  return member.role === "guest" && role.base !== "guest";
}

export interface MemberCustomRoles {
  readonly choices: readonly CustomRoleChoice[];
  /** The plan no longer includes custom roles: held ones stay, none can be given. */
  readonly frozen: boolean;
  /** The custom role each member holds here, by user id. */
  readonly held: ReadonlyMap<string, CustomRoleChoice>;
  /** Whom to ask about seats: the billing managers by name. */
  readonly billingManagers?: readonly string[];
  /** Account administration's roles page, for people who may open it. */
  readonly manageHref: string | null;
  /** Member seats as last read; null while unknown, so a Guest is still asked to confirm. */
  readonly seats: SeatCheck | null;
  /** Reads the seats again, after a refusal or when the person asks. */
  readonly recheckSeats: () => void;
  /** The plan and seats page. */
  readonly billingHref: string | null;
  /** Action names, already labelled, that the change gives and takes. */
  readonly describe: (
    member: WorkspaceMember,
    target: RoleTarget,
  ) => { readonly gained: readonly string[]; readonly lost: readonly string[] };
  readonly onChange: (
    member: WorkspaceMember,
    target: RoleTarget,
  ) => Promise<RoleChangeFailure | null>;
  /** Gives one role to each person on their own; the answer holds each person's outcome by user id. */
  readonly assignMany: (
    members: readonly WorkspaceMember[],
    role: CustomRoleChoice,
  ) => Promise<ReadonlyMap<string, CustomRoleFailure | null>>;
}

export const CUSTOM_VALUE_PREFIX = "custom:";

export function customRoleValue(id: string): string {
  return `${CUSTOM_VALUE_PREFIX}${id}`;
}

/** The custom group of a member's role menu. */
export function CustomRoleOptions({
  copy,
  roles,
}: {
  copy: WorkspaceMembersCopy;
  roles: MemberCustomRoles;
}) {
  const c = copy.customRoles;
  if (roles.choices.length === 0) return null;
  return (
    <>
      <SelectSeparator />
      <SelectGroup>
        <SelectLabel>{roles.frozen ? c.groupFrozen : c.group}</SelectLabel>
        {roles.choices.map((choice) => {
          const here = pluralCopy(
            { one: c.here_one, other: c.here_other },
            choice.here,
          );
          const description = roles.frozen
            ? formatCopy(c.frozen, { here })
            : [
                formatCopy(c.based, { base: copy.roles[choice.base], here }),
                choice.diff,
              ]
                .filter(Boolean)
                .join(" · ");
          return (
            <SelectItem
              key={choice.id}
              value={customRoleValue(choice.id)}
              description={description}
              disabled={roles.frozen}
            >
              {choice.name}
            </SelectItem>
          );
        })}
      </SelectGroup>
      {roles.manageHref ? (
        <>
          <SelectSeparator />
          <a
            href={roles.manageHref}
            className="block rounded-md px-2 py-1.5 text-metadata text-muted-foreground hover:bg-state-hover hover:text-foreground"
          >
            {roles.frozen ? c.whyFrozen : c.manage}
          </a>
        </>
      ) : null}
    </>
  );
}

const LISTED = 5;

function actionList(
  copy: WorkspaceMembersCopy,
  actions: readonly string[],
): string {
  const shown = actions.slice(0, LISTED).join(", ");
  const rest = actions.length - LISTED;
  return rest > 0
    ? `${shown}${formatCopy(copy.customRoles.more, { count: rest })}`
    : shown;
}

export interface CustomRoleRequest {
  readonly member: WorkspaceMember;
  readonly target: RoleTarget;
  /** The custom role the member holds now, if any. */
  readonly from: CustomRoleChoice | null;
}

/**
 * Confirms one member's change to or from a custom role, with what they gain and lose. A refusal keeps
 * the dialog open with its reason; nothing changed on the server.
 */
export function CustomRoleChangeDialog({
  copy,
  roles,
  request,
  workspaceName,
  managers,
  onClose,
}: {
  copy: WorkspaceMembersCopy;
  roles: MemberCustomRoles;
  request: CustomRoleRequest | null;
  workspaceName: string;
  /** People who can add seats, named when none are left. */
  managers: readonly string[];
  onClose: () => void;
}) {
  const c = copy.customRoles;
  const [working, setWorking] = React.useState(false);
  const [failure, setFailure] = React.useState<RoleChangeFailure | null>(null);
  const [seatTicked, setSeatTicked] = React.useState(false);
  React.useEffect(() => {
    setWorking(false);
    setFailure(null);
    setSeatTicked(false);
  }, [request]);

  if (!request) return null;
  const { member, target, from } = request;
  // Returning to the member's own built-in role takes the custom role off; it is not a change of role.
  const removing =
    from !== null && target.kind === "builtin" && target.role === member.role;
  const fromLabel = from ? from.name : copy.roles[member.role];
  const toLabel =
    target.kind === "custom" ? target.role.name : copy.roles[target.role];
  const values = {
    name: member.name,
    base: copy.roles[member.role],
    role: from?.name ?? "",
  };
  const { gained, lost } = roles.describe(member, target);
  const seat = target.kind === "custom" && takesSeat(member, target.role);
  const stillGuest =
    member.role === "guest" &&
    target.kind === "custom" &&
    target.role.base === "guest";
  const left = roles.seats ? seatsLeft(roles.seats) : null;
  const full = seat && left === 0;

  const submit = async () => {
    setWorking(true);
    setFailure(null);
    const result = await roles.onChange(member, target);
    setWorking(false);
    if (!result) {
      onClose();
      return;
    }
    setFailure(result);
    // The seats moved under the person: they confirm again against the new count.
    if (result === "no-seat") {
      setSeatTicked(false);
      roles.recheckSeats();
    }
  };

  return (
    <AlertDialog
      open
      onOpenChange={(open) => {
        if (!open && !working) onClose();
      }}
    >
      <AlertDialogContent>
        <AlertDialogHeader>
          <AlertDialogTitle>
            {full
              ? c.seat.fullTitle
              : formatCopy(removing ? c.removeTitle : c.changeTitle, values)}
          </AlertDialogTitle>
          <p className="flex items-center gap-1.5 text-label text-foreground">
            <span>{fromLabel}</span>
            <ArrowRight
              aria-hidden="true"
              className="size-3.5 text-muted-foreground"
            />
            <span className="sr-only">→</span>
            <span>{toLabel}</span>
          </p>
          <AlertDialogDescription>
            {formatCopy(removing ? c.removeBody : c.changeBody, values)}
          </AlertDialogDescription>
        </AlertDialogHeader>
        <div className="flex flex-col gap-2 rounded-md border border-border p-3">
          <span className="flex min-w-0 items-center gap-2">
            <IdentityMark
              name={member.name}
              tone={identityToneFor(member.userId)}
              shape="round"
              imageUrl={member.avatarUrl}
            />
            <span className="flex min-w-0 flex-col">
              <span className="truncate text-label text-foreground">
                {member.name}
              </span>
              {member.jobTitle ? (
                <span className="truncate text-metadata text-muted-foreground">
                  {member.jobTitle}
                </span>
              ) : null}
            </span>
          </span>
          {seat ? (
            <span className="flex">
              <Badge
                variant="outline"
                className="border-warning-subtle bg-warning-subtle text-warning-text"
              >
                {c.bulk.guestSeat}
              </Badge>
            </span>
          ) : null}
          {gained.length === 0 && lost.length === 0 ? (
            <p className="text-metadata text-muted-foreground">{c.noChange}</p>
          ) : null}
          {gained.length > 0 ? (
            <p className="text-metadata text-foreground">
              <strong className="font-medium text-success-text">
                {formatCopy(c.gained, { count: gained.length })}
              </strong>{" "}
              {actionList(copy, gained)}
            </p>
          ) : null}
          {lost.length > 0 ? (
            <p className="text-metadata text-foreground">
              <strong className="font-medium text-danger-text">
                {formatCopy(c.lost, { count: lost.length })}
              </strong>{" "}
              {actionList(copy, lost)}
            </p>
          ) : null}
        </div>
        {stillGuest ? (
          <p className="text-metadata text-muted-foreground">
            {c.seat.staysGuest}
          </p>
        ) : null}
        {seat ? (
          <SeatPanel
            copy={copy}
            seats={roles.seats}
            name={member.name}
            workspaceName={workspaceName}
            managers={managers}
            billingHref={roles.billingHref}
            ticked={seatTicked}
            onTick={setSeatTicked}
            raced={failure === "no-seat"}
            onRecheck={roles.recheckSeats}
          />
        ) : null}
        {failure && !(seat && failure === "no-seat") ? (
          <p role="alert" className="text-metadata text-danger-text">
            {formatCopy(c.failed[failure], values)}
          </p>
        ) : null}
        <AlertDialogFooter>
          <AlertDialogCancel disabled={working} className="max-md:h-touch">
            {c.cancel}
          </AlertDialogCancel>
          <Button
            variant={removing ? "destructive" : "default"}
            className="max-md:h-touch"
            disabled={working || (seat && (full || !seatTicked))}
            onClick={() => void submit()}
          >
            {working ? <Spinner aria-hidden="true" /> : null}
            {working
              ? c.working
              : removing
                ? c.removeAction
                : seat
                  ? full
                    ? c.seat.give
                    : c.seat.giveAndSeat
                  : c.changeAction}
          </Button>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  );
}

/**
 * The seat a Guest takes when given a role based on Member: the count as last read, an explicit
 * confirmation, and the ways out when none is left. The server checks the seat again when it saves.
 */
function SeatPanel({
  copy,
  seats,
  name,
  workspaceName,
  managers,
  billingHref,
  ticked,
  onTick,
  raced,
  onRecheck,
}: {
  copy: WorkspaceMembersCopy;
  seats: SeatCheck | null;
  name: string;
  workspaceName: string;
  managers: readonly string[];
  billingHref: string | null;
  ticked: boolean;
  onTick: (ticked: boolean) => void;
  raced: boolean;
  onRecheck: () => void;
}) {
  const c = copy.customRoles.seat;
  const left = seats ? seatsLeft(seats) : null;
  const full = left === 0;
  const counts = seats
    ? { used: seats.used, limit: seats.limit ?? 0 }
    : { used: 0, limit: 0 };
  const status = !seats
    ? copy.customRoles.bulk.guestSeatBody
    : left === null
      ? formatCopy(c.unlimited, { name })
      : full
        ? formatCopy(c.full, counts)
        : formatCopy(c.checked, {
            left,
            after: left - 1,
            name,
            workspace: workspaceName,
          });
  return (
    <div className="flex flex-col gap-2">
      {raced ? (
        <div
          role="alert"
          className="flex flex-col gap-1 rounded-md bg-danger-subtle p-2 text-metadata text-danger-text"
        >
          <span>{formatCopy(c.raced, { name })}</span>
          {seats ? (
            <span className="text-foreground">
              {formatCopy(c.recheckResult, counts)}
            </span>
          ) : null}
          <span>
            <Button
              size="sm"
              variant="outline"
              className="max-md:h-touch"
              onClick={onRecheck}
            >
              {c.recheck}
            </Button>
          </span>
        </div>
      ) : null}
      <div
        className={cn(
          "flex flex-col gap-2 rounded-md p-2",
          full ? "bg-danger-subtle" : "bg-warning-subtle",
        )}
      >
        <p
          className={cn(
            "text-metadata",
            full ? "text-danger-text" : "text-foreground",
          )}
        >
          {status}
        </p>
        <label
          className={cn(
            "flex items-start gap-2 text-metadata text-foreground",
            full ? "cursor-not-allowed opacity-60" : "cursor-pointer",
          )}
        >
          <Checkbox
            className="mt-0.5"
            checked={ticked && !full}
            disabled={full}
            onCheckedChange={(value) => onTick(value === true)}
          />
          {formatCopy(copy.customRoles.bulk.guestConfirm, {
            name,
            workspace: workspaceName,
          })}
        </label>
      </div>
      {full ? (
        <p className="text-metadata text-muted-foreground">
          {formatCopy(c.wayOut, {
            managers:
              managers.length > 0 ? managers.join(", ") : c.ownerFallback,
          })}{" "}
          {billingHref ? (
            <a
              href={billingHref}
              className="font-medium text-primary underline-offset-2 hover:underline"
            >
              {c.viewPlan}
            </a>
          ) : null}
        </p>
      ) : null}
    </div>
  );
}
