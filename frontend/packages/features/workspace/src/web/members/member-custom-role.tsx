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
  Button,
  SelectGroup,
  SelectItem,
  SelectLabel,
  SelectSeparator,
  Spinner,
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
}

export type RoleTarget =
  | { readonly kind: "custom"; readonly role: CustomRoleChoice }
  | { readonly kind: "builtin"; readonly role: WorkspaceRole };

export type CustomRoleFailure =
  "gone" | "frozen" | "archived" | "no-seat" | "forbidden" | "failed";

export interface MemberCustomRoles {
  readonly choices: readonly CustomRoleChoice[];
  /** The plan no longer includes custom roles: held ones stay, none can be given. */
  readonly frozen: boolean;
  /** The custom role each member holds here, by user id. */
  readonly held: ReadonlyMap<string, CustomRoleChoice>;
  /** Account administration's roles page, for people who may open it. */
  readonly manageHref: string | null;
  /** Action names, already labelled, that the change gives and takes. */
  readonly describe: (
    member: WorkspaceMember,
    target: RoleTarget,
  ) => { readonly gained: readonly string[]; readonly lost: readonly string[] };
  readonly onChange: (
    member: WorkspaceMember,
    target: RoleTarget,
  ) => Promise<CustomRoleFailure | null>;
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
  onClose,
}: {
  copy: WorkspaceMembersCopy;
  roles: MemberCustomRoles;
  request: CustomRoleRequest | null;
  onClose: () => void;
}) {
  const c = copy.customRoles;
  const [working, setWorking] = React.useState(false);
  const [failure, setFailure] = React.useState<CustomRoleFailure | null>(null);
  React.useEffect(() => {
    setWorking(false);
    setFailure(null);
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

  const submit = async () => {
    setWorking(true);
    setFailure(null);
    const result = await roles.onChange(member, target);
    setWorking(false);
    if (result) setFailure(result);
    else onClose();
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
            {formatCopy(removing ? c.removeTitle : c.changeTitle, values)}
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
        {failure ? (
          <p role="alert" className="text-metadata text-danger-text">
            {c.failed[failure]}
          </p>
        ) : null}
        <AlertDialogFooter>
          <AlertDialogCancel disabled={working}>{c.cancel}</AlertDialogCancel>
          <Button
            variant={removing ? "destructive" : "default"}
            disabled={working}
            onClick={() => void submit()}
          >
            {working ? <Spinner aria-hidden="true" /> : null}
            {working ? c.working : removing ? c.removeAction : c.changeAction}
          </Button>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  );
}
