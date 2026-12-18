import * as React from "react";
import { useAccountId } from "@notrelix/query";
import {
  keepPreviousData,
  useInfiniteQuery,
  useQuery,
} from "@tanstack/react-query";
import { cn } from "@notrelix/ui-web";

import {
  ASSIGNABLE_ROLES,
  invitationLink,
  type AccountInvitation,
  type AccountMember,
  type InviteResult,
  type MemberAction,
} from "../../core/administration";
import type { AccountRoleName } from "../../core/types/account";
import { accountQueryKeys } from "../../query/keys";
import {
  Avatar,
  BTN,
  BTN_PRIMARY,
  BTN_SM,
  FOCUS,
  INPUT,
  LINK_BUTTON_DANGER,
  Tag,
} from "../shared/account-parts";
import { fillCopy } from "../shared/account-surface-model";
import { PANEL } from "./account-admin-frame";
import { TransferOwnershipPanel } from "./account-transfer-ownership-panel";
import {
  AdminShell,
  ConfirmPanel,
  FIELD_LABEL,
  LoadingRows,
  Notice,
  useAdminInfo,
  useRefreshAdmin,
  useWrite,
  WriteOutcome,
  type AdministrationProps,
} from "./account-administration-kit";

export interface AccountPeopleSurfaceProps extends AdministrationProps {
  readonly origin: string;
  readonly formatDate?: (iso: string) => string;
  readonly copyToClipboard?: (text: string) => Promise<void>;
}

type Confirm =
  | { kind: "member"; member: AccountMember; action: "Suspend" | "Remove" }
  | { kind: "transfer"; member: AccountMember }
  | { kind: "invitation"; invitation: AccountInvitation };

const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
const defaultCopy = (text: string) => navigator.clipboard.writeText(text);

/** Members and invitations of the Account: roles, suspend, remove, invite (link shown once), revoke. */
export function AccountPeopleSurface(props: AccountPeopleSurfaceProps) {
  const { copy, service, origin } = props;
  const t = copy.administration.members;
  const c = copy.administration.common;
  const formatDate = props.formatDate ?? ((iso: string) => iso.slice(0, 10));
  const accountId = useAccountId();
  const info = useAdminInfo(service);
  const account = info.data;
  const role = account?.myRole;
  const allowed = role === "Owner" || role === "Admin";
  const writable = allowed && account?.status === "Active";
  const [searchText, setSearchText] = React.useState("");
  const [search, setSearch] = React.useState("");
  const [roleFilter, setRoleFilter] = React.useState<AccountRoleName | "">("");
  const [statusFilter, setStatusFilter] = React.useState<
    "Active" | "Suspended" | ""
  >("");
  // The search runs a moment after the last key, so typing does not ask the server once per letter.
  React.useEffect(() => {
    const timer = setTimeout(() => setSearch(searchText.trim()), 250);
    return () => clearTimeout(timer);
  }, [searchText]);
  const filtered = search !== "" || roleFilter !== "" || statusFilter !== "";
  const members = useInfiniteQuery({
    queryKey: [
      ...accountQueryKeys.members(accountId),
      { search, roleFilter, statusFilter },
    ],
    queryFn: ({ pageParam }) =>
      service.listMembers({
        search,
        role: roleFilter,
        status: statusFilter,
        cursor: pageParam,
      }),
    initialPageParam: null as string | null,
    getNextPageParam: (last) => last.nextCursor,
    placeholderData: keepPreviousData,
    enabled: allowed,
    retry: false,
  });
  const invitations = useQuery({
    queryKey: accountQueryKeys.invitations(accountId),
    queryFn: () => service.listInvitations(),
    enabled: allowed,
    retry: false,
  });
  const refresh = useRefreshAdmin();
  const write = useWrite();
  const [confirm, setConfirm] = React.useState<Confirm | null>(null);
  const [rowNote, setRowNote] = React.useState<{
    id: string;
    text: string;
  } | null>(null);
  const [inviting, setInviting] = React.useState(false);
  const [issued, setIssued] = React.useState<{
    email: string;
    token: string;
  } | null>(null);
  const [copied, setCopied] = React.useState(false);
  const [copyFailed, setCopyFailed] = React.useState(false);
  const [email, setEmail] = React.useState("");
  const [inviteRole, setInviteRole] = React.useState<AccountRoleName>("Member");
  const [days, setDays] = React.useState("7");
  const [tried, setTried] = React.useState(false);
  const [inviteNote, setInviteNote] = React.useState<string | null>(null);
  const ids = React.useId();

  const reload = () => {
    write.clear();
    setRowNote(null);
    void refresh("members", "invitations", "info");
  };

  const change = async (
    member: AccountMember,
    call: () => Promise<unknown>,
    message: string,
  ) => {
    setRowNote(null);
    const failure = await write.run(member.id, call, message);
    if (failure === null) setConfirm(null);
    await refresh("members", "invitations");
    return failure;
  };
  const changeRole = async (member: AccountMember, next: AccountRoleName) => {
    if (next === member.role) return;
    write.clear();
    setRowNote(null);
    const failure = await write.run(member.id, () =>
      service.changeMemberRole(member.id, next, member.version),
    );
    if (failure === null)
      write.setDone(
        fillCopy(t.roleChanged, { name: member.name, role: t.roles[next] }),
      );
    else if (failure === "stale")
      setRowNote({
        id: member.id,
        text: fillCopy(t.roleStale, { name: member.name }),
      });
    await refresh("members");
  };
  const memberAction = (member: AccountMember, action: MemberAction) =>
    change(
      member,
      () => service.setMemberStatus(member.id, action, member.version),
      fillCopy(
        action === "Remove"
          ? t.removed
          : action === "Suspend"
            ? t.suspended
            : t.reactivated,
        { name: member.name },
      ),
    );

  const invite = async (event: React.FormEvent) => {
    event.preventDefault();
    setTried(true);
    const expiryDays = Number(days);
    if (
      !EMAIL.test(email.trim()) ||
      !Number.isInteger(expiryDays) ||
      expiryDays < 1 ||
      expiryDays > 30
    )
      return;
    setInviteNote(null);
    setIssued(null);
    let result: InviteResult | null = null;
    const failure = await write.run("invite", async () => {
      result = await service.invitePerson({
        email: email.trim(),
        role: inviteRole,
        expiryDays,
      });
    });
    await refresh("invitations", "members");
    if (failure !== null) return;
    const sent = result as InviteResult | null;
    if (sent?.existing || !sent?.token)
      return setInviteNote(fillCopy(t.alreadyInvited, { email: email.trim() }));
    setIssued({ email: sent.invitation.email, token: sent.token });
    setEmail("");
    setTried(false);
    setInviting(false);
  };
  const copyLink = async () => {
    if (!issued) return;
    try {
      await (props.copyToClipboard ?? defaultCopy)(
        invitationLink(origin, issued.token),
      );
      setCopied(true);
      setCopyFailed(false);
    } catch {
      // The link stays in the field: the person can select it and copy by hand.
      setCopied(false);
      setCopyFailed(true);
    }
  };

  const emailError = tried && !EMAIL.test(email.trim()) ? t.emailInvalid : null;
  const daysNumber = Number(days);
  const daysError =
    tried &&
    (!Number.isInteger(daysNumber) || daysNumber < 1 || daysNumber > 30)
      ? t.expiryInvalid
      : null;
  const memberNote =
    write.failure === "last-owner"
      ? t.lastOwner
      : write.failure === "forbidden"
        ? t.adminCannotOwner
        : write.failure === "already-member"
          ? fillCopy(t.alreadyMember, { email: email.trim() })
          : null;
  const rows = members.data?.pages.flatMap((page) => page.items) ?? [];
  const total = members.data?.pages[0]?.total ?? 0;

  const body = () => {
    if (info.isError || (allowed && members.isError))
      return (
        <Notice
          title={c.errorTitle}
          body={c.errorBody}
          action={{
            label: c.retry,
            onClick: () => {
              void info.refetch();
              void members.refetch();
            },
          }}
        />
      );
    if (!account) return <LoadingRows label={c.loading} />;
    if (!allowed)
      return <Notice title={c.forbiddenTitle} body={c.forbiddenBody} />;
    if (!members.data) return <LoadingRows label={c.loading} />;
    return (
      <>
        {inviting ? (
          <form
            noValidate
            aria-label={t.invite}
            onSubmit={(event) => void invite(event)}
            className={cn(
              "flex flex-col gap-3 rounded-[12px] border border-line-strong p-4",
              PANEL,
            )}
          >
            <div className="grid grid-cols-[minmax(0,2fr)_minmax(0,1fr)_110px] gap-3 max-md:grid-cols-1">
              <div className="flex flex-col gap-1.5">
                <label htmlFor={`${ids}-email`} className={FIELD_LABEL}>
                  {t.emailLabel}
                </label>
                <input
                  id={`${ids}-email`}
                  type="email"
                  autoComplete="off"
                  value={email}
                  aria-invalid={emailError ? true : undefined}
                  aria-describedby={emailError ? `${ids}-email-err` : undefined}
                  onChange={(event) => {
                    setEmail(event.target.value);
                    setInviteNote(null);
                    write.clear();
                  }}
                  className={cn(INPUT, FOCUS)}
                />
                {emailError ? (
                  <span
                    id={`${ids}-email-err`}
                    role="alert"
                    className="text-xs text-danger-text"
                  >
                    {emailError}
                  </span>
                ) : null}
              </div>
              <div className="flex flex-col gap-1.5">
                <label htmlFor={`${ids}-role`} className={FIELD_LABEL}>
                  {t.roleLabel}
                </label>
                <select
                  id={`${ids}-role`}
                  value={inviteRole}
                  onChange={(event) =>
                    setInviteRole(event.target.value as AccountRoleName)
                  }
                  className={cn(INPUT, FOCUS)}
                >
                  {ASSIGNABLE_ROLES.map((r) => (
                    <option
                      key={r}
                      value={r}
                      disabled={r === "Owner" && role !== "Owner"}
                    >
                      {t.roles[r]}
                    </option>
                  ))}
                </select>
              </div>
              <div className="flex flex-col gap-1.5">
                <label htmlFor={`${ids}-days`} className={FIELD_LABEL}>
                  {t.expiryLabel}
                </label>
                <input
                  id={`${ids}-days`}
                  type="number"
                  min={1}
                  max={30}
                  value={days}
                  aria-invalid={daysError ? true : undefined}
                  onChange={(event) => setDays(event.target.value)}
                  className={cn(INPUT, FOCUS)}
                />
                {daysError ? (
                  <span role="alert" className="text-xs text-danger-text">
                    {daysError}
                  </span>
                ) : null}
              </div>
            </div>
            {inviteNote ? <Notice tone="warning" title={inviteNote} /> : null}
            {memberNote && write.failure === "already-member" ? (
              <Notice title={memberNote} />
            ) : null}
            <WriteOutcome
              copy={copy}
              failure={write.failure}
              done={null}
              skip={["already-member", "last-owner"]}
              onReload={reload}
            />
            <div className="flex gap-2">
              <button
                type="submit"
                disabled={write.pending === "invite"}
                className={cn(BTN_PRIMARY, FOCUS)}
              >
                {write.pending === "invite" ? t.sending : t.send}
              </button>
              <button
                type="button"
                onClick={() => {
                  setInviting(false);
                  setTried(false);
                  setInviteNote(null);
                  write.clear();
                }}
                className={cn(BTN, FOCUS)}
              >
                {c.cancel}
              </button>
            </div>
          </form>
        ) : null}

        {issued ? (
          <div
            role="status"
            className={cn(
              "flex flex-col gap-2 rounded-[12px] border border-line-strong p-4",
              PANEL,
            )}
          >
            <b className="text-body font-semibold">
              {fillCopy(t.linkTitle, { email: issued.email })}
            </b>
            <p className="m-0 text-compact text-muted-foreground">
              {t.linkShownOnce}
            </p>
            {copyFailed ? (
              <span role="alert" className="text-xs text-danger-text">
                {t.copyFailed}
              </span>
            ) : null}
            <div className="flex items-center gap-2 max-sm:flex-wrap">
              <input
                readOnly
                aria-label={t.linkLabel}
                value={invitationLink(origin, issued.token)}
                onFocus={(event) => event.currentTarget.select()}
                className={cn(INPUT, FOCUS, "font-mono")}
              />
              <button
                type="button"
                onClick={() => void copyLink()}
                className={cn(BTN, FOCUS)}
              >
                {copied ? t.copied : t.copy}
              </button>
              <button
                type="button"
                onClick={() => {
                  setIssued(null);
                  setCopied(false);
                  setCopyFailed(false);
                }}
                className={cn(BTN, FOCUS)}
              >
                {t.done}
              </button>
            </div>
          </div>
        ) : null}

        <WriteOutcome
          copy={copy}
          failure={write.failure}
          done={write.done}
          skip={[
            "last-owner",
            "forbidden",
            "already-member",
            ...(confirm?.kind === "transfer"
              ? (["invalid", "step-up-invalid", "step-up-required"] as const)
              : []),
          ]}
          onReload={reload}
        />
        {memberNote && write.failure !== "already-member" && !inviting ? (
          <Notice title={memberNote} />
        ) : null}

        <div
          role="search"
          aria-label={t.filterLabel}
          className="grid grid-cols-[minmax(0,2fr)_minmax(0,1fr)_minmax(0,1fr)] gap-3 max-md:grid-cols-1"
        >
          <div className="flex flex-col gap-1.5">
            <label htmlFor={`${ids}-search`} className={FIELD_LABEL}>
              {t.searchLabel}
            </label>
            <input
              id={`${ids}-search`}
              type="search"
              autoComplete="off"
              value={searchText}
              placeholder={t.searchPlaceholder}
              onChange={(event) => setSearchText(event.target.value)}
              className={cn(INPUT, FOCUS)}
            />
          </div>
          <div className="flex flex-col gap-1.5">
            <label htmlFor={`${ids}-role-filter`} className={FIELD_LABEL}>
              {t.roleFilterLabel}
            </label>
            <select
              id={`${ids}-role-filter`}
              value={roleFilter}
              onChange={(event) =>
                setRoleFilter(event.target.value as AccountRoleName | "")
              }
              className={cn(INPUT, FOCUS)}
            >
              <option value="">{t.anyRole}</option>
              {ASSIGNABLE_ROLES.map((r) => (
                <option key={r} value={r}>
                  {t.roles[r]}
                </option>
              ))}
            </select>
          </div>
          <div className="flex flex-col gap-1.5">
            <label htmlFor={`${ids}-status-filter`} className={FIELD_LABEL}>
              {t.statusFilterLabel}
            </label>
            <select
              id={`${ids}-status-filter`}
              value={statusFilter}
              onChange={(event) =>
                setStatusFilter(
                  event.target.value as "Active" | "Suspended" | "",
                )
              }
              className={cn(INPUT, FOCUS)}
            >
              <option value="">{t.anyStatus}</option>
              <option value="Active">{t.statusActive}</option>
              <option value="Suspended">{t.statusSuspended}</option>
            </select>
          </div>
        </div>

        {filtered && rows.length === 0 ? (
          <Notice title={t.noMatchTitle} body={t.noMatchBody} />
        ) : null}

        {!filtered && rows.length <= 1 && rows.every((m) => m.isMe) ? (
          <div
            className={cn(
              "flex flex-col items-center gap-1 rounded-[12px] border border-dashed border-line-strong px-6 py-8 text-center",
              PANEL,
            )}
          >
            <b className="text-body font-[650]">{t.emptyTitle}</b>
            <p className="m-0 text-compact text-meta-foreground">
              {t.emptyBody}
            </p>
          </div>
        ) : null}

        <ul
          aria-label={t.listLabel}
          className={cn(
            "m-0 list-none rounded-[12px] border border-line p-0",
            PANEL,
          )}
        >
          {rows.map((member, index) => {
            const locked =
              !writable || (role === "Admin" && member.role === "Owner");
            const busy = write.pending === member.id;
            return (
              <li
                key={member.id}
                className={cn(
                  "flex flex-wrap items-center gap-3 px-4 py-2.5",
                  index > 0 && "border-t border-line",
                )}
              >
                <Avatar name={member.name} className="size-8 text-avatar-sm" />
                <span className="flex min-w-[160px] flex-1 flex-col">
                  <span className="flex items-center gap-2 text-nav font-semibold">
                    {member.name}
                    {member.isMe ? <Tag>{t.you}</Tag> : null}
                    {member.status === "Suspended" ? (
                      <Tag>{t.suspendedTag}</Tag>
                    ) : null}
                  </span>
                  <small className="text-crumb text-meta-foreground">
                    {member.email}
                  </small>
                </span>
                <select
                  aria-label={fillCopy(t.roleFor, { name: member.name })}
                  value={member.role}
                  disabled={locked || busy}
                  onChange={(event) =>
                    void changeRole(
                      member,
                      event.target.value as AccountRoleName,
                    )
                  }
                  className={cn(
                    "h-8 min-w-[150px] rounded-[7px] border border-line-strong bg-popover px-2 text-compact dark:bg-card",
                    FOCUS,
                  )}
                >
                  {ASSIGNABLE_ROLES.map((r) => (
                    <option
                      key={r}
                      value={r}
                      disabled={r === "Owner" && role !== "Owner"}
                    >
                      {t.roles[r]}
                    </option>
                  ))}
                </select>
                {!member.isMe &&
                writable &&
                !(role === "Admin" && member.role === "Owner") ? (
                  <span className="flex items-center gap-2">
                    {member.status === "Suspended" ? (
                      <button
                        type="button"
                        disabled={busy}
                        onClick={() => void memberAction(member, "Reactivate")}
                        className={cn(BTN_SM, FOCUS)}
                      >
                        {t.reactivate}
                      </button>
                    ) : (
                      <button
                        type="button"
                        disabled={busy}
                        onClick={() =>
                          setConfirm({
                            kind: "member",
                            member,
                            action: "Suspend",
                          })
                        }
                        className={cn(BTN_SM, FOCUS)}
                      >
                        {t.suspend}
                      </button>
                    )}
                    <button
                      type="button"
                      disabled={busy}
                      onClick={() =>
                        setConfirm({ kind: "member", member, action: "Remove" })
                      }
                      className={cn(LINK_BUTTON_DANGER, FOCUS)}
                    >
                      {t.remove}
                    </button>
                    {role === "Owner" &&
                    member.role !== "Owner" &&
                    member.status === "Active" ? (
                      <button
                        type="button"
                        disabled={busy}
                        onClick={() => setConfirm({ kind: "transfer", member })}
                        className={cn(BTN_SM, FOCUS)}
                      >
                        {t.transfer}
                      </button>
                    ) : null}
                  </span>
                ) : null}
                {rowNote?.id === member.id ? (
                  <span
                    role="alert"
                    className="basis-full text-xs text-danger-text"
                  >
                    {rowNote.text}
                  </span>
                ) : null}
              </li>
            );
          })}
        </ul>

        {rows.length > 0 ? (
          <div className="flex items-center justify-between gap-3">
            <span role="status" className="text-compact text-meta-foreground">
              {fillCopy(t.showing, {
                shown: String(rows.length),
                total: String(total),
              })}
            </span>
            {members.hasNextPage ? (
              <button
                type="button"
                disabled={members.isFetchingNextPage}
                onClick={() => void members.fetchNextPage()}
                className={cn(BTN, FOCUS)}
              >
                {members.isFetchingNextPage ? c.loading : t.loadMore}
              </button>
            ) : null}
          </div>
        ) : null}

        {confirm?.kind === "member" ? (
          <ConfirmPanel
            title={fillCopy(
              confirm.action === "Remove" ? t.removeTitle : t.suspendTitle,
              { name: confirm.member.name },
            )}
            body={confirm.action === "Remove" ? t.removeBody : t.suspendBody}
            confirm={
              confirm.action === "Remove" ? t.confirmRemove : t.confirmSuspend
            }
            cancel={t.keep}
            busyLabel={c.loading}
            busy={write.pending === confirm.member.id}
            onConfirm={() => void memberAction(confirm.member, confirm.action)}
            onCancel={() => setConfirm(null)}
          />
        ) : null}

        {confirm?.kind === "transfer" ? (
          <TransferOwnershipPanel
            copy={copy}
            service={service}
            member={confirm.member}
            write={write}
            onCancel={() => {
              write.clear();
              setConfirm(null);
            }}
            onDone={() => {
              setConfirm(null);
              void refresh("members", "invitations", "info");
            }}
          />
        ) : null}

        <h3 className="m-0 mt-2 text-body font-semibold">{t.invitations}</h3>
        {invitations.isError ? (
          <Notice
            title={t.invitationsError}
            action={{
              label: c.retry,
              onClick: () => void invitations.refetch(),
            }}
          />
        ) : !invitations.data ? (
          <LoadingRows label={c.loading} />
        ) : invitations.data.length === 0 ? (
          <p className="m-0 text-compact text-meta-foreground">
            {t.noInvitations}
          </p>
        ) : (
          <ul
            aria-label={t.invitations}
            className={cn(
              "m-0 list-none rounded-[12px] border border-line p-0",
              PANEL,
            )}
          >
            {invitations.data.map((invitation, index) => (
              <li
                key={invitation.id}
                className={cn(
                  "flex flex-wrap items-center gap-3 px-4 py-2.5",
                  index > 0 && "border-t border-line",
                )}
              >
                <span className="flex min-w-[160px] flex-1 flex-col">
                  <span className="text-nav font-semibold">
                    {invitation.email}
                  </span>
                  <small className="text-crumb text-meta-foreground">
                    {t.roles[invitation.role]} ·{" "}
                    {fillCopy(t.expires, {
                      date: formatDate(invitation.expiresAt),
                    })}
                  </small>
                </span>
                {writable ? (
                  <button
                    type="button"
                    onClick={() =>
                      setConfirm({ kind: "invitation", invitation })
                    }
                    className={cn(LINK_BUTTON_DANGER, FOCUS)}
                  >
                    {t.revoke}
                  </button>
                ) : null}
              </li>
            ))}
          </ul>
        )}
        {confirm?.kind === "invitation" ? (
          <ConfirmPanel
            title={fillCopy(t.revokeTitle, { email: confirm.invitation.email })}
            body={t.revokeBody}
            confirm={t.confirmRevoke}
            cancel={t.keep}
            busyLabel={c.loading}
            busy={write.pending === confirm.invitation.id}
            onConfirm={() => {
              const target = confirm.invitation;
              void write
                .run(
                  target.id,
                  () => service.revokeInvitation(target.id, target.version),
                  fillCopy(t.revoked, { email: target.email }),
                )
                .then((failure) => {
                  if (failure === null) setConfirm(null);
                  return refresh("invitations");
                });
            }}
            onCancel={() => setConfirm(null)}
          />
        ) : null}
      </>
    );
  };

  return (
    <AdminShell {...props} section="members" info={account} heading={t.title}>
      {writable && members.data && !inviting ? (
        <div>
          <button
            type="button"
            onClick={() => {
              setInviting(true);
              setIssued(null);
              write.clear();
            }}
            className={cn(BTN_PRIMARY, FOCUS)}
          >
            {t.invite}
          </button>
        </div>
      ) : null}
      {body()}
    </AdminShell>
  );
}
