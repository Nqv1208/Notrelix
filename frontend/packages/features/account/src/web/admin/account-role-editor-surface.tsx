import * as React from "react";
import {
  ChevronDown,
  ChevronLeft,
  CircleMinus,
  CirclePlus,
  Info,
  Lock,
  Minus,
  RotateCw,
  Search,
  Shield,
  ShieldCheck,
  TriangleAlert,
  UserRound,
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
  cn,
} from "@notrelix/ui-web";

import {
  actionRule,
  BUILT_IN_ROLES,
  draftProblems,
  groupByArea,
  isOn,
  ROLE_BASES,
  ROLE_NAME_MAX,
  roleSaveFailureOf,
  toggleAction,
  type BuiltInRole,
  type CustomRole,
  type PermissionCatalogAction,
  type RoleDraft,
  type RoleSaveFailure,
} from "../../core/roles";
import type { AccountAdminOverview } from "../../core/types/account";
import {
  BTN,
  BTN_PRIMARY,
  FOCUS,
  INPUT,
  LINK_BUTTON,
  Toggle,
} from "../shared/account-parts";
import { fillCopy, pluralCopy } from "../shared/account-surface-model";
import type { AccountAdminCopy } from "./account-admin.copy";
import {
  AccountAdminForbidden,
  AccountAdminFrame,
  type AccountAdminLinks,
  PANEL,
  Skeleton,
} from "./account-admin-frame";
import type { PermissionWords } from "./account-roles-surface";

/** The server's own cap; shown when it refuses a create for it. */
const ROLE_LIMIT = 100;

export type RoleEditorState =
  | { readonly status: "loading" }
  | { readonly status: "error" }
  | { readonly status: "forbidden" }
  | { readonly status: "not-found" }
  | {
      readonly status: "ready";
      readonly roles: readonly CustomRole[];
      readonly catalog: readonly PermissionCatalogAction[];
      /** Absent when creating a role. */
      readonly role: CustomRole | null;
    };

export interface AccountRoleEditorSurfaceProps {
  readonly copy: AccountAdminCopy;
  readonly state: RoleEditorState;
  readonly overview: AccountAdminOverview | null;
  readonly links: AccountAdminLinks;
  readonly words: PermissionWords;
  readonly onRetry: () => void;
  readonly onHome: () => void;
  readonly onNavigate: (href: string) => void;
  readonly onSave: (
    draft: RoleDraft,
    role: CustomRole | null,
    idempotencyKey: string,
  ) => Promise<unknown>;
  /** An existing role shows its permissions and, on a second tab, the workspaces using it. */
  readonly tabs?: {
    readonly active: "permissions" | "usage";
    readonly permissionsHref: string;
    readonly usageHref: string;
    readonly usage: React.ReactNode;
  } | null;
}

type Filter = "all" | "changed" | "on" | "off";

const CARD = cn(PANEL, "rounded-[12px] border border-line");
const CARD_HEAD =
  "flex items-center justify-between gap-3 border-b border-line px-[18px] py-3.5";
const CARD_TITLE = "m-0 text-nav font-semibold";
const PILL =
  "inline-flex h-[22px] items-center rounded-[5px] px-2 text-frame-cap font-semibold whitespace-nowrap";
const QUIET_PILL = cn(PILL, "bg-state-hover-strong text-muted-foreground");
const ADDED_PILL = cn(PILL, "bg-brand-subtle text-link");
const REMOVED_PILL = cn(PILL, "bg-danger-subtle text-danger-text");
const ALERT =
  "flex items-center gap-2.5 rounded-[10px] bg-danger-subtle px-3.5 py-[11px] text-compact leading-[1.5] text-danger-text max-sm:flex-wrap [&>svg]:size-4 [&>svg]:flex-none";
const ROW =
  "grid grid-cols-[44px_minmax(0,1fr)_180px] items-center gap-3 border-t border-line px-[18px] py-2.5 max-sm:grid-cols-[44px_minmax(0,1fr)] max-sm:[&>:last-child]:col-start-2";

function draftOf(role: CustomRole | null): RoleDraft {
  if (!role)
    return {
      name: "",
      description: "",
      baseRole: null,
      added: [],
      removed: [],
    };
  return {
    name: role.name,
    description: role.description ?? "",
    baseRole: role.baseRole === "Owner" ? null : role.baseRole,
    added: [...role.addedActions],
    removed: [...role.removedActions],
  };
}

/** Each action turned the other way since the last save, plus the name and the description. */
function unsavedCount(draft: RoleDraft, saved: RoleDraft): number {
  const flip = (now: readonly string[], then: readonly string[]) =>
    now.filter((a) => !then.includes(a)).length +
    then.filter((a) => !now.includes(a)).length;
  return (
    flip(draft.added, saved.added) +
    flip(draft.removed, saved.removed) +
    (draft.name.trim() !== saved.name.trim() ? 1 : 0) +
    (draft.description.trim() !== saved.description.trim() ? 1 : 0) +
    (draft.baseRole !== saved.baseRole ? 1 : 0)
  );
}

/** Actions the people holding the role lose with this save. */
function newlyOff(draft: RoleDraft, role: CustomRole): string[] {
  return [
    ...draft.removed.filter((a) => !role.removedActions.includes(a)),
    ...role.addedActions.filter((a) => !draft.added.includes(a)),
  ];
}

function newlyOn(draft: RoleDraft, role: CustomRole): string[] {
  return [
    ...draft.added.filter((a) => !role.addedActions.includes(a)),
    ...role.removedActions.filter((a) => !draft.removed.includes(a)),
  ];
}

function newKey(): string {
  return typeof crypto !== "undefined" && "randomUUID" in crypto
    ? crypto.randomUUID()
    : `${Date.now()}-${Math.random().toString(16).slice(2)}`;
}

export function AccountRoleEditorSurface({
  copy,
  state,
  overview,
  links,
  words,
  onRetry,
  onHome,
  onNavigate,
  onSave,
  tabs = null,
}: AccountRoleEditorSurfaceProps) {
  const e = copy.editor;
  const backHref = links.roles ?? links.overview ?? links.workspaces;
  const ready = state.status === "ready" ? state : null;
  const role = ready?.role ?? null;
  const saved = React.useMemo(() => draftOf(role), [role]);
  const [draft, setDraft] = React.useState<RoleDraft>(saved);
  const [saving, setSaving] = React.useState(false);
  const [failure, setFailure] = React.useState<RoleSaveFailure | null>(null);
  const [touched, setTouched] = React.useState(false);
  const [confirming, setConfirming] = React.useState(false);
  const [leavingTo, setLeavingTo] = React.useState<string | null>(null);
  const [query, setQuery] = React.useState("");
  const [filter, setFilter] = React.useState<Filter>("all");
  const [open, setOpen] = React.useState<ReadonlySet<string> | null>(null);
  const reloading = React.useRef(false);
  const keyFor = React.useRef<{ draft: string; key: string } | null>(null);
  const done = React.useRef(false);

  const unsaved = unsavedCount(draft, saved);
  const dirty = unsaved > 0;

  // Another role, or the first answer, always fills the page; a newer version of the same role
  // replaces it only when nothing would be lost, or the person asked for it.
  const shown = React.useRef<{ id: string | null; saved: RoleDraft }>({
    id: role?.id ?? null,
    saved,
  });
  React.useEffect(() => {
    const before = shown.current;
    shown.current = { id: role?.id ?? null, saved };
    const asked = reloading.current;
    reloading.current = false;
    setDraft((current) =>
      before.id !== (role?.id ?? null) ||
      asked ||
      unsavedCount(current, before.saved) === 0
        ? saved
        : current,
    );
    if (asked) setFailure(null);
  }, [role?.id, role?.version]);

  React.useEffect(() => {
    if (!dirty) return;
    const warn = (event: BeforeUnloadEvent) => {
      if (!done.current) event.preventDefault();
    };
    window.addEventListener("beforeunload", warn);
    return () => window.removeEventListener("beforeunload", warn);
  }, [dirty]);

  const go = (href: string) => {
    if (dirty && !done.current) setLeavingTo(href);
    else onNavigate(href);
  };

  if (state.status === "forbidden")
    return <AccountAdminForbidden copy={copy} onHome={onHome} />;

  const catalog = ready?.catalog ?? [];
  const groups = groupByArea(catalog);
  const base = draft.baseRole;
  const baseName = base ? copy.roles.builtIn[base].name : "";
  const takenNames = (ready?.roles ?? [])
    .filter((r) => r.id !== role?.id)
    .map((r) => r.name);
  const problems = draftProblems(draft, takenNames);
  const nameLength = draft.name.trim().length;
  const nameError =
    failure === "name-taken" || problems.includes("name-taken")
      ? fillCopy(e.nameTaken, { name: draft.name.trim() })
      : problems.includes("name-too-long")
        ? fillCopy(e.nameTooLong, { max: ROLE_NAME_MAX, count: nameLength })
        : touched && problems.includes("name-required")
          ? e.nameRequired
          : null;
  const changedCount = draft.added.length + draft.removed.length;
  const shownChanges = role ? unsaved : changedCount;
  const changes = pluralCopy(
    { one: e.changes_one, other: e.changes_other },
    shownChanges,
  );
  // A plan without custom roles keeps them working but frozen; the server refuses any change.
  const frozen = overview?.plan?.customRoles === false;
  const canSave =
    !saving && !frozen && problems.length === 0 && (!role || dirty);
  const removedNow = role ? newlyOff(draft, role) : [];
  const addedNow = role ? newlyOn(draft, role) : [];

  const save = async () => {
    setTouched(true);
    if (saving || problems.length > 0) return;
    const shape = JSON.stringify(draft);
    if (keyFor.current?.draft !== shape)
      keyFor.current = { draft: shape, key: newKey() };
    setSaving(true);
    setFailure(null);
    try {
      await onSave(draft, role, keyFor.current.key);
      done.current = true;
      onNavigate(backHref);
    } catch (error) {
      setFailure(roleSaveFailureOf(error));
    } finally {
      setSaving(false);
    }
  };

  const requestSave = () => {
    if (role && role.memberCount > 0 && removedNow.length > 0)
      setConfirming(true);
    else void save();
  };

  const people = (count: number) =>
    pluralCopy(
      { one: copy.roles.people_one, other: copy.roles.people_other },
      count,
    );

  const subtitle = role
    ? fillCopy(e.subtitle, {
        base: copy.roles.builtIn[role.baseRole].name,
        people: people(role.memberCount),
        version: role.version,
      })
    : e.newSubtitle;

  const q = query.trim().toLowerCase();
  const matches = (entry: PermissionCatalogAction) => {
    if (q && !words.action(entry.action).toLowerCase().includes(q))
      return false;
    if (filter === "all") return true;
    if (filter === "changed")
      return (
        draft.added.includes(entry.action) ||
        draft.removed.includes(entry.action)
      );
    return isOn(draft, entry) === (filter === "on");
  };
  const narrowing = q !== "" || filter !== "all";
  const openAreas =
    open ??
    new Set(
      groups
        .filter(
          (g, i) =>
            i === 0 ||
            g.actions.some(
              (a) =>
                draft.added.includes(a.action) ||
                draft.removed.includes(a.action),
            ),
        )
        .map((g) => g.area),
    );
  const shownGroups = groups
    .map((g) => ({ ...g, rows: g.actions.filter(matches) }))
    .filter((g) => g.rows.length > 0);

  const toggleArea = (area: string) => {
    const next = new Set(openAreas);
    if (next.has(area)) next.delete(area);
    else next.add(area);
    setOpen(next);
  };

  const holders = (entry: PermissionCatalogAction) => {
    const held = BUILT_IN_ROLES.filter((r) => entry.baseline[r] !== "deny");
    if (held.length === 0) return e.holdersNone;
    if (held.length === 1 && held[0] === "Owner") return e.status.ownerOnly;
    return held.map((r) => copy.roles.builtIn[r].name).join(", ");
  };

  const bannerFailure = frozen
    ? null
    : failure && failure !== "name-taken" && failure !== "no-changes"
      ? failure
      : null;
  const failureText: Record<
    Exclude<RoleSaveFailure, "name-taken" | "no-changes">,
    string
  > = {
    stale: e.failed.stale,
    limit: fillCopy(e.failed.limit, { max: ROLE_LIMIT }),
    plan: e.failed.plan,
    archived: e.failed.archived,
    forbidden: e.failed.forbidden,
    "billing-owner": e.failed.billingOwner,
    invalid: e.failed.invalid,
    failed: e.failed.failed,
  };

  const barText = frozen
    ? e.barFrozen
    : saving
      ? pluralCopy(
          { one: e.barSaving_one, other: e.barSaving_other },
          shownChanges,
        )
      : !draft.name.trim() || !base
        ? e.barIncomplete
        : problems.includes("no-changes")
          ? fillCopy(e.barNoChanges, { base: baseName })
          : role
            ? dirty
              ? fillCopy(e.barDirty, { changes, base: baseName })
              : e.barClean
            : fillCopy(e.barCreate, { changes, base: baseName });

  return (
    <AccountAdminFrame
      copy={copy}
      section="roles"
      overview={overview}
      accountName={overview?.account.name ?? null}
      links={links}
      onNavigate={go}
    >
      <div className="flex flex-col gap-2">
        <a
          href={backHref}
          onClick={(event) => {
            event.preventDefault();
            go(backHref);
          }}
          className={cn(
            "inline-flex w-fit items-center gap-1 text-compact font-medium text-link hover:underline [&>svg]:size-3.5",
            FOCUS,
          )}
        >
          <ChevronLeft aria-hidden="true" />
          {e.back}
        </a>
        <div className="flex items-center gap-3.5">
          <span
            aria-hidden="true"
            className="grid size-10 flex-none place-items-center rounded-[10px] bg-brand-subtle text-link [&>svg]:size-[18px]"
          >
            <ShieldCheck />
          </span>
          <div className="min-w-0 flex-1">
            <h2 className="m-0 truncate text-account-title font-[650]">
              {role ? role.name : draft.name.trim() || e.newTitle}
            </h2>
            <p className="m-0 text-compact text-meta-foreground">
              {ready ? subtitle : " "}
            </p>
          </div>
          {role && frozen ? (
            <span
              className={cn(
                PILL,
                "gap-1 bg-warning-subtle text-warning-text [&_svg]:size-3",
              )}
            >
              <Lock aria-hidden="true" />
              {copy.roles.frozen.status}
            </span>
          ) : role ? (
            <span className={cn(PILL, "bg-success-subtle text-success-text")}>
              {copy.roles.active}
            </span>
          ) : null}
        </div>
      </div>

      {state.status === "loading" ? (
        <>
          <span role="status" className="sr-only">
            {copy.roles.loading}
          </span>
          <Skeleton className="h-[260px] w-full rounded-[12px]" />
          <Skeleton className="h-[320px] w-full rounded-[12px]" />
        </>
      ) : null}

      {state.status === "error" ? (
        <div role="alert" className={ALERT}>
          <TriangleAlert aria-hidden="true" />
          <span className="min-w-0 flex-1">
            <b className="font-semibold text-foreground">
              {copy.roles.errorTitle}
            </b>
            <br />
            {copy.roles.errorBody}
          </span>
          <button
            type="button"
            onClick={onRetry}
            className={cn(BTN, FOCUS, "[&_svg]:size-[15px]")}
          >
            <RotateCw aria-hidden="true" />
            {copy.roles.retry}
          </button>
        </div>
      ) : null}

      {state.status === "not-found" ? (
        <div role="alert" className={ALERT}>
          <TriangleAlert aria-hidden="true" />
          <span className="min-w-0 flex-1">{e.notFound}</span>
          <button
            type="button"
            onClick={() => onNavigate(backHref)}
            className={cn(BTN, FOCUS)}
          >
            {e.back}
          </button>
        </div>
      ) : null}

      {ready && role && tabs ? (
        <nav
          aria-label={e.tabs}
          className="-mt-1 flex gap-5 border-b border-line text-compact"
        >
          {(
            [
              ["permissions", e.tabPermissions, tabs.permissionsHref],
              ["usage", e.tabUsage, tabs.usageHref],
            ] as const
          ).map(([key, label, href]) => (
            <a
              key={key}
              href={href}
              aria-current={tabs.active === key ? "page" : undefined}
              onClick={(event) => {
                event.preventDefault();
                if (tabs.active !== key) go(href);
              }}
              className={cn(
                "-mb-px inline-flex items-center gap-1.5 border-b-2 border-transparent pt-1 pb-2 font-medium text-muted-foreground hover:text-foreground",
                "aria-[current=page]:border-primary aria-[current=page]:font-semibold aria-[current=page]:text-foreground",
                FOCUS,
              )}
            >
              {label}
              {key === "usage" && overview ? (
                <span className="text-crumb text-meta-foreground">
                  {overview.workspaces.length}
                </span>
              ) : null}
            </a>
          ))}
        </nav>
      ) : null}

      {ready && role && tabs?.active === "usage" ? tabs.usage : null}

      {ready && !(role && tabs?.active === "usage") ? (
        <>
          {frozen ? (
            <div
              role="status"
              className="flex items-center gap-2.5 rounded-[10px] bg-warning-subtle px-3.5 py-[11px] text-compact leading-[1.5] text-warning-text max-sm:flex-wrap [&>svg]:size-4 [&>svg]:flex-none"
            >
              <TriangleAlert aria-hidden="true" />
              <span className="min-w-0 flex-1">
                <b className="font-semibold">
                  {fillCopy(e.frozenStrong, {
                    plan: overview?.plan?.name ?? "",
                  })}
                </b>
                {e.frozenBody}
              </span>
              {links.billing && overview?.account.myRole === "Owner" ? (
                <button
                  type="button"
                  onClick={() => links.billing && go(links.billing)}
                  className={cn(BTN, FOCUS)}
                >
                  {e.viewPlan}
                </button>
              ) : null}
            </div>
          ) : null}

          {bannerFailure ? (
            <div role="alert" className={ALERT}>
              <TriangleAlert aria-hidden="true" />
              <span className="min-w-0 flex-1">
                <b className="font-semibold text-foreground">
                  {e.failed.title}
                </b>{" "}
                {failureText[bannerFailure]}
              </span>
              {bannerFailure === "stale" ? (
                <button
                  type="button"
                  onClick={() => {
                    reloading.current = true;
                    onRetry();
                  }}
                  className={cn(BTN, FOCUS, "[&_svg]:size-[15px]")}
                >
                  <RotateCw aria-hidden="true" />
                  {e.failed.reload}
                </button>
              ) : bannerFailure === "failed" ? (
                <button
                  type="button"
                  onClick={requestSave}
                  className={cn(BTN, FOCUS, "[&_svg]:size-[15px]")}
                >
                  <RotateCw aria-hidden="true" />
                  {e.failed.retry}
                </button>
              ) : null}
            </div>
          ) : null}

          <div className="grid grid-cols-[minmax(0,1fr)_320px] items-start gap-5 max-lg:grid-cols-1">
            <fieldset
              disabled={saving || frozen}
              className="m-0 flex min-w-0 flex-col gap-4 border-0 p-0"
            >
              <section aria-labelledby="role-info" className={CARD}>
                <div className={CARD_HEAD}>
                  <h3 id="role-info" className={CARD_TITLE}>
                    {e.infoTitle}
                  </h3>
                </div>
                <div className="flex flex-col gap-4 px-[18px] py-4">
                  <div className="grid grid-cols-2 gap-4 max-md:grid-cols-1">
                    <div className="flex flex-col gap-1.5">
                      <label
                        htmlFor="role-name"
                        className="text-compact font-medium"
                      >
                        {e.name}
                      </label>
                      <input
                        id="role-name"
                        value={draft.name}
                        aria-invalid={nameError ? true : undefined}
                        aria-describedby="role-name-help"
                        onBlur={() => {
                          if (draft.name) setTouched(true);
                        }}
                        onChange={(event) => {
                          const name = event.target.value;
                          setDraft((d) => ({ ...d, name }));
                          if (failure === "name-taken") setFailure(null);
                        }}
                        className={cn(
                          INPUT,
                          nameError &&
                            "border-danger-text focus:border-danger-text focus:ring-danger-text/20",
                        )}
                      />
                      <div
                        id="role-name-help"
                        className="flex items-start justify-between gap-3 text-crumb"
                      >
                        <span className="text-danger-text">
                          {nameError ?? ""}
                        </span>
                        <span
                          className={cn(
                            "flex-none tabular-nums",
                            nameLength > ROLE_NAME_MAX
                              ? "font-semibold text-danger-text"
                              : "text-meta-foreground",
                          )}
                        >
                          {nameLength}/{ROLE_NAME_MAX}
                        </span>
                      </div>
                    </div>
                    <div className="flex flex-col gap-1.5">
                      <label
                        htmlFor="role-description"
                        className="text-compact font-medium"
                      >
                        {e.description}{" "}
                        <span className="font-normal text-meta-foreground">
                          {e.optional}
                        </span>
                      </label>
                      <textarea
                        id="role-description"
                        rows={2}
                        value={draft.description}
                        onChange={(event) => {
                          const description = event.target.value;
                          setDraft((d) => ({ ...d, description }));
                        }}
                        className={cn(INPUT, "h-auto min-h-16 resize-y py-2")}
                      />
                    </div>
                  </div>

                  <div
                    role="radiogroup"
                    aria-labelledby="role-base"
                    aria-describedby="role-base-hint"
                    className="flex flex-col gap-1.5"
                  >
                    <span id="role-base" className="text-compact font-medium">
                      {e.base}
                    </span>
                    <div className="grid grid-cols-3 gap-2.5 max-md:grid-cols-1">
                      {ROLE_BASES.map((option) => {
                        const checked = base === option;
                        const locked = role !== null;
                        return (
                          <label
                            key={option}
                            className={cn(
                              "flex flex-col gap-1 rounded-[10px] border px-3 py-2.5",
                              checked
                                ? "border-primary ring-1 ring-primary"
                                : "border-line-strong",
                              locked
                                ? "cursor-default"
                                : "cursor-pointer hover:bg-state-hover",
                              locked && !checked && "opacity-55",
                            )}
                          >
                            <span className="flex items-center gap-2 text-nav font-semibold">
                              <input
                                type="radio"
                                name="role-base"
                                value={option}
                                checked={checked}
                                disabled={locked}
                                onChange={() =>
                                  setDraft((d) => ({
                                    ...d,
                                    baseRole: option,
                                    added: [],
                                    removed: [],
                                  }))
                                }
                                className="size-3.5 accent-primary"
                              />
                              <span className={checked ? "text-link" : ""}>
                                {copy.roles.builtIn[option].name}
                              </span>
                            </span>
                            <small className="text-crumb leading-[1.45] text-meta-foreground">
                              {e.bases[option]}
                            </small>
                          </label>
                        );
                      })}
                    </div>
                    <p
                      id="role-base-hint"
                      className={cn(
                        "m-0 text-crumb",
                        touched && !base
                          ? "text-danger-text"
                          : "text-muted-foreground",
                      )}
                    >
                      {touched && !base
                        ? e.baseRequired
                        : role
                          ? e.baseHintEdit
                          : e.baseHintNew}
                    </p>
                  </div>
                </div>
              </section>

              <section aria-labelledby="role-permissions" className={CARD}>
                <div className={cn(CARD_HEAD, "justify-start")}>
                  <h3 id="role-permissions" className={CARD_TITLE}>
                    {e.permissionsTitle}
                  </h3>
                  <span className="text-compact text-meta-foreground">
                    {fillCopy(e.permissionsCount, {
                      actions: catalog.length,
                      areas: groups.length,
                    })}
                  </span>
                </div>

                {!base ? (
                  <p className="m-0 px-[18px] py-6 text-compact text-meta-foreground">
                    {fillCopy(e.pickBaseFirst, { actions: catalog.length })}
                  </p>
                ) : (
                  <>
                    {base === "Guest" ? (
                      <p className="m-0 flex gap-2.5 border-b border-line bg-brand-subtle px-[18px] py-3 text-compact leading-[1.55] [&>svg]:mt-[3px] [&>svg]:size-3.5 [&>svg]:flex-none [&>svg]:text-link">
                        <Info aria-hidden="true" />
                        <span>
                          <b className="font-semibold">{e.guestBandStrong}</b>
                          {e.guestBand}
                        </span>
                      </p>
                    ) : null}
                    <div className="flex flex-wrap items-center gap-2.5 border-b border-line px-[18px] py-3">
                      <label className="relative min-w-[180px] max-w-[240px] flex-1 max-sm:max-w-none">
                        <span className="sr-only">{e.search}</span>
                        <Search
                          aria-hidden="true"
                          className="pointer-events-none absolute top-1/2 left-2.5 size-3.5 -translate-y-1/2 text-meta-foreground"
                        />
                        <input
                          type="search"
                          value={query}
                          placeholder={e.search}
                          onChange={(event) => setQuery(event.target.value)}
                          className={cn(INPUT, "h-8 pl-8")}
                        />
                      </label>
                      <div
                        role="group"
                        aria-label={e.filtersLabel}
                        className="flex flex-wrap gap-1.5"
                      >
                        {(["all", "changed", "on", "off"] as const).map(
                          (kind) => (
                            <button
                              key={kind}
                              type="button"
                              aria-pressed={filter === kind}
                              onClick={() => setFilter(kind)}
                              className={cn(
                                "inline-flex h-7 items-center gap-1.5 rounded-full border px-3 text-crumb font-medium whitespace-nowrap",
                                filter === kind
                                  ? "border-foreground bg-foreground text-background"
                                  : "border-line-strong hover:bg-state-hover-strong",
                                FOCUS,
                              )}
                            >
                              {e.filters[kind]}
                              {kind === "changed" ? (
                                <span className="tabular-nums">
                                  {changedCount}
                                </span>
                              ) : null}
                            </button>
                          ),
                        )}
                      </div>
                      <div className="flex gap-3">
                        <button
                          type="button"
                          onClick={() =>
                            setOpen(new Set(groups.map((g) => g.area)))
                          }
                          className={cn(LINK_BUTTON, FOCUS)}
                        >
                          {e.expandAll}
                        </button>
                        <button
                          type="button"
                          onClick={() => setOpen(new Set())}
                          className={cn(LINK_BUTTON, FOCUS)}
                        >
                          {e.collapseAll}
                        </button>
                      </div>
                    </div>

                    {shownGroups.length === 0 ? (
                      <p className="m-0 px-[18px] py-6 text-compact text-meta-foreground">
                        {e.noMatch}
                      </p>
                    ) : null}

                    {shownGroups.map((group) => {
                      const expanded = narrowing || openAreas.has(group.area);
                      const on = group.actions.filter((a) =>
                        isOn(draft, a),
                      ).length;
                      const added = group.actions.filter((a) =>
                        draft.added.includes(a.action),
                      ).length;
                      const removed = group.actions.filter((a) =>
                        draft.removed.includes(a.action),
                      ).length;
                      const sole =
                        group.actions.length === 1 ? group.actions[0] : null;
                      const areaId = `area-${group.area}`;
                      return (
                        <section
                          key={group.area}
                          aria-labelledby={areaId}
                          className="border-b border-line last:border-b-0"
                        >
                          <h4 className="m-0">
                            <button
                              id={areaId}
                              type="button"
                              aria-expanded={expanded}
                              onClick={() => toggleArea(group.area)}
                              className={cn(
                                "flex w-full flex-wrap items-center gap-x-2.5 gap-y-1 border-0 bg-transparent px-[18px] py-3 text-left hover:bg-state-hover",
                                FOCUS,
                              )}
                            >
                              <b className="text-nav font-semibold">
                                {words.area(group.area)}
                              </b>
                              <span className="text-compact font-normal text-meta-foreground">
                                {fillCopy(e.areaCount, {
                                  on,
                                  total: group.actions.length,
                                })}
                              </span>
                              {sole ? (
                                <span className={QUIET_PILL}>
                                  {fillCopy(e.soleAction, {
                                    holders: holders(sole),
                                  })}
                                </span>
                              ) : null}
                              {added > 0 ? (
                                <span className={ADDED_PILL}>
                                  {fillCopy(e.addedPill, { count: added })}
                                </span>
                              ) : null}
                              {removed > 0 ? (
                                <span className={REMOVED_PILL}>
                                  {fillCopy(e.removedPill, { count: removed })}
                                </span>
                              ) : null}
                              <ChevronDown
                                aria-hidden="true"
                                className={cn(
                                  "ml-auto size-4 text-meta-foreground transition-transform",
                                  expanded && "rotate-180",
                                )}
                              />
                            </button>
                          </h4>
                          {expanded ? (
                            <ul className="m-0 list-none p-0">
                              {group.rows.map((entry) => (
                                <ActionRow
                                  key={entry.action}
                                  copy={copy}
                                  entry={entry}
                                  base={base}
                                  draft={draft}
                                  word={words.action(entry.action)}
                                  onToggle={(next) =>
                                    setDraft((d) =>
                                      toggleAction(d, entry, next),
                                    )
                                  }
                                />
                              ))}
                            </ul>
                          ) : null}
                        </section>
                      );
                    })}
                  </>
                )}
              </section>
            </fieldset>

            <aside className="flex flex-col gap-4">
              {base ? (
                <section aria-labelledby="role-compare" className={CARD}>
                  <div className={CARD_HEAD}>
                    <h3 id="role-compare" className={CARD_TITLE}>
                      {fillCopy(e.compareTitle, { base: baseName })}
                    </h3>
                    <span className="flex gap-1.5">
                      {draft.added.length > 0 ? (
                        <span className={ADDED_PILL}>
                          {fillCopy(e.addedPill, { count: draft.added.length })}
                        </span>
                      ) : null}
                      {draft.removed.length > 0 ? (
                        <span className={REMOVED_PILL}>
                          {fillCopy(e.removedPill, {
                            count: draft.removed.length,
                          })}
                        </span>
                      ) : null}
                      {changedCount === 0 ? (
                        <span className={QUIET_PILL}>{e.sameAsBase}</span>
                      ) : null}
                    </span>
                  </div>
                  <div className="flex flex-col gap-3 px-[18px] py-4 text-compact">
                    <DiffList
                      title={fillCopy(e.addedTitle, {
                        count: draft.added.length,
                      })}
                      empty={e.nothingAdded}
                      items={draft.added.map((a) => words.action(a))}
                      kind="added"
                    />
                    <DiffList
                      title={fillCopy(e.removedTitle, {
                        count: draft.removed.length,
                      })}
                      empty={e.nothingRemoved}
                      items={draft.removed.map((a) => words.action(a))}
                      kind="removed"
                    />
                    <p className="m-0 mt-1 text-crumb text-meta-foreground">
                      {fillCopy(e.kept, {
                        count: catalog.length - changedCount,
                      })}
                    </p>
                  </div>
                </section>
              ) : null}

              <section aria-labelledby="role-usage" className={CARD}>
                <div className={CARD_HEAD}>
                  <h3 id="role-usage" className={CARD_TITLE}>
                    {e.usageTitle}
                  </h3>
                </div>
                <p className="m-0 px-[18px] py-4 text-compact leading-[1.55] text-meta-foreground">
                  {role && role.memberCount > 0
                    ? fillCopy(e.usagePeople, {
                        people: people(role.memberCount),
                      })
                    : e.usageNone}
                </p>
              </section>

              <section aria-labelledby="role-limits" className={CARD}>
                <div className={CARD_HEAD}>
                  <h3 id="role-limits" className={CARD_TITLE}>
                    {e.limitsTitle}
                  </h3>
                </div>
                <ul className="m-0 flex list-none flex-col gap-3 px-[18px] py-4">
                  {(
                    [
                      ["private", Lock],
                      ["deny", Shield],
                      ["level", Minus],
                      ["grants", ShieldCheck],
                      ["owner", UserRound],
                    ] as const
                  ).map(([key, Icon]) => (
                    <li
                      key={key}
                      className="flex gap-2.5 text-compact leading-[1.5] text-muted-foreground [&>svg]:mt-[3px] [&>svg]:size-3.5 [&>svg]:flex-none"
                    >
                      <Icon aria-hidden="true" />
                      <span>
                        <b className="font-semibold text-foreground">
                          {e.limits[key].strong}
                        </b>
                        {e.limits[key].rest}
                      </span>
                    </li>
                  ))}
                </ul>
              </section>
            </aside>
          </div>

          <div
            className={cn(
              PANEL,
              "sticky bottom-0 z-10 -mx-7 mt-auto -mb-8 flex items-center gap-3 border-t border-line px-7 py-3 max-sm:-mx-4 max-sm:flex-wrap max-sm:px-4",
            )}
          >
            <p
              role="status"
              className={cn(
                "m-0 min-w-0 flex-1 text-compact",
                touched && base && problems.includes("no-changes")
                  ? "text-danger-text"
                  : "text-muted-foreground",
              )}
            >
              {barText}
            </p>
            <button
              type="button"
              disabled={saving || frozen || (role !== null && !dirty)}
              onClick={() => {
                if (role) setDraft(saved);
                else go(backHref);
              }}
              className={cn(BTN, FOCUS)}
            >
              {role ? e.discard : e.cancel}
            </button>
            <button
              type="button"
              disabled={!canSave}
              onClick={requestSave}
              className={cn(BTN_PRIMARY, FOCUS)}
            >
              {saving ? e.saving : role ? e.save : e.create}
            </button>
          </div>
        </>
      ) : null}

      <AlertDialog open={confirming} onOpenChange={setConfirming}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>
              {pluralCopy(
                { one: e.confirm.title_one, other: e.confirm.title_other },
                role?.memberCount ?? 0,
              )}
            </AlertDialogTitle>
            <AlertDialogDescription>
              {fillCopy(e.confirm.summary, {
                role: draft.name.trim(),
                removed: removedNow.length,
                added: addedNow.length,
              })}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <div className="flex flex-col gap-3 text-compact leading-[1.55]">
            <p className="m-0">
              {fillCopy(e.confirm.body, {
                people: people(role?.memberCount ?? 0),
                role: draft.name.trim(),
              })}
            </p>
            <DiffList
              title={pluralCopy(
                {
                  one: e.confirm.removedTitle_one,
                  other: e.confirm.removedTitle_other,
                },
                removedNow.length,
              )}
              empty=""
              items={removedNow.map((a) => words.action(a))}
              kind="removed"
            />
            <p className="m-0 text-crumb text-meta-foreground">
              {e.confirm.footnote}
            </p>
          </div>
          <AlertDialogFooter>
            <AlertDialogCancel>{e.confirm.back}</AlertDialogCancel>
            <AlertDialogAction
              onClick={() => {
                setConfirming(false);
                void save();
              }}
            >
              {pluralCopy(
                { one: e.confirm.save_one, other: e.confirm.save_other },
                role?.memberCount ?? 0,
              )}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>

      <AlertDialog
        open={leavingTo !== null}
        onOpenChange={(next) => {
          if (!next) setLeavingTo(null);
        }}
      >
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>{e.leave.title}</AlertDialogTitle>
            <AlertDialogDescription>
              {pluralCopy(
                { one: e.leave.body_one, other: e.leave.body_other },
                unsaved,
                { role: draft.name.trim() || e.leave.untitled },
              )}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel
              onClick={() => {
                const href = leavingTo;
                done.current = true;
                setLeavingTo(null);
                if (href) onNavigate(href);
              }}
            >
              {e.leave.leave}
            </AlertDialogCancel>
            <AlertDialogAction onClick={() => setLeavingTo(null)}>
              {e.leave.stay}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </AccountAdminFrame>
  );
}

function DiffList({
  title,
  empty,
  items,
  kind,
}: {
  title: string;
  empty: string;
  items: readonly string[];
  kind: "added" | "removed";
}) {
  const Icon = kind === "added" ? CirclePlus : CircleMinus;
  return (
    <div>
      <b className="font-semibold">{title}</b>
      {items.length === 0 ? (
        <p className="m-0 mt-1 text-meta-foreground">{empty}</p>
      ) : (
        <ul className="m-0 mt-1 list-none p-0">
          {items.map((item) => (
            <li key={item} className="flex items-center gap-2 py-0.5">
              <Icon
                aria-hidden="true"
                className={cn(
                  "size-3.5 flex-none",
                  kind === "added" ? "text-link" : "text-danger-text",
                )}
              />
              {item}
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}

function ActionRow({
  copy,
  entry,
  base,
  draft,
  word,
  onToggle,
}: {
  copy: AccountAdminCopy;
  entry: PermissionCatalogAction;
  base: Exclude<BuiltInRole, "Owner">;
  draft: RoleDraft;
  word: string;
  onToggle: (on: boolean) => void;
}) {
  const e = copy.editor;
  const rule = actionRule(entry, base);
  const on = isOn(draft, entry);
  const added = draft.added.includes(entry.action);
  const removed = draft.removed.includes(entry.action);
  const id = `action-${entry.action}`;
  const fixed = {
    "owner-only": e.status.ownerOnly,
    always: e.status.always,
    "guest-capped": e.status.guestCapped,
    "not-addable": e.status.notAddable,
  } as const;

  return (
    <li
      className={cn(
        ROW,
        added && "bg-brand-subtle",
        removed && "bg-danger-subtle",
      )}
    >
      <span className="flex items-center">
        {rule === "toggle" ? (
          <Toggle checked={on} onChange={onToggle} aria-labelledby={id} />
        ) : (
          <Lock
            aria-hidden="true"
            className="ml-2 size-4 text-meta-foreground"
          />
        )}
      </span>
      <span className="flex min-w-0 flex-wrap items-center gap-x-2 gap-y-0.5">
        <span
          id={id}
          className={cn(
            "text-nav font-medium",
            removed && "text-muted-foreground line-through",
          )}
        >
          {word}
        </span>
        {entry.baseline[base] === "level" ? (
          <span className={QUIET_PILL}>{e.byBoard}</span>
        ) : null}
      </span>
      <span className="flex flex-col items-start gap-0.5 text-compact">
        {rule !== "toggle" ? (
          <span className="text-muted-foreground">{fixed[rule]}</span>
        ) : added || removed ? (
          <>
            <span
              className={cn(
                "inline-flex items-center gap-1 font-semibold [&>svg]:size-3.5",
                added ? "text-link" : "text-danger-text",
              )}
            >
              {added ? (
                <CirclePlus aria-hidden="true" />
              ) : (
                <CircleMinus aria-hidden="true" />
              )}
              {added ? e.markAdded : e.markRemoved}
            </span>
            <button
              type="button"
              onClick={() => onToggle(!on)}
              aria-label={`${e.revert}: ${word}`}
              className={cn(LINK_BUTTON, FOCUS)}
            >
              {e.revert}
            </button>
          </>
        ) : (
          <span className="text-muted-foreground">
            {on ? e.status.fromBase : e.status.notInBase}
          </span>
        )}
      </span>
    </li>
  );
}
