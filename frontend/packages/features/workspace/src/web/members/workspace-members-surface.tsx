import * as React from "react";
import {
  Info,
  Mail,
  MoreHorizontal,
  Pencil,
  Plus,
  RotateCw,
  Search,
  Trash2,
  UserPlus,
  X,
} from "lucide-react";
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
  Dialog,
  DialogContent,
  DialogDescription,
  DialogTitle,
  Badge,
  Button,
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
  Field,
  FieldError,
  FieldLabel,
  Input,
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
  Skeleton,
  Spinner,
  Tabs,
  Textarea,
  TabsContent,
  TabsList,
  TabsTrigger,
  cn,
} from "@notrelix/ui-web";
import {
  INVITABLE_ROLES,
  MAX_INVITES_AT_ONCE,
  countOwners,
  invitationState,
  isWorkspaceAdmin,
  memberCapabilities,
  parseInviteList,
} from "../../core/model/members";
import {
  identityToneFor,
  normalizeSearchText,
} from "../../core/model/navigation";
import type {
  CreateWorkspaceInvitationInput,
  InvitationEntryInput,
  InvitationEntryRefusalReason,
  WorkspaceInvitation,
  WorkspaceMember,
  WorkspaceRole,
} from "../../core/types/workspace";
import type { InviteManyOutcome } from "../../core/types/workspace";
import type { SectionState, SurfaceFormatters } from "../home/home-models";
import { IdentityMark } from "../shell/shell-link";
import { formatCopy } from "../shell/shell-models";
import {
  EditJobTitleDialog,
  type JobTitleOutcome,
} from "./edit-job-title-dialog";
import type { WorkspaceMembersCopy } from "./workspace-members.copy";
import { CustomRoleBulkDialog } from "./member-custom-role-bulk";
import { InviteSeatsNote, type InviteSeats } from "./invite-seats";
import { MemberRoleProfile } from "./member-role-profile";
import {
  CUSTOM_VALUE_PREFIX,
  CustomRoleChangeDialog,
  CustomRoleOptions,
  customRoleValue,
  type CustomRoleChoice,
  type CustomRoleRequest,
  type MemberCustomRoles,
} from "./member-custom-role";

/** A Team or Space the inviter may put an invited person into. */
export interface InvitationEntryTarget {
  readonly id: string;
  readonly name: string;
}

/**
 * What the inviter may assign (WSP-026): `null` for a kind they hold no action for, so it is not offered.
 * The producer decides again on the invitation; this only shapes the picker.
 */
export interface InvitationEntryOptions {
  readonly teams: readonly InvitationEntryTarget[] | null;
  readonly spaces: readonly InvitationEntryTarget[] | null;
}

export type MembersTab = "members" | "invitations";

export interface WorkspaceMembersSurfaceProps {
  readonly copy: WorkspaceMembersCopy;
  readonly formatters: SurfaceFormatters;
  /** Reference time for invitation expiry (epoch ms). */
  readonly now: number;
  readonly workspaceName: string | null;
  readonly viewer: {
    readonly userId: string | null;
    readonly role: WorkspaceRole | null;
  };
  readonly members: SectionState<readonly WorkspaceMember[]>;
  /** `null` hides the Invitations tab (members who are not admins). */
  readonly invitations: SectionState<readonly WorkspaceInvitation[]> | null;
  readonly tab: MembersTab;
  readonly onTabChange: (tab: MembersTab) => void;
  /** Members with a write in flight. */
  readonly pendingMemberIds: ReadonlySet<string>;
  readonly pendingInvitationIds: ReadonlySet<string>;
  readonly inviting: boolean;
  /** A field-level invite failure (the typed address is kept). */
  readonly inviteError: string | null;
  /** Incremented by the host after a successful invite to clear the form. */
  readonly inviteResetKey: number;
  readonly onChangeRole: (member: WorkspaceMember, role: WorkspaceRole) => void;
  readonly onRemove: (member: WorkspaceMember) => void;
  readonly onSuspend: (member: WorkspaceMember) => void;
  readonly onActivate: (member: WorkspaceMember) => void;
  /** Sets another member's job title; absent hides the action (Owner and Admin only). */
  readonly onSaveJobTitle?: (
    member: WorkspaceMember,
    title: string | null,
  ) => Promise<JobTitleOutcome>;
  /** Teams and Spaces the inviter may name on an invitation; absent hides the picker. */
  readonly entryOptions?: InvitationEntryOptions | null;
  /**
   * Entries the producer refused, by `kind:targetId` (`Wsp-Var-Invites-Entry-Denied`): the reason shows under the
   * entry it belongs to.
   */
  readonly entryRefusals?: ReadonlyMap<string, InvitationEntryRefusalReason>;
  readonly onInvite: (input: CreateWorkspaceInvitationInput) => void;
  /** Invites several addresses typed at once; absent, one address at a time. */
  readonly onInviteMany?: (
    inputs: readonly CreateWorkspaceInvitationInput[],
  ) => void;
  /** The per-address outcomes of the last batch (`Wsp-Var-Invites-Bulk`); `null` or absent shows no dialog. */
  readonly inviteResults?: readonly InviteManyOutcome[] | null;
  readonly onDismissInviteResults?: () => void;
  /** Changes the role a waiting invitation offers; absent shows the role as text. */
  readonly onChangeInvitationRole?: (
    invitation: WorkspaceInvitation,
    role: CreateWorkspaceInvitationInput["role"],
  ) => void;
  /** Sends a waiting invitation again; absent hides the action. */
  readonly onResend?: (invitation: WorkspaceInvitation) => void;
  readonly onRevoke: (invitation: WorkspaceInvitation) => void;
  readonly onRetryMembers: () => void;
  readonly onRetryInvitations: () => void;
  /** Custom roles the role menu offers and the ones members hold; absent shows built-in roles only. */
  readonly customRoles?: MemberCustomRoles | null;
  /** Opens the access check for this member; absent for whoever cannot run it. */
  readonly onExplain?: ((member: WorkspaceMember) => void) | null;
  /** The plan's seats, shown in the invitation dialog; absent for whoever may not read billing. */
  readonly inviteSeats?: InviteSeats | null;
}

type Confirmation =
  | { readonly type: "remove" | "suspend"; readonly member: WorkspaceMember }
  | {
      readonly type: "demote";
      readonly member: WorkspaceMember;
      readonly role: WorkspaceRole;
    }
  | { readonly type: "revoke"; readonly invitation: WorkspaceInvitation };

/** A role that gives fewer permissions asks first; raising one does not. */
const ROLE_RANK: Record<WorkspaceRole, number> = {
  owner: 3,
  admin: 2,
  member: 1,
  guest: 0,
};

const DATE_FORMAT: Intl.DateTimeFormatOptions = { dateStyle: "medium" };

function SectionError({
  message,
  retry,
  onRetry,
}: {
  message: string;
  retry: string;
  /** Absent when trying again cannot help (the read was refused). */
  onRetry?: () => void;
}) {
  return (
    <div
      role="alert"
      className="flex flex-wrap items-center justify-between gap-3 rounded-lg border border-border bg-surface-panel px-4 py-3"
    >
      <p className="text-body text-muted-foreground">{message}</p>
      {onRetry ? (
        <Button variant="outline" size="sm" onClick={onRetry}>
          {retry}
        </Button>
      ) : null}
    </div>
  );
}

function RowsSkeleton({ label, rows = 5 }: { label: string; rows?: number }) {
  return (
    <div
      role="status"
      aria-label={label}
      className="overflow-hidden rounded-lg border border-border bg-surface-panel"
    >
      {Array.from({ length: rows }, (_, index) => (
        <div
          key={index}
          className="flex h-14 items-center gap-3 border-b border-border px-4 last:border-0"
        >
          <Skeleton className="size-8 rounded-full" />
          <Skeleton className={index % 2 ? "h-3.5 w-40" : "h-3.5 w-32"} />
          <Skeleton className="ml-auto h-8 w-28" />
        </div>
      ))}
    </div>
  );
}

/**
 * Routes a choice from a member's role menu: a custom role, or leaving one, confirms with gains and losses;
 * a built-in role that gives fewer permissions confirms first; raising one applies at once.
 */
function chooseRole(
  value: string,
  {
    member,
    held,
    customRoles,
    onCustomRole,
    onConfirm,
    onChangeRole,
  }: {
    member: WorkspaceMember;
    held: CustomRoleChoice | null;
    customRoles: MemberCustomRoles | null;
    onCustomRole: (request: CustomRoleRequest) => void;
    onConfirm: (confirmation: Confirmation) => void;
    onChangeRole: WorkspaceMembersSurfaceProps["onChangeRole"];
  },
) {
  if (value.startsWith(CUSTOM_VALUE_PREFIX)) {
    const id = value.slice(CUSTOM_VALUE_PREFIX.length);
    const role = customRoles?.choices.find((c) => c.id === id);
    if (role && role.id !== held?.id)
      onCustomRole({ member, target: { kind: "custom", role }, from: held });
    return;
  }
  const role = value as WorkspaceRole;
  if (held) {
    onCustomRole({ member, target: { kind: "builtin", role }, from: held });
    return;
  }
  if (role === member.role) return;
  if (ROLE_RANK[role] < ROLE_RANK[member.role])
    onConfirm({ type: "demote", member, role });
  else onChangeRole(member, role);
}

// The row menu is not modal: a modal menu hides the page with aria-hidden while the row's own controls stay
// focusable, which axe reports as aria-hidden-focus.
function MemberRow({
  member,
  copy,
  formatters,
  viewer,
  ownerCount,
  pending,
  onChangeRole,
  onActivate,
  onEditJobTitle,
  onConfirm,
  customRoles,
  onCustomRole,
  onOpenProfile,
  onExplain,
}: {
  member: WorkspaceMember;
  copy: WorkspaceMembersCopy;
  formatters: SurfaceFormatters;
  viewer: WorkspaceMembersSurfaceProps["viewer"];
  ownerCount: number;
  pending: boolean;
  onChangeRole: WorkspaceMembersSurfaceProps["onChangeRole"];
  onActivate: WorkspaceMembersSurfaceProps["onActivate"];
  /** Set only when the viewer may edit job titles (Owner and Admin). */
  onEditJobTitle: ((member: WorkspaceMember) => void) | null;
  onConfirm: (confirmation: Confirmation) => void;
  customRoles: MemberCustomRoles | null;
  onCustomRole: (request: CustomRoleRequest) => void;
  /** Opens the member's roles; null while custom roles are not shown. */
  onOpenProfile: ((member: WorkspaceMember) => void) | null;
  onExplain: ((member: WorkspaceMember) => void) | null;
}) {
  const caps = memberCapabilities(member, viewer, ownerCount);
  // An Owner keeps the Owner role; a billing role they hold shows on their profile only.
  const held =
    member.role === "owner"
      ? null
      : (customRoles?.held.get(member.userId) ?? null);
  const canGiveCustom = customRoles !== null && caps.assignableRoles.length > 0;
  const isSelf = viewer.userId !== null && viewer.userId === member.userId;
  const reasonId = React.useId();
  const blockedReason =
    caps.roleBlockedBy && caps.roleBlockedBy !== "not-admin"
      ? copy.blocked[caps.roleBlockedBy]
      : null;
  // A job title is a profile fact, not a role change: it does not follow the actor-versus-target guard.
  // Everyone else's title is edited here; your own title has its own profile page.
  const canEditTitle = onEditJobTitle !== null && !isSelf;
  const canTakeOffCustom = held !== null && canGiveCustom;
  const hasActions =
    caps.canRemove ||
    caps.canSuspend ||
    caps.canActivate ||
    canEditTitle ||
    canTakeOffCustom ||
    onOpenProfile !== null ||
    onExplain !== null;

  return (
    <>
      <tr
        role="row"
        className="border-t border-border first:border-t-0 hover:bg-state-hover max-sm:grid max-sm:grid-cols-[minmax(0,1fr)_auto] max-sm:items-center max-sm:gap-x-2 max-sm:px-4 max-sm:py-2"
      >
        <td
          role="cell"
          className="w-full min-w-36 max-w-0 px-4 py-2.5 align-middle max-sm:col-start-1 max-sm:row-start-1 max-sm:min-w-0 max-sm:max-w-none max-sm:px-0"
        >
          <span className="flex min-w-0 items-center gap-3">
            <IdentityMark
              name={member.name}
              tone={identityToneFor(member.userId)}
              shape="round"
              imageUrl={member.avatarUrl}
            />
            <span className="flex min-w-0 flex-col">
              <span className="flex min-w-0 items-center gap-2">
                <span className="truncate text-label text-foreground @max-2xl:line-clamp-2 @max-2xl:whitespace-normal @max-2xl:break-words">
                  {member.name}
                </span>
                {isSelf ? (
                  <Badge variant="secondary" className="shrink-0">
                    {copy.you}
                  </Badge>
                ) : null}
              </span>
              {member.jobTitle ? (
                <span className="truncate text-metadata text-muted-foreground @max-2xl:whitespace-normal @max-2xl:break-words">
                  {member.jobTitle}
                </span>
              ) : null}
              {blockedReason ? (
                <span
                  id={reasonId}
                  className="flex items-start gap-1 text-metadata text-muted-foreground @max-2xl:hidden"
                >
                  <Info
                    aria-hidden="true"
                    className="mt-0.5 size-3.5 shrink-0"
                  />
                  <span className="min-w-0 break-words">{blockedReason}</span>
                </span>
              ) : null}
            </span>
          </span>
        </td>
        <td
          role="cell"
          className="px-2 py-2.5 align-middle whitespace-nowrap max-sm:col-start-1 max-sm:row-start-2 max-sm:px-0 max-sm:pt-0 max-sm:pb-1"
        >
          {caps.assignableRoles.length > 0 ? (
            <Select
              value={held ? customRoleValue(held.id) : member.role}
              disabled={pending}
              onValueChange={(value) =>
                chooseRole(value, {
                  member,
                  held,
                  customRoles,
                  onCustomRole,
                  onConfirm,
                  onChangeRole,
                })
              }
            >
              <SelectTrigger
                size="sm"
                className="w-24 focus-visible:ring-focus-ring max-md:h-touch! max-sm:w-full max-sm:max-w-56 sm:w-36"
                aria-label={formatCopy(
                  pending ? copy.roleUpdating : copy.roleSelect,
                  { name: member.name },
                )}
              >
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                {caps.assignableRoles.map((role) => (
                  <SelectItem
                    key={role}
                    value={role}
                    description={copy.roleHelp[role]}
                  >
                    {copy.roles[role]}
                  </SelectItem>
                ))}
                {canGiveCustom && customRoles ? (
                  <CustomRoleOptions copy={copy} roles={customRoles} />
                ) : null}
              </SelectContent>
            </Select>
          ) : (
            <span
              className="text-body text-foreground"
              aria-describedby={blockedReason ? reasonId : undefined}
            >
              {held ? held.name : copy.roles[member.role]}
            </span>
          )}
          {held ? (
            <span className="block text-metadata text-muted-foreground">
              {formatCopy(copy.customRoles.heldBase, {
                base: copy.roles[held.base],
              })}
            </span>
          ) : null}
        </td>
        <td
          role="cell"
          className="hidden px-2 py-2.5 align-middle whitespace-nowrap text-metadata tabular-nums text-muted-foreground @2xl:table-cell"
        >
          {member.joinedAt
            ? formatters.date(member.joinedAt, DATE_FORMAT)
            : "—"}
        </td>
        <td
          role="cell"
          className="hidden px-2 py-2.5 align-middle whitespace-nowrap sm:table-cell"
        >
          {member.membership === "suspended" ? (
            <Badge
              variant="outline"
              className="border-warning-subtle bg-warning-subtle text-warning-subtle-foreground"
            >
              {copy.status.suspended}
            </Badge>
          ) : member.membership === "active" ? (
            <span className="text-metadata text-muted-foreground">
              {copy.status.active}
            </span>
          ) : (
            <span
              className="text-metadata text-muted-foreground"
              title={copy.status.unknownHint}
            >
              <span aria-hidden="true">{copy.status.unknown}</span>
              <span className="sr-only">{copy.status.unknownHint}</span>
            </span>
          )}
        </td>
        <td
          role="cell"
          className="w-12 px-2 py-2.5 text-right align-middle max-sm:col-start-2 max-sm:row-span-2 max-sm:row-start-1 max-sm:w-auto max-sm:px-0"
        >
          {pending ? (
            <span className="inline-flex size-8 items-center justify-center">
              <Spinner aria-hidden="true" />
              <span className="sr-only">
                {formatCopy(copy.roleUpdating, { name: member.name })}
              </span>
            </span>
          ) : hasActions ? (
            <DropdownMenu modal={false}>
              <DropdownMenuTrigger asChild>
                <Button
                  variant="ghost"
                  size="icon-sm"
                  aria-label={formatCopy(copy.rowMenu, { name: member.name })}
                  className="focus-visible:ring-focus-ring max-md:size-touch"
                >
                  <MoreHorizontal aria-hidden="true" />
                </Button>
              </DropdownMenuTrigger>
              <DropdownMenuContent align="end" className="w-56">
                {onOpenProfile ? (
                  <DropdownMenuItem onSelect={() => onOpenProfile(member)}>
                    {copy.customRoles.profile.open}
                  </DropdownMenuItem>
                ) : null}
                {onExplain ? (
                  <DropdownMenuItem onSelect={() => onExplain(member)}>
                    {copy.customRoles.access.why}
                  </DropdownMenuItem>
                ) : null}
                {canEditTitle ? (
                  <DropdownMenuItem onSelect={() => onEditJobTitle?.(member)}>
                    <Pencil aria-hidden="true" />
                    {copy.actions.editJobTitle}
                  </DropdownMenuItem>
                ) : null}
                {canTakeOffCustom ? (
                  <DropdownMenuItem
                    onSelect={() =>
                      onCustomRole({
                        member,
                        target: { kind: "builtin", role: member.role },
                        from: held,
                      })
                    }
                  >
                    {copy.customRoles.removeAction}
                  </DropdownMenuItem>
                ) : null}
                {caps.canActivate ? (
                  <DropdownMenuItem onSelect={() => onActivate(member)}>
                    {copy.actions.activate}
                  </DropdownMenuItem>
                ) : null}
                {caps.canSuspend ? (
                  <DropdownMenuItem
                    onSelect={() => onConfirm({ type: "suspend", member })}
                  >
                    {copy.actions.suspend}
                  </DropdownMenuItem>
                ) : null}
                {caps.canRemove ? (
                  <>
                    <DropdownMenuSeparator />
                    <DropdownMenuItem
                      variant="destructive"
                      onSelect={() => onConfirm({ type: "remove", member })}
                    >
                      <Trash2 aria-hidden="true" />
                      {copy.actions.remove}
                    </DropdownMenuItem>
                  </>
                ) : null}
              </DropdownMenuContent>
            </DropdownMenu>
          ) : null}
        </td>
      </tr>
      {blockedReason ? (
        // On a phone the member column is too narrow for the sentence: it takes the full row width below.
        // The cell above keeps the hidden copy the role is described by.
        <tr aria-hidden="true" className="@2xl:hidden">
          <td colSpan={5} className="px-4 pb-3">
            <span className="flex items-start gap-1 text-metadata text-muted-foreground">
              <Info aria-hidden="true" className="mt-0.5 size-3.5 shrink-0" />
              <span className="min-w-0 break-words">{blockedReason}</span>
            </span>
          </td>
        </tr>
      ) : null}
    </>
  );
}

/**
 * The Teams and Spaces an invitation puts the person into on acceptance (`Wsp-Var-Invites-Invite`): a picker
 * of what the inviter may assign, each chosen entry with its role and a remove button. A kind the inviter
 * holds no action for is not offered and says why; the producer checks every entry again.
 */
function InvitationEntries({
  copy,
  options,
  guest,
  entries,
  refusals,
  onChange,
}: {
  copy: WorkspaceMembersCopy;
  options: InvitationEntryOptions;
  guest: boolean;
  entries: readonly InvitationEntryInput[];
  refusals?: ReadonlyMap<string, InvitationEntryRefusalReason>;
  onChange: (entries: readonly InvitationEntryInput[]) => void;
}) {
  const t = copy.invitations.entries;
  const pickerId = React.useId();
  const nameOf = (entry: InvitationEntryInput) =>
    (entry.kind === "team" ? options.teams : options.spaces)?.find(
      (target) => target.id === entry.targetId,
    )?.name ?? "";
  const key = (kind: "team" | "space", id: string) => `${kind}:${id}`;
  const refusalOf = (entry: InvitationEntryInput) =>
    refusals?.get(key(entry.kind, entry.targetId));
  const taken = new Set(
    entries.map((entry) => key(entry.kind, entry.targetId)),
  );
  const choices = [
    // A Guest is not a Team member, so no Team is offered while Guest is selected.
    ...(guest ? [] : (options.teams ?? [])).map((target) => ({
      kind: "team" as const,
      target,
    })),
    ...(options.spaces ?? []).map((target) => ({
      kind: "space" as const,
      target,
    })),
  ].filter((choice) => !taken.has(key(choice.kind, choice.target.id)));
  const rolesFor = (kind: "team" | "space") =>
    kind === "team"
      ? guest
        ? (["member"] as const)
        : (["member", "lead"] as const)
      : guest
        ? (["viewer", "member"] as const)
        : (["viewer", "member", "admin"] as const);
  const roleLabel = (entry: InvitationEntryInput) =>
    entry.kind === "team"
      ? t.teamRoles[entry.role as "member" | "lead"]
      : t.spaceRoles[entry.role as "viewer" | "member" | "admin"];

  return (
    <fieldset className="flex min-w-0 flex-col gap-2 border-0 p-0">
      <legend className="text-label text-foreground">{t.label}</legend>
      <p className="text-metadata text-muted-foreground">{t.hint}</p>
      {options.teams === null ? (
        <p className="text-metadata text-muted-foreground">{t.teamsDenied}</p>
      ) : null}
      {options.spaces === null ? (
        <p className="text-metadata text-muted-foreground">{t.spacesDenied}</p>
      ) : null}
      {guest ? (
        <p className="text-metadata text-muted-foreground">{t.guestNote}</p>
      ) : null}
      {entries.length > 0 ? (
        <ul className="m-0 flex list-none flex-col gap-2 p-0">
          {entries.map((entry) => {
            const name = nameOf(entry);
            return (
              <li
                key={key(entry.kind, entry.targetId)}
                className="flex flex-wrap items-center gap-2 rounded-md border border-border px-3 py-2"
              >
                <span className="min-w-0 flex-1 truncate text-body text-foreground">
                  <span className="text-muted-foreground">
                    {entry.kind === "team" ? t.team : t.space} ·{" "}
                  </span>
                  {name}
                </span>
                <Select
                  value={entry.role}
                  onValueChange={(next) =>
                    onChange(
                      entries.map((item) =>
                        item === entry
                          ? {
                              ...item,
                              role: next as InvitationEntryInput["role"],
                            }
                          : item,
                      ),
                    )
                  }
                >
                  <SelectTrigger
                    aria-label={formatCopy(t.roleLabel, { name })}
                    className="w-36 max-md:h-touch!"
                  >
                    <SelectValue>{roleLabel(entry)}</SelectValue>
                  </SelectTrigger>
                  <SelectContent>
                    {rolesFor(entry.kind).map((option) => (
                      <SelectItem key={option} value={option}>
                        {entry.kind === "team"
                          ? t.teamRoles[option as "member" | "lead"]
                          : t.spaceRoles[
                              option as "viewer" | "member" | "admin"
                            ]}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
                <Button
                  type="button"
                  variant="ghost"
                  size="icon-sm"
                  aria-label={formatCopy(t.remove, { name })}
                  className="max-md:size-touch"
                  onClick={() =>
                    onChange(entries.filter((item) => item !== entry))
                  }
                >
                  <X aria-hidden="true" />
                </Button>
                {refusalOf(entry) ? (
                  <p
                    role="alert"
                    className="m-0 basis-full text-metadata text-destructive"
                  >
                    {formatCopy(
                      {
                        "not-active": t.notActive,
                        "guest-too-privileged": t.guestTooPrivileged,
                        "guest-cannot-join-team": t.guestCannotJoinTeam,
                      }[refusalOf(entry) as InvitationEntryRefusalReason],
                      { name },
                    )}
                  </p>
                ) : null}
              </li>
            );
          })}
        </ul>
      ) : null}
      {choices.length > 0 ? (
        <Select
          value=""
          onValueChange={(value) => {
            const choice = choices.find(
              (item) => key(item.kind, item.target.id) === value,
            );
            if (!choice) return;
            onChange([
              ...entries,
              {
                kind: choice.kind,
                targetId: choice.target.id,
                role: "member",
              },
            ]);
          }}
        >
          <SelectTrigger
            id={pickerId}
            aria-label={t.addLabel}
            className="w-full sm:w-64 max-md:h-touch!"
          >
            <Plus aria-hidden="true" className="size-4" />
            <SelectValue placeholder={t.add} />
          </SelectTrigger>
          <SelectContent>
            {choices.map((choice) => (
              <SelectItem
                key={key(choice.kind, choice.target.id)}
                value={key(choice.kind, choice.target.id)}
              >
                {choice.kind === "team" ? t.team : t.space} ·{" "}
                {choice.target.name}
              </SelectItem>
            ))}
          </SelectContent>
        </Select>
      ) : null}
    </fieldset>
  );
}

/**
 * Each address of a batch invitation with what became of it (`Wsp-Var-Invites-Bulk`): the batch is not
 * all-or-nothing, so some are sent while others are skipped or refused, each for its own reason.
 */
// The rule codes a refused initial entry answers with (a Team or Space that is not active, a Guest naming a Team).
const ENTRY_REFUSAL_CODES = new Set([
  "Workspaces_Invitation_EntryTargetNotActive",
  "Workspaces_Invitation_GuestEntryRoleTooPrivileged",
  "Workspaces_Invitation_InitialEntryInvalid",
]);

function InviteResultsDialog({
  copy,
  results,
  onClose,
}: {
  copy: WorkspaceMembersCopy;
  results: readonly InviteManyOutcome[] | null;
  onClose: () => void;
}) {
  const labels = copy.invitations.results;
  const sent = results?.filter((row) => row.outcome === "sent").length ?? 0;
  const total = results?.length ?? 0;
  const reason = (row: InviteManyOutcome) =>
    row.outcome === "sent"
      ? labels.sent
      : row.outcome === "already-member"
        ? labels.alreadyMember
        : row.outcome === "already-pending"
          ? labels.alreadyPending
          : row.outcome === "invalid"
            ? labels.invalid
            : row.code === "workspace.guest_invites_off"
              ? labels.guestInvitesOff
              : row.code && ENTRY_REFUSAL_CODES.has(row.code)
                ? labels.entryRefused
                : labels.refused;
  return (
    <AlertDialog
      open={results !== null}
      onOpenChange={(open) => {
        if (!open) onClose();
      }}
    >
      <AlertDialogContent>
        <AlertDialogHeader>
          <AlertDialogTitle>{labels.title}</AlertDialogTitle>
          <AlertDialogDescription>
            {formatCopy(labels.summary, { sent, total })}
          </AlertDialogDescription>
        </AlertDialogHeader>
        <ul
          aria-label={labels.title}
          className="flex max-h-72 flex-col gap-2 overflow-y-auto"
        >
          {(results ?? []).map((row) => (
            <li
              key={row.email}
              className="flex items-start justify-between gap-3 text-body"
            >
              <span className="min-w-0 break-all">{row.email}</span>
              <span
                className={cn(
                  "shrink-0 text-metadata",
                  row.outcome === "sent"
                    ? "text-success-text"
                    : "text-danger-text",
                )}
              >
                {reason(row)}
              </span>
            </li>
          ))}
        </ul>
        <AlertDialogFooter>
          <AlertDialogAction onClick={onClose}>{labels.done}</AlertDialogAction>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  );
}

function InviteForm({
  copy,
  inviteSeats,
  inviting,
  inviteError,
  inviteResetKey,
  onInvite,
  onInviteMany,
  entryOptions,
  entryRefusals,
  onCancel,
}: Pick<
  WorkspaceMembersSurfaceProps,
  | "copy"
  | "inviteSeats"
  | "inviting"
  | "inviteError"
  | "inviteResetKey"
  | "onInvite"
  | "onInviteMany"
  | "entryOptions"
  | "entryRefusals"
> & { onCancel: () => void }) {
  const [email, setEmail] = React.useState("");
  const [role, setRole] =
    React.useState<CreateWorkspaceInvitationInput["role"]>("member");
  const [touched, setTouched] = React.useState(false);
  const [entries, setEntries] = React.useState<readonly InvitationEntryInput[]>(
    [],
  );
  const emailId = React.useId();
  const roleId = React.useId();
  const errorId = React.useId();

  React.useEffect(() => {
    setEmail("");
    setTouched(false);
    setEntries([]);
  }, [inviteResetKey]);

  // A Guest is not a Team member (the Team entries are dropped) and never manages (a Space admin entry falls back
  // to the plain member role).
  const entriesFor = (
    chosen: Extract<WorkspaceRole, "member" | "guest">,
    list: readonly InvitationEntryInput[],
  ) =>
    chosen === "guest"
      ? list
          .filter((entry) => entry.kind !== "team")
          .map((entry) =>
            entry.role === "admin"
              ? { ...entry, role: "member" as const }
              : entry,
          )
      : list;
  const initialEntries = entriesFor(role, entries);
  const withEntries = <T extends CreateWorkspaceInvitationInput>(
    input: T,
  ): T => (initialEntries.length > 0 ? { ...input, initialEntries } : input);

  const parsed = parseInviteList(email);
  const many = Boolean(onInviteMany);
  const tooMany = parsed.valid.length > MAX_INVITES_AT_ONCE;
  const unusable =
    parsed.invalid.length > 0 ||
    parsed.valid.length === 0 ||
    tooMany ||
    (!many && parsed.valid.length > 1);
  const invalid = touched && unusable;
  const invalidMessage =
    parsed.valid.length + parsed.invalid.length <= 1 || !many
      ? copy.invitations.emailInvalid
      : tooMany
        ? formatCopy(copy.invitations.tooMany, { max: MAX_INVITES_AT_ONCE })
        : formatCopy(copy.invitations.emailInvalidMany, {
            emails: parsed.invalid.join(", "),
          });
  const message = invalid ? invalidMessage : inviteError;

  return (
    <form
      noValidate
      onSubmit={(event) => {
        event.preventDefault();
        setTouched(true);
        if (unusable || inviting) return;
        if (parsed.valid.length === 1 || !onInviteMany) {
          onInvite(withEntries({ email: parsed.valid[0]!, role }));
          return;
        }
        onInviteMany(
          parsed.valid.map((address) => withEntries({ email: address, role })),
        );
      }}
      className="flex flex-col gap-4"
      aria-label={copy.invitations.formTitle}
    >
      <div className="flex flex-col gap-1">
        <DialogTitle>{copy.invitations.formTitle}</DialogTitle>
        <DialogDescription>
          {copy.invitations.dialogDescription}
        </DialogDescription>
      </div>
      <div className="flex flex-col gap-3">
        <Field data-invalid={message ? true : undefined}>
          <FieldLabel htmlFor={emailId}>
            {copy.invitations.emailLabel}
          </FieldLabel>
          {many ? (
            <Textarea
              id={emailId}
              rows={2}
              value={email}
              placeholder={copy.invitations.emailPlaceholder}
              aria-invalid={message ? true : undefined}
              aria-describedby={message ? errorId : undefined}
              onChange={(event) => setEmail(event.target.value)}
              onBlur={() => email && setTouched(true)}
              className="min-h-10 resize-y max-md:min-h-touch"
            />
          ) : (
            <Input
              id={emailId}
              type="email"
              autoComplete="email"
              value={email}
              placeholder={copy.invitations.emailPlaceholder}
              aria-invalid={message ? true : undefined}
              aria-describedby={message ? errorId : undefined}
              onChange={(event) => setEmail(event.target.value)}
              onBlur={() => email && setTouched(true)}
              className="max-md:h-touch"
            />
          )}
          {message ? (
            <FieldError id={errorId}>{message}</FieldError>
          ) : many ? (
            <p className="text-metadata text-muted-foreground">
              {copy.invitations.emailHint}
            </p>
          ) : null}
        </Field>
        <Field className="sm:w-48">
          <FieldLabel htmlFor={roleId}>{copy.invitations.roleLabel}</FieldLabel>
          <Select
            value={role}
            onValueChange={(value) => {
              const next = value as CreateWorkspaceInvitationInput["role"];
              setRole(next);
              setEntries((list) => entriesFor(next, list));
            }}
          >
            <SelectTrigger id={roleId} className="w-full max-md:h-touch!">
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              {INVITABLE_ROLES.map((option) => (
                <SelectItem key={option} value={option}>
                  {copy.roles[option]}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
        </Field>
        {inviteSeats ? (
          <InviteSeatsNote
            copy={copy.invitations.seats}
            seats={inviteSeats}
            role={role}
            people={parsed.valid.length}
          />
        ) : null}
      </div>
      {entryOptions ? (
        <InvitationEntries
          copy={copy}
          options={entryOptions}
          guest={role === "guest"}
          entries={initialEntries}
          refusals={entryRefusals}
          onChange={setEntries}
        />
      ) : null}
      <div className="flex justify-end gap-2">
        <Button
          type="button"
          variant="outline"
          className="max-md:h-touch"
          onClick={onCancel}
        >
          {copy.invitations.cancel}
        </Button>
        <Button
          type="submit"
          disabled={inviting}
          className="hover:bg-primary/90 max-md:h-touch"
        >
          <Mail aria-hidden="true" />
          {inviting ? copy.invitations.sending : copy.invitations.send}
        </Button>
      </div>
    </form>
  );
}

/**
 * Members and invitations (WX-MEM-001). Roles are edited inline; the last
 * owner is never offered a demotion, suspension or removal (WSP-008).
 * Destructive actions confirm in an `AlertDialog`; the host reports the
 * producer's outcome. Read-only for members who are not admins.
 */
export function WorkspaceMembersSurface(props: WorkspaceMembersSurfaceProps) {
  const {
    copy,
    formatters,
    now,
    workspaceName,
    viewer,
    members,
    invitations,
    tab,
    onTabChange,
  } = props;
  const [filter, setFilter] = React.useState("");
  const [jobTitleFor, setJobTitleFor] = React.useState<string | null>(null);
  const [inviteOpen, setInviteOpen] = React.useState(false);
  // The dialog closes when the host clears the form after a send; a failed or partial send leaves it open.
  const lastResetKey = React.useRef(props.inviteResetKey);
  React.useEffect(() => {
    if (lastResetKey.current === props.inviteResetKey) return;
    lastResetKey.current = props.inviteResetKey;
    setInviteOpen(false);
  }, [props.inviteResetKey]);
  const [confirmation, setConfirmation] = React.useState<Confirmation | null>(
    null,
  );
  const [bulkOpen, setBulkOpen] = React.useState(false);
  const [profileFor, setProfileFor] = React.useState<string | null>(null);
  const [customRequest, setCustomRequest] =
    React.useState<CustomRoleRequest | null>(null);
  const filterId = React.useId();
  const admin = isWorkspaceAdmin(viewer.role);
  const workspace = workspaceName ?? "";

  const memberList = members.status === "ready" ? members.data : [];
  const ownerCount = countOwners(memberList);
  const needle = normalizeSearchText(filter.trim());
  const shownMembers = needle
    ? memberList.filter((member) =>
        normalizeSearchText(member.name).includes(needle),
      )
    : memberList;

  const visibleInvitations =
    invitations?.status === "ready"
      ? invitations.data
          .filter(
            (invitation) => invitationState(invitation, now) !== "accepted",
          )
          .sort((a, b) => b.createdAt.localeCompare(a.createdAt))
      : [];
  const pendingCount = visibleInvitations.filter(
    (invitation) => invitationState(invitation, now) === "pending",
  ).length;
  const activeTab: MembersTab = invitations ? tab : "members";

  const confirm = () => {
    if (!confirmation) return;
    switch (confirmation.type) {
      case "remove":
        props.onRemove(confirmation.member);
        break;
      case "suspend":
        props.onSuspend(confirmation.member);
        break;
      case "demote":
        props.onChangeRole(confirmation.member, confirmation.role);
        break;
      case "revoke":
        props.onRevoke(confirmation.invitation);
        break;
    }
    setConfirmation(null);
  };

  const confirmText = (() => {
    if (!confirmation) return null;
    if (confirmation.type === "revoke") {
      const values = { email: confirmation.invitation.email, workspace };
      return {
        title: formatCopy(copy.confirm.revokeTitle, values),
        description: formatCopy(copy.confirm.revokeDescription, values),
        action: copy.confirm.revokeAction,
      };
    }
    const values = { name: confirmation.member.name, workspace };
    if (confirmation.type === "demote") {
      const demoted = { ...values, role: copy.roles[confirmation.role] };
      return {
        title: formatCopy(copy.confirm.demoteTitle, demoted),
        description: formatCopy(copy.confirm.demoteDescription, demoted),
        action: copy.confirm.demoteAction,
      };
    }
    return confirmation.type === "remove"
      ? {
          title: formatCopy(copy.confirm.removeTitle, values),
          description: formatCopy(copy.confirm.removeDescription, values),
          action: copy.confirm.removeAction,
        }
      : {
          title: formatCopy(copy.confirm.suspendTitle, values),
          description: formatCopy(copy.confirm.suspendDescription, values),
          action: copy.confirm.suspendAction,
        };
  })();

  const membersPanel = (
    <div className="flex flex-col gap-3">
      {!admin && members.status === "ready" ? (
        <p className="flex items-center gap-2 rounded-md bg-info-subtle px-3 py-2 text-metadata text-info-subtle-foreground">
          <Info aria-hidden="true" className="size-4 shrink-0" />
          {viewer.role === "guest" ? copy.guestOwnRowOnly : copy.readOnly}
        </p>
      ) : null}
      {members.status === "loading" ? (
        <RowsSkeleton label={copy.tabs.members} />
      ) : members.status === "error" ? (
        <SectionError
          message={
            members.reason === "forbidden"
              ? copy.error.membersForbidden
              : members.reason === "offline"
                ? copy.error.membersOffline
                : copy.error.members
          }
          retry={copy.error.retry}
          onRetry={
            members.reason === "forbidden" ? undefined : props.onRetryMembers
          }
        />
      ) : (
        <>
          <div className="relative sm:w-72">
            <label htmlFor={filterId} className="sr-only">
              {copy.filter.label}
            </label>
            <Search
              aria-hidden="true"
              className="pointer-events-none absolute top-1/2 left-2.5 size-4 -translate-y-1/2 text-muted-foreground"
            />
            <Input
              id={filterId}
              type="search"
              value={filter}
              placeholder={copy.filter.placeholder}
              onChange={(event) => setFilter(event.target.value)}
              className="h-8 pl-8 max-md:h-touch"
            />
          </div>
          {shownMembers.length === 0 ? (
            <p className="px-1 py-4 text-body text-muted-foreground">
              {formatCopy(copy.filter.noResults, { query: filter.trim() })}
            </p>
          ) : (
            <div className="@container overflow-x-auto rounded-lg border border-border bg-surface-panel">
              <table
                role="table"
                className="w-full border-collapse text-left max-sm:block"
              >
                <thead role="rowgroup" className="max-sm:sr-only">
                  <tr role="row" className="border-b border-border">
                    <th
                      role="columnheader"
                      scope="col"
                      className="h-9 px-4 text-metadata font-medium text-muted-foreground"
                    >
                      {copy.columns.member}
                    </th>
                    <th
                      role="columnheader"
                      scope="col"
                      className="h-9 px-2 text-metadata font-medium text-muted-foreground"
                    >
                      {copy.columns.role}
                    </th>
                    <th
                      role="columnheader"
                      scope="col"
                      className="hidden h-9 px-2 text-metadata font-medium text-muted-foreground @2xl:table-cell"
                    >
                      {copy.columns.joined}
                    </th>
                    <th
                      role="columnheader"
                      scope="col"
                      className="hidden h-9 px-2 text-metadata font-medium text-muted-foreground sm:table-cell"
                    >
                      {copy.columns.status}
                    </th>
                    <th role="columnheader" scope="col" className="h-9 px-2">
                      <span className="sr-only">{copy.columns.actions}</span>
                    </th>
                  </tr>
                </thead>
                <tbody role="rowgroup" className="max-sm:block">
                  {shownMembers.map((member) => (
                    <MemberRow
                      key={member.userId}
                      member={member}
                      copy={copy}
                      formatters={formatters}
                      viewer={viewer}
                      ownerCount={ownerCount}
                      pending={props.pendingMemberIds.has(member.userId)}
                      onChangeRole={props.onChangeRole}
                      onActivate={props.onActivate}
                      onEditJobTitle={
                        admin && props.onSaveJobTitle
                          ? (target) => setJobTitleFor(target.userId)
                          : null
                      }
                      onConfirm={setConfirmation}
                      customRoles={props.customRoles ?? null}
                      onCustomRole={setCustomRequest}
                      onOpenProfile={
                        props.customRoles
                          ? (target) => setProfileFor(target.userId)
                          : null
                      }
                      onExplain={props.onExplain ?? null}
                    />
                  ))}
                </tbody>
              </table>
            </div>
          )}
          {memberList.length <= 1 && !needle && viewer.role !== "guest" ? (
            <p className="px-1 text-body text-muted-foreground">
              {admin ? copy.onlyYouAdmin : copy.onlyYou}
            </p>
          ) : null}
        </>
      )}
    </div>
  );

  const invitationsPanel = invitations ? (
    <div className="flex flex-col gap-6">
      <section
        aria-labelledby="pending-invitations"
        className="flex flex-col gap-3"
      >
        <h2
          id="pending-invitations"
          className="text-subheading text-foreground"
        >
          {copy.invitations.pendingTitle}
        </h2>
        {invitations.status === "loading" ? (
          <RowsSkeleton label={copy.invitations.pendingTitle} rows={3} />
        ) : invitations.status === "error" ? (
          <SectionError
            message={copy.error.invitations}
            retry={copy.error.retry}
            onRetry={props.onRetryInvitations}
          />
        ) : visibleInvitations.length === 0 ? (
          <p className="text-body text-muted-foreground">
            {copy.invitations.empty}
          </p>
        ) : (
          <div className="overflow-x-auto rounded-lg border border-border bg-surface-panel">
            <table
              role="table"
              className="w-full border-collapse text-left max-md:block"
            >
              <thead role="rowgroup" className="max-md:sr-only">
                <tr role="row" className="border-b border-border">
                  <th
                    role="columnheader"
                    scope="col"
                    className="h-9 px-4 text-metadata font-medium text-muted-foreground"
                  >
                    {copy.invitations.columns.email}
                  </th>
                  <th
                    role="columnheader"
                    scope="col"
                    className="h-9 px-2 text-metadata font-medium text-muted-foreground"
                  >
                    {copy.invitations.columns.role}
                  </th>
                  <th
                    role="columnheader"
                    scope="col"
                    className="hidden h-9 px-2 text-metadata font-medium text-muted-foreground sm:table-cell"
                  >
                    {copy.invitations.columns.sent}
                  </th>
                  <th
                    role="columnheader"
                    scope="col"
                    className="hidden h-9 px-2 text-metadata font-medium text-muted-foreground sm:table-cell"
                  >
                    {copy.invitations.columns.expires}
                  </th>
                  <th role="columnheader" scope="col" className="h-9 px-2">
                    <span className="sr-only">
                      {copy.invitations.columns.actions}
                    </span>
                  </th>
                </tr>
              </thead>
              <tbody role="rowgroup" className="max-md:block">
                {visibleInvitations.map((invitation) => {
                  const expired =
                    invitationState(invitation, now) === "expired";
                  const pending = props.pendingInvitationIds.has(invitation.id);
                  return (
                    <tr
                      key={invitation.id}
                      role="row"
                      className={cn(
                        "border-t border-border first:border-t-0 hover:bg-state-hover max-md:grid max-md:grid-cols-[minmax(0,1fr)_auto] max-md:items-center max-md:gap-x-2 max-md:px-4 max-md:py-2",
                        expired && "text-muted-foreground",
                      )}
                    >
                      <td
                        role="cell"
                        className="w-full min-w-36 max-w-0 px-4 py-2.5 align-middle max-md:col-span-2 max-md:min-w-0 max-md:max-w-none max-md:px-0 max-md:pt-1 max-md:pb-0"
                      >
                        <span className="block break-all text-label">
                          {invitation.email}
                        </span>
                        <span className="block truncate text-metadata tabular-nums text-muted-foreground sm:hidden">
                          {expired
                            ? copy.invitations.expired
                            : formatters.relativeTime(
                                invitation.expiresAt,
                                now,
                              )}
                        </span>
                      </td>
                      <td
                        role="cell"
                        className="px-2 py-2.5 align-middle whitespace-nowrap text-body max-md:px-0 max-md:py-1"
                      >
                        {props.onChangeInvitationRole &&
                        !expired &&
                        !invitation.isAccepted &&
                        (invitation.role === "member" ||
                          invitation.role === "guest") ? (
                          <Select
                            value={invitation.role}
                            disabled={pending}
                            onValueChange={(value) =>
                              props.onChangeInvitationRole?.(
                                invitation,
                                value as CreateWorkspaceInvitationInput["role"],
                              )
                            }
                          >
                            <SelectTrigger
                              size="sm"
                              className="w-36 max-md:h-touch! max-md:w-28"
                              aria-label={formatCopy(
                                copy.invitations.roleOfInvitation,
                                { email: invitation.email },
                              )}
                            >
                              <SelectValue />
                            </SelectTrigger>
                            <SelectContent>
                              {INVITABLE_ROLES.map((option) => (
                                <SelectItem key={option} value={option}>
                                  {copy.roles[option]}
                                </SelectItem>
                              ))}
                            </SelectContent>
                          </Select>
                        ) : (
                          copy.roles[invitation.role]
                        )}
                      </td>
                      <td
                        role="cell"
                        className="hidden px-2 py-2.5 align-middle whitespace-nowrap text-metadata tabular-nums text-muted-foreground sm:table-cell"
                      >
                        {formatters.date(invitation.createdAt, DATE_FORMAT)}
                      </td>
                      <td
                        role="cell"
                        className="hidden px-2 py-2.5 align-middle whitespace-nowrap text-metadata tabular-nums sm:table-cell"
                      >
                        {expired ? (
                          <Badge variant="outline">
                            {copy.invitations.expired}
                          </Badge>
                        ) : (
                          <span className="text-muted-foreground">
                            {formatters.relativeTime(invitation.expiresAt, now)}
                          </span>
                        )}
                      </td>
                      <td
                        role="cell"
                        className="w-24 px-2 py-2.5 text-right align-middle whitespace-nowrap max-md:w-auto max-md:px-0 max-md:py-1"
                      >
                        {props.onResend && !invitation.isAccepted ? (
                          <Button
                            variant="ghost"
                            size="icon-sm"
                            disabled={pending}
                            aria-label={formatCopy(
                              pending
                                ? copy.invitations.resending
                                : copy.invitations.resend,
                              { email: invitation.email },
                            )}
                            onClick={() => props.onResend?.(invitation)}
                            className="text-muted-foreground hover:bg-state-hover hover:text-foreground focus-visible:ring-focus-ring max-md:size-touch"
                          >
                            <RotateCw aria-hidden="true" />
                          </Button>
                        ) : null}
                        <Button
                          variant="ghost"
                          size="icon-sm"
                          disabled={pending}
                          aria-label={formatCopy(
                            pending
                              ? copy.invitations.revoking
                              : copy.invitations.revoke,
                            { email: invitation.email },
                          )}
                          onClick={() =>
                            setConfirmation({ type: "revoke", invitation })
                          }
                          className="text-muted-foreground hover:bg-danger-subtle hover:text-danger-text focus-visible:ring-focus-ring max-md:size-touch"
                        >
                          {pending ? (
                            <Spinner aria-hidden="true" />
                          ) : (
                            <Trash2 aria-hidden="true" />
                          )}
                        </Button>
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </section>
    </div>
  ) : null;

  return (
    <div className="flex w-full max-w-5xl flex-col gap-6">
      <header className="flex flex-col gap-4 sm:flex-row sm:items-end sm:justify-between">
        <div className="flex min-w-0 flex-col gap-1">
          <h1 className="text-page-title text-foreground">{copy.title}</h1>
          <p className="text-body text-muted-foreground">
            {workspaceName
              ? formatCopy(copy.description, { workspace: workspaceName })
              : copy.descriptionLoading}
          </p>
        </div>
        <div className="flex flex-wrap gap-2">
          {props.customRoles &&
          !props.customRoles.frozen &&
          props.customRoles.choices.length > 0 &&
          members.status === "ready" ? (
            <Button
              size="sm"
              variant="outline"
              onClick={() => setBulkOpen(true)}
              className="max-md:h-touch"
            >
              {copy.customRoles.bulk.open}
            </Button>
          ) : null}
          {invitations ? (
            <Button
              size="sm"
              onClick={() => setInviteOpen(true)}
              className="hover:bg-primary/90 max-md:h-touch"
            >
              <UserPlus aria-hidden="true" />
              {copy.invite}
            </Button>
          ) : null}
        </div>
      </header>

      {invitations ? (
        <Tabs
          value={activeTab}
          onValueChange={(value) => onTabChange(value as MembersTab)}
        >
          <TabsList aria-label={copy.tabs.label} className="max-md:h-auto!">
            <TabsTrigger
              value="members"
              onClick={() => onTabChange("members")}
              className="max-md:h-touch!"
            >
              {copy.tabs.members}
              {members.status === "ready" ? (
                <span className="tabular-nums text-muted-foreground">
                  {memberList.length}
                </span>
              ) : null}
            </TabsTrigger>
            <TabsTrigger
              value="invitations"
              onClick={() => onTabChange("invitations")}
              className="max-md:h-touch!"
            >
              {copy.tabs.invitations}
              {invitations.status === "ready" && pendingCount > 0 ? (
                <span className="tabular-nums text-muted-foreground">
                  {pendingCount}
                </span>
              ) : null}
            </TabsTrigger>
          </TabsList>
          <TabsContent value="members" className="mt-4 min-w-0">
            {membersPanel}
          </TabsContent>
          <TabsContent value="invitations" className="mt-4 min-w-0">
            {invitationsPanel}
          </TabsContent>
        </Tabs>
      ) : (
        membersPanel
      )}

      {invitations ? (
        // One invite dialog for both tabs: the header button opens it from either one.
        <Dialog open={inviteOpen} onOpenChange={setInviteOpen}>
          <DialogContent className="max-h-[90dvh] overflow-y-auto sm:max-w-xl">
            <InviteForm
              copy={copy}
              inviteSeats={props.inviteSeats}
              inviting={props.inviting}
              inviteError={props.inviteError}
              inviteResetKey={props.inviteResetKey}
              onInvite={props.onInvite}
              onInviteMany={props.onInviteMany}
              entryOptions={props.entryOptions}
              entryRefusals={props.entryRefusals}
              onCancel={() => setInviteOpen(false)}
            />
          </DialogContent>
        </Dialog>
      ) : null}

      <InviteResultsDialog
        copy={copy}
        results={props.inviteResults ?? null}
        onClose={props.onDismissInviteResults ?? (() => undefined)}
      />

      {props.customRoles ? (
        <MemberRoleProfile
          copy={copy}
          member={memberList.find((m) => m.userId === profileFor) ?? null}
          roles={props.customRoles}
          workspaceName={workspace}
          assignableRoles={(() => {
            const target = memberList.find((m) => m.userId === profileFor);
            return target
              ? memberCapabilities(target, viewer, ownerCount).assignableRoles
              : [];
          })()}
          onChoose={(target, value) =>
            chooseRole(value, {
              member: target,
              held: props.customRoles?.held.get(target.userId) ?? null,
              customRoles: props.customRoles ?? null,
              onCustomRole: setCustomRequest,
              onConfirm: setConfirmation,
              onChangeRole: props.onChangeRole,
            })
          }
          onTakeOff={(target) =>
            setCustomRequest({
              member: target,
              target: { kind: "builtin", role: target.role },
              from: props.customRoles?.held.get(target.userId) ?? null,
            })
          }
          onClose={() => setProfileFor(null)}
        />
      ) : null}

      {props.customRoles && bulkOpen ? (
        <CustomRoleBulkDialog
          copy={copy}
          roles={props.customRoles}
          members={memberList}
          workspaceName={workspace}
          onClose={() => setBulkOpen(false)}
        />
      ) : null}

      {props.customRoles ? (
        <CustomRoleChangeDialog
          copy={copy}
          roles={props.customRoles}
          request={customRequest}
          workspaceName={workspace}
          managers={props.customRoles.billingManagers ?? []}
          onClose={() => setCustomRequest(null)}
        />
      ) : null}

      {props.onSaveJobTitle ? (
        <EditJobTitleDialog
          copy={copy}
          // The live row, so a reload after a stale version brings the newer version in.
          member={
            memberList.find((member) => member.userId === jobTitleFor) ?? null
          }
          onSave={props.onSaveJobTitle}
          onReload={props.onRetryMembers}
          onClose={() => setJobTitleFor(null)}
        />
      ) : null}

      <AlertDialog
        open={confirmation !== null}
        onOpenChange={(open) => {
          if (!open) setConfirmation(null);
        }}
      >
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>{confirmText?.title}</AlertDialogTitle>
            <AlertDialogDescription>
              {confirmText?.description}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel className="max-md:h-touch">
              {copy.confirm.cancel}
            </AlertDialogCancel>
            <AlertDialogAction
              variant="destructive"
              onClick={confirm}
              className="max-md:h-touch"
            >
              {confirmText?.action}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </div>
  );
}
