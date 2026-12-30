import { Lock, ShieldCheck, Users } from "lucide-react";
import {
  Badge,
  Button,
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  Sheet,
  SheetContent,
  SheetDescription,
  SheetTitle,
} from "@notrelix/ui-web";

import { identityToneFor } from "../../core/model/navigation";
import type {
  WorkspaceMember,
  WorkspaceRole,
} from "../../core/types/workspace";
import { IdentityMark } from "../shell/shell-link";
import { formatCopy } from "../shell/shell-models";
import {
  CustomRoleOptions,
  customRoleValue,
  type MemberCustomRoles,
} from "./member-custom-role";
import type { WorkspaceMembersCopy } from "./workspace-members.copy";

function RoleBlock({
  icon,
  eyebrow,
  name,
  tag,
  chips,
  body,
}: {
  icon: React.ReactNode;
  eyebrow: string;
  name: string;
  tag: React.ReactNode;
  chips?: readonly string[];
  body: string;
}) {
  return (
    <div className="flex gap-3 p-3.5">
      <span className="flex size-8 shrink-0 items-center justify-center rounded-md bg-muted text-muted-foreground">
        {icon}
      </span>
      <span className="flex min-w-0 flex-col gap-1">
        <span className="text-metadata text-muted-foreground">{eyebrow}</span>
        <span className="flex flex-wrap items-center gap-1.5">
          <span className="text-label font-semibold text-foreground">
            {name}
          </span>
          {tag}
          {(chips ?? []).map((chip) => (
            <Badge
              key={chip}
              variant="outline"
              className={
                chip.startsWith("+")
                  ? "border-success-subtle bg-success-subtle text-success-text"
                  : "border-danger-subtle bg-danger-subtle text-danger-text"
              }
            >
              {chip}
            </Badge>
          ))}
        </span>
        <span className="text-metadata text-muted-foreground">{body}</span>
      </span>
    </div>
  );
}

/**
 * One member's roles in this workspace: the built-in role and the custom one replacing it, as two
 * blocks told apart by label and icon, not colour alone; with the change and take-off actions.
 */
export function MemberRoleProfile({
  copy,
  member,
  roles,
  workspaceName,
  assignableRoles,
  onChoose,
  onTakeOff,
  onClose,
}: {
  copy: WorkspaceMembersCopy;
  member: WorkspaceMember | null;
  roles: MemberCustomRoles;
  workspaceName: string;
  /** Built-in roles the viewer may give this member; empty hides the change action. */
  assignableRoles: readonly WorkspaceRole[];
  onChoose: (member: WorkspaceMember, value: string) => void;
  onTakeOff: (member: WorkspaceMember) => void;
  onClose: () => void;
}) {
  const p = copy.customRoles.profile;
  const held = member ? (roles.held.get(member.userId) ?? null) : null;
  const builtInBody =
    member?.role === "owner"
      ? p.builtInOwner
      : member?.role === "guest"
        ? p.builtInGuest
        : p.builtInMember;
  // An Owner's built-in role never changes; they can still be given billing through a role.
  const owner = member?.role === "owner";
  const offered =
    owner && roles
      ? { ...roles, choices: roles.choices.filter((c) => c.billing) }
      : roles;
  const canChange = owner
    ? held !== null || (offered?.choices.length ?? 0) > 0
    : assignableRoles.length > 0;
  const rolesIn = formatCopy(p.rolesIn, { workspace: workspaceName });

  return (
    <Sheet open={member !== null} onOpenChange={(open) => !open && onClose()}>
      <SheetContent
        side="right"
        className="w-[560px] max-w-full gap-0 p-0 data-[side=right]:w-[560px] data-[side=right]:sm:max-w-[560px]"
      >
        {member ? (
          <>
            <div className="flex items-center gap-3 border-b border-border px-5 pt-4 pr-12 pb-3.5">
              <IdentityMark
                name={member.name}
                tone={identityToneFor(member.userId)}
                shape="round"
                imageUrl={member.avatarUrl}
              />
              <span className="flex min-w-0 flex-col">
                <SheetTitle className="m-0 truncate text-section-heading text-foreground">
                  {member.name}
                </SheetTitle>
                <SheetDescription className="m-0 truncate text-metadata text-muted-foreground">
                  {member.jobTitle ?? copy.roles[member.role]}
                </SheetDescription>
              </span>
            </div>
            <div className="flex min-h-0 flex-1 flex-col gap-4 overflow-auto px-5 py-4">
              <section aria-label={rolesIn} className="flex flex-col gap-2">
                <h3 className="text-label text-foreground">{rolesIn}</h3>
                <div className="divide-y divide-border rounded-lg border border-border">
                  <RoleBlock
                    icon={<Users aria-hidden="true" className="size-4" />}
                    eyebrow={p.builtInEyebrow}
                    name={copy.roles[member.role]}
                    tag={
                      <Badge variant="secondary" className="gap-1">
                        <Lock aria-hidden="true" className="size-3" />
                        {p.builtInTag}
                      </Badge>
                    }
                    body={builtInBody}
                  />
                  {owner && !held ? null : held ? (
                    <RoleBlock
                      icon={
                        <ShieldCheck aria-hidden="true" className="size-4" />
                      }
                      eyebrow={p.customEyebrow}
                      name={held.name}
                      tag={
                        <Badge
                          variant="outline"
                          className="gap-1 border-info-subtle bg-info-subtle text-info-text"
                        >
                          <ShieldCheck aria-hidden="true" className="size-3" />
                          {p.customTag}
                        </Badge>
                      }
                      chips={held.diff.split(" ").filter(Boolean)}
                      body={
                        owner
                          ? p.ownerBilling
                          : formatCopy(p.customBody, {
                              base: copy.roles[held.base],
                            })
                      }
                    />
                  ) : (
                    <RoleBlock
                      icon={
                        <ShieldCheck aria-hidden="true" className="size-4" />
                      }
                      eyebrow={p.noneEyebrow}
                      name={p.none}
                      tag={null}
                      body={p.noneBody}
                    />
                  )}
                </div>
              </section>
              {canChange ? (
                <div className="flex flex-wrap items-center gap-2">
                  <Select
                    value={held ? customRoleValue(held.id) : member.role}
                    onValueChange={(value) => onChoose(member, value)}
                  >
                    <SelectTrigger
                      size="sm"
                      aria-label={p.change}
                      className="w-auto gap-1.5"
                    >
                      {p.change}
                    </SelectTrigger>
                    <SelectContent>
                      {(owner ? [] : assignableRoles).map((role) => (
                        <SelectItem
                          key={role}
                          value={role}
                          description={copy.roleHelp[role]}
                        >
                          {copy.roles[role]}
                        </SelectItem>
                      ))}
                      <CustomRoleOptions copy={copy} roles={offered} />
                    </SelectContent>
                  </Select>
                  {held ? (
                    <Button
                      variant="ghost"
                      size="sm"
                      className="text-danger-text hover:text-danger-text"
                      onClick={() => onTakeOff(member)}
                    >
                      {copy.customRoles.removeAction}
                    </Button>
                  ) : null}
                </div>
              ) : null}
              <p className="text-metadata text-muted-foreground">{p.note}</p>
            </div>
          </>
        ) : null}
      </SheetContent>
    </Sheet>
  );
}
