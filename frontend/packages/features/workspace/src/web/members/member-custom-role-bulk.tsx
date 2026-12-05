import * as React from "react";
import { ArrowRight, Search } from "lucide-react";
import {
  Badge,
  Button,
  Checkbox,
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
  Input,
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
  Spinner,
  cn,
} from "@notrelix/ui-web";

import {
  identityToneFor,
  normalizeSearchText,
} from "../../core/model/navigation";
import type { WorkspaceMember } from "../../core/types/workspace";
import { IdentityMark } from "../shell/shell-link";
import { formatCopy, pluralCopy } from "../shell/shell-models";
import {
  seatsLeft,
  takesSeat,
  type CustomRoleChoice,
  type CustomRoleFailure,
  type MemberCustomRoles,
} from "./member-custom-role";
import type { WorkspaceMembersCopy } from "./workspace-members.copy";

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

function demoted(member: WorkspaceMember, role: CustomRoleChoice): boolean {
  return member.role === "admin" && role.base !== "admin";
}

function Person({ member }: { member: WorkspaceMember }) {
  return (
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
  );
}

function GainLoss({
  copy,
  gained,
  lost,
}: {
  copy: WorkspaceMembersCopy;
  gained: readonly string[];
  lost: readonly string[];
}) {
  const c = copy.customRoles;
  if (gained.length === 0 && lost.length === 0)
    return <p className="text-metadata text-muted-foreground">{c.noChange}</p>;
  return (
    <>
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
    </>
  );
}

type Step = "pick" | "confirm" | "results";

/**
 * Gives one custom role to several people: choose them, review what each gains and loses, then see each
 * person's outcome. Every person is written on their own, so one refusal never undoes the others. The
 * host mounts it only while open, so each opening starts from the first step.
 */
export function CustomRoleBulkDialog({
  copy,
  roles,
  members,
  workspaceName,
  onClose,
}: {
  copy: WorkspaceMembersCopy;
  roles: MemberCustomRoles;
  members: readonly WorkspaceMember[];
  workspaceName: string;
  onClose: () => void;
}) {
  const b = copy.customRoles.bulk;
  const [step, setStep] = React.useState<Step>("pick");
  const [roleId, setRoleId] = React.useState<string>(
    roles.choices[0]?.id ?? "",
  );
  const [query, setQuery] = React.useState("");
  const [chosen, setChosen] = React.useState<readonly string[]>([]);
  const [seatTicks, setSeatTicks] = React.useState<ReadonlySet<string>>(
    () => new Set(),
  );
  const [working, setWorking] = React.useState(false);
  // The people and role given, kept as they were when sent: the role list refreshes underneath.
  const [outcome, setOutcome] = React.useState<{
    role: CustomRoleChoice;
    people: readonly WorkspaceMember[];
    results: ReadonlyMap<string, CustomRoleFailure | null>;
  } | null>(null);
  const searchId = React.useId();

  const role = roles.choices.find((c) => c.id === roleId) ?? null;
  const close = () => {
    if (!working) onClose();
  };

  if (step === "results" && outcome)
    return (
      <Dialog open onOpenChange={(next) => !next && close()}>
        <DialogContent className="flex max-h-[90vh] flex-col gap-4 sm:max-w-xl">
          <BulkResults copy={copy} {...outcome} onClose={onClose} />
        </DialogContent>
      </Dialog>
    );
  if (!role) return null;

  const values = { role: role.name, workspace: workspaceName };
  const blockedReason = (member: WorkspaceMember): string | null =>
    member.role === "owner"
      ? b.ownerKeeps
      : roles.held.get(member.userId)?.id === role.id
        ? b.alreadyHeld
        : null;
  const needle = normalizeSearchText(query.trim());
  const listed = needle
    ? members.filter((m) => normalizeSearchText(m.name).includes(needle))
    : members;
  const picked = members.filter(
    (m) => chosen.includes(m.userId) && blockedReason(m) === null,
  );
  const unticked = picked.filter(
    (m) => takesSeat(m, role) && !seatTicks.has(m.userId),
  );
  const seatsNeeded = picked.filter((m) => takesSeat(m, role)).length;
  const left = roles.seats ? seatsLeft(roles.seats) : null;
  const short = left !== null && left < seatsNeeded;
  const seatStatus = (name: string) =>
    !roles.seats
      ? b.guestSeatBody
      : left === null
        ? formatCopy(copy.customRoles.seat.unlimited, { name })
        : short
          ? formatCopy(copy.customRoles.seat.full, {
              used: roles.seats.used,
              limit: roles.seats.limit ?? 0,
            })
          : formatCopy(copy.customRoles.seat.checked, {
              left,
              after: left - seatsNeeded,
              name,
              workspace: workspaceName,
            });
  const currentLabel = (member: WorkspaceMember) =>
    roles.held.get(member.userId)?.name ?? copy.roles[member.role];

  const toggle = (userId: string) =>
    setChosen((list) =>
      list.includes(userId)
        ? list.filter((id) => id !== userId)
        : [...list, userId],
    );
  const toggleTick = (userId: string) =>
    setSeatTicks((ticks) => {
      const next = new Set(ticks);
      if (next.has(userId)) next.delete(userId);
      else next.add(userId);
      return next;
    });

  const give = async () => {
    setWorking(true);
    const results = await roles.assignMany(picked, role);
    setWorking(false);
    setOutcome({ role, people: picked, results });
    setStep("results");
  };

  const roleDescription = formatCopy(copy.customRoles.based, {
    base: copy.roles[role.base],
    here: pluralCopy(
      { one: copy.customRoles.here_one, other: copy.customRoles.here_other },
      role.here,
    ),
  });

  return (
    <Dialog open onOpenChange={(next) => !next && close()}>
      <DialogContent className="flex max-h-[90vh] flex-col gap-4 sm:max-w-xl">
        {step === "pick" ? (
          <>
            <DialogHeader>
              <DialogTitle>{formatCopy(b.title, values)}</DialogTitle>
              <DialogDescription>{roleDescription}</DialogDescription>
            </DialogHeader>
            <div className="flex flex-col gap-1.5">
              <span className="text-label text-foreground">{b.roleLabel}</span>
              <Select
                value={roleId}
                onValueChange={(value) => {
                  setRoleId(value);
                  setSeatTicks(new Set());
                }}
              >
                <SelectTrigger aria-label={b.roleLabel} className="w-full">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {roles.choices.map((choice) => (
                    <SelectItem key={choice.id} value={choice.id}>
                      {choice.name}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>
            <div className="flex min-h-0 flex-col gap-2">
              <span className="text-label text-foreground">{b.pickPeople}</span>
              <div className="relative">
                <label htmlFor={searchId} className="sr-only">
                  {b.search}
                </label>
                <Search
                  aria-hidden="true"
                  className="pointer-events-none absolute top-1/2 left-2.5 size-4 -translate-y-1/2 text-muted-foreground"
                />
                <Input
                  id={searchId}
                  type="search"
                  value={query}
                  placeholder={b.search}
                  onChange={(event) => setQuery(event.target.value)}
                  className="h-8 pl-8 max-md:h-touch"
                />
              </div>
              <p className="text-metadata text-muted-foreground">{b.note}</p>
              <ul
                aria-label={b.pickPeople}
                className="flex max-h-72 flex-col overflow-y-auto rounded-md border border-border"
              >
                {listed.map((member) => {
                  const reason = blockedReason(member);
                  return (
                    <li
                      key={member.userId}
                      className="border-t border-border first:border-t-0"
                    >
                      <label
                        className={cn(
                          "flex items-center gap-3 px-3 py-2",
                          reason
                            ? "cursor-not-allowed opacity-60"
                            : "cursor-pointer hover:bg-state-hover",
                        )}
                      >
                        <Checkbox
                          checked={!reason && chosen.includes(member.userId)}
                          disabled={reason !== null}
                          onCheckedChange={() => toggle(member.userId)}
                          aria-label={member.name}
                        />
                        <span className="min-w-0 flex-1">
                          <Person member={member} />
                          {reason ? (
                            <span className="block text-metadata text-muted-foreground">
                              {reason}
                            </span>
                          ) : null}
                        </span>
                        <span className="shrink-0 text-metadata text-muted-foreground">
                          {currentLabel(member)}
                        </span>
                      </label>
                    </li>
                  );
                })}
              </ul>
            </div>
            <DialogFooter className="items-center gap-2 sm:justify-between">
              <span className="text-metadata text-muted-foreground">
                {pluralCopy(
                  { one: b.selected_one, other: b.selected_other },
                  picked.length,
                )}
              </span>
              <span className="flex gap-2">
                <Button variant="outline" onClick={onClose}>
                  {copy.customRoles.cancel}
                </Button>
                <Button
                  disabled={picked.length === 0}
                  onClick={() => setStep("confirm")}
                >
                  {b.review}
                </Button>
              </span>
            </DialogFooter>
          </>
        ) : (
          <>
            <DialogHeader>
              <DialogTitle>
                {pluralCopy(
                  { one: b.confirmTitle_one, other: b.confirmTitle_other },
                  picked.length,
                  values,
                )}
              </DialogTitle>
              <DialogDescription>{b.confirmBody}</DialogDescription>
            </DialogHeader>
            <h3 className="text-label text-foreground">{b.confirmHeading}</h3>
            <ul className="flex min-h-0 flex-col gap-2 overflow-y-auto">
              {picked.map((member) => {
                const { gained, lost } = roles.describe(member, {
                  kind: "custom",
                  role,
                });
                const seat = takesSeat(member, role);
                const down = demoted(member, role);
                return (
                  <li
                    key={member.userId}
                    aria-label={member.name}
                    className="flex flex-col gap-2 rounded-md border border-border p-3"
                  >
                    <span className="flex flex-wrap items-center justify-between gap-2">
                      <Person member={member} />
                      <span className="flex items-center gap-1.5 text-metadata text-muted-foreground">
                        {currentLabel(member)}
                        <ArrowRight aria-hidden="true" className="size-3.5" />
                        <span className="sr-only">→</span>
                        <span className="text-foreground">{role.name}</span>
                      </span>
                    </span>
                    {down || seat ? (
                      <span className="flex flex-wrap gap-1.5">
                        {down ? (
                          <Badge
                            variant="outline"
                            className="border-warning-subtle bg-warning-subtle text-warning-text"
                          >
                            {b.demoted}
                          </Badge>
                        ) : null}
                        {seat ? (
                          <Badge
                            variant="outline"
                            className="border-warning-subtle bg-warning-subtle text-warning-text"
                          >
                            {b.guestSeat}
                          </Badge>
                        ) : null}
                      </span>
                    ) : null}
                    <GainLoss copy={copy} gained={gained} lost={lost} />
                    {seat ? (
                      <div
                        className={cn(
                          "flex flex-col gap-2 rounded-md p-2",
                          short ? "bg-danger-subtle" : "bg-warning-subtle",
                        )}
                      >
                        <p
                          className={cn(
                            "text-metadata",
                            short ? "text-danger-text" : "text-foreground",
                          )}
                        >
                          {seatStatus(member.name)}
                        </p>
                        <label className="flex cursor-pointer items-start gap-2 text-metadata text-foreground">
                          <Checkbox
                            className="mt-0.5"
                            checked={seatTicks.has(member.userId)}
                            onCheckedChange={() => toggleTick(member.userId)}
                          />
                          {formatCopy(b.guestConfirm, {
                            name: member.name,
                            workspace: workspaceName,
                          })}
                        </label>
                      </div>
                    ) : null}
                  </li>
                );
              })}
            </ul>
            <DialogFooter className="items-center gap-2 sm:justify-between">
              <span className="text-metadata text-muted-foreground">
                {unticked.length > 0
                  ? formatCopy(b.tickFirst, {
                      names: unticked.map((m) => m.name).join(", "),
                    })
                  : null}
              </span>
              <span className="flex gap-2">
                <Button
                  variant="outline"
                  disabled={working}
                  onClick={() => setStep("pick")}
                >
                  {b.back}
                </Button>
                <Button
                  disabled={working || short || unticked.length > 0}
                  onClick={() => void give()}
                >
                  {working ? <Spinner aria-hidden="true" /> : null}
                  {working
                    ? copy.customRoles.working
                    : pluralCopy(
                        { one: b.give_one, other: b.give_other },
                        picked.length,
                      )}
                </Button>
              </span>
            </DialogFooter>
          </>
        )}
      </DialogContent>
    </Dialog>
  );
}

function BulkResults({
  copy,
  role,
  people,
  results,
  onClose,
}: {
  copy: WorkspaceMembersCopy;
  role: CustomRoleChoice;
  people: readonly WorkspaceMember[];
  results: ReadonlyMap<string, CustomRoleFailure | null>;
  onClose: () => void;
}) {
  const b = copy.customRoles.bulk;
  const done = people.filter(
    (m) => (results.get(m.userId) ?? null) === null,
  ).length;
  const failed = people.length - done;
  return (
    <>
      <DialogHeader>
        <DialogTitle>
          {formatCopy(b.resultsTitle, { role: role.name })}
        </DialogTitle>
        <DialogDescription>
          {formatCopy(b.resultsSummary, { done, failed })}
        </DialogDescription>
      </DialogHeader>
      <p className="text-body text-muted-foreground">
        {formatCopy(b.resultsBody, { done, total: people.length })}
      </p>
      <ul className="flex min-h-0 flex-col gap-2 overflow-y-auto">
        {people.map((member) => {
          const failure = results.get(member.userId) ?? null;
          const message = failure
            ? formatCopy(b.notDone, { reason: b.reasons[failure] })
            : demoted(member, role)
              ? formatCopy(b.doneDemoted, { base: copy.roles[role.base] })
              : b.done;
          return (
            <li
              key={member.userId}
              aria-label={member.name}
              className="flex items-start justify-between gap-3 rounded-md border border-border p-3"
            >
              <span className="flex min-w-0 flex-col gap-1">
                <Person member={member} />
                <span className="text-metadata text-muted-foreground">
                  {message}
                </span>
              </span>
              <Badge
                variant="outline"
                className={cn(
                  "shrink-0",
                  failure
                    ? "border-danger-subtle bg-danger-subtle text-danger-text"
                    : "border-success-subtle bg-success-subtle text-success-text",
                )}
              >
                {failure ? b.failedBadge : b.doneBadge}
              </Badge>
            </li>
          );
        })}
      </ul>
      <DialogFooter>
        <Button onClick={onClose}>{b.close}</Button>
      </DialogFooter>
    </>
  );
}
