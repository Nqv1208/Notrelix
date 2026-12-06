import * as React from "react";
import { CircleCheck, CircleX, Info, ShieldCheck } from "lucide-react";
import {
  Badge,
  Button,
  Select,
  SelectContent,
  SelectGroup,
  SelectItem,
  SelectLabel,
  SelectTrigger,
  SelectValue,
  cn,
} from "@notrelix/ui-web";

import type { WorkspaceRole } from "../../core/types/workspace";
import { formatCopy } from "../shell/shell-models";
import type { WorkspaceMembersCopy } from "./workspace-members.copy";

type BuiltIn = "Owner" | "Admin" | "Member" | "Guest";

export interface AccessCheckStep {
  readonly order: number;
  readonly code: string;
  readonly outcome: "applies" | "allows" | "denies";
}

export interface AccessCheckExplanation {
  readonly allowed: boolean;
  readonly storedRole: BuiltIn;
  readonly effectiveRole: BuiltIn;
  readonly customRoleName: string | null;
  readonly sources: readonly string[];
  readonly steps: readonly AccessCheckStep[];
}

export interface AccessCheckPerson {
  readonly userId: string;
  readonly name: string;
  /** The role shown beside the name: the custom role's name, or the built-in one. */
  readonly roleLabel: string;
}

export interface AccessCheckOption {
  readonly value: string;
  readonly label: string;
}

export interface AccessCheckQuestion {
  readonly userId: string;
  readonly action: string;
  /** `null` asks about the whole workspace. */
  readonly boardId: string | null;
}

export type AccessCheckState =
  | { readonly kind: "idle" }
  | { readonly kind: "pending" }
  | {
      readonly kind: "failed";
      readonly gone: boolean;
      /** The server refused the asker (a Member or Guest): say who may use the check. */
      readonly forbidden?: boolean;
    }
  | {
      readonly kind: "done";
      readonly question: AccessCheckQuestion;
      readonly explanation: AccessCheckExplanation;
    };

const WORKSPACE = "workspace";
const ROLE: Record<BuiltIn, WorkspaceRole> = {
  Owner: "owner",
  Admin: "admin",
  Member: "member",
  Guest: "guest",
};

/**
 * The step that settles the answer: the first refusal when refused, else the last step that allowed it.
 * The closing "result" step only restates the answer and is never drawn.
 */
function decisiveOrder(explanation: AccessCheckExplanation): number | null {
  const steps = explanation.steps.filter((step) => step.code !== "result");
  const pick = explanation.allowed
    ? [...steps].reverse().find((step) => step.outcome === "allows")
    : steps.find((step) => step.outcome === "denies");
  return pick?.order ?? null;
}

function Field({
  label,
  children,
}: {
  label: string;
  children: React.ReactNode;
}) {
  return (
    <label className="flex min-w-0 flex-1 flex-col gap-1.5">
      <span className="text-label text-foreground">{label}</span>
      {children}
    </label>
  );
}

/**
 * "Why can this person do this?" for one workspace: pick a person, an action and an object, then read the
 * server's answer with where the permission comes from and each step in the order the server decides.
 */
export function MemberAccessCheck({
  copy,
  workspaceName,
  people,
  actions,
  boards,
  initialUserId,
  state,
  onCheck,
}: {
  copy: WorkspaceMembersCopy;
  workspaceName: string;
  people: readonly AccessCheckPerson[];
  actions: readonly AccessCheckOption[];
  boards: readonly AccessCheckOption[];
  initialUserId: string | null;
  state: AccessCheckState;
  onCheck: (question: AccessCheckQuestion) => void;
}) {
  const a = copy.customRoles.access;
  const [userId, setUserId] = React.useState(initialUserId ?? "");
  const [action, setAction] = React.useState("");
  const [object, setObject] = React.useState(WORKSPACE);
  React.useEffect(() => {
    if (initialUserId) setUserId(initialUserId);
  }, [initialUserId]);
  const ready = userId !== "" && action !== "" && state.kind !== "pending";

  return (
    <div className="flex flex-col gap-5">
      <p className="text-body text-muted-foreground">
        {formatCopy(a.intro, { workspace: workspaceName })}
      </p>
      <form
        className="flex flex-col gap-3 rounded-lg border border-border p-4"
        onSubmit={(event) => {
          event.preventDefault();
          if (!ready) return;
          onCheck({
            userId,
            action,
            boardId: object === WORKSPACE ? null : object,
          });
        }}
      >
        <div className="flex flex-wrap items-end gap-3 max-md:flex-col max-md:items-stretch">
          <Field label={a.person}>
            <Select value={userId} onValueChange={setUserId}>
              <SelectTrigger aria-label={a.person} className="w-full">
                <SelectValue placeholder={a.personPlaceholder} />
              </SelectTrigger>
              <SelectContent>
                {people.map((person) => (
                  <SelectItem
                    key={person.userId}
                    value={person.userId}
                    description={person.roleLabel}
                  >
                    {person.name}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </Field>
          <Field label={a.action}>
            <Select value={action} onValueChange={setAction}>
              <SelectTrigger aria-label={a.action} className="w-full">
                <SelectValue placeholder={a.actionPlaceholder} />
              </SelectTrigger>
              <SelectContent>
                {actions.map((option) => (
                  <SelectItem key={option.value} value={option.value}>
                    {option.label}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </Field>
          <Field label={a.object}>
            <Select value={object} onValueChange={setObject}>
              <SelectTrigger aria-label={a.object} className="w-full">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value={WORKSPACE}>{a.wholeWorkspace}</SelectItem>
                {boards.length > 0 ? (
                  <SelectGroup>
                    <SelectLabel>{a.boards}</SelectLabel>
                    {boards.map((board) => (
                      <SelectItem key={board.value} value={board.value}>
                        {board.label}
                      </SelectItem>
                    ))}
                  </SelectGroup>
                ) : null}
              </SelectContent>
            </Select>
          </Field>
          <Button type="submit" disabled={!ready} className="max-md:w-full">
            {state.kind === "pending" ? a.checking : a.check}
          </Button>
        </div>
        <p className="flex items-start gap-2 text-metadata text-muted-foreground">
          <Info aria-hidden="true" className="mt-0.5 size-3.5 shrink-0" />
          {a.readOnly}
        </p>
      </form>

      <section aria-live="polite">
        {state.kind === "done" ? (
          <AccessResult
            copy={copy}
            state={state}
            people={people}
            actions={actions}
            boards={boards}
            workspaceName={workspaceName}
          />
        ) : state.kind === "failed" ? (
          <p
            role="alert"
            className="rounded-lg border border-danger-subtle bg-danger-subtle p-4 text-body text-danger-text"
          >
            {state.forbidden ? a.forbidden : state.gone ? a.gone : a.failed}
          </p>
        ) : (
          <div className="flex flex-col items-center gap-1.5 rounded-lg border border-dashed border-border px-6 py-10 text-center">
            <ShieldCheck
              aria-hidden="true"
              className="size-6 text-muted-foreground"
            />
            <h3 className="text-label text-foreground">{a.emptyTitle}</h3>
            <p className="max-w-md text-metadata text-muted-foreground">
              {a.emptyBody}
            </p>
          </div>
        )}
      </section>
    </div>
  );
}

function AccessResult({
  copy,
  state,
  people,
  actions,
  boards,
  workspaceName,
}: {
  copy: WorkspaceMembersCopy;
  state: Extract<AccessCheckState, { kind: "done" }>;
  people: readonly AccessCheckPerson[];
  actions: readonly AccessCheckOption[];
  boards: readonly AccessCheckOption[];
  workspaceName: string;
}) {
  const a = copy.customRoles.access;
  const { question, explanation } = state;
  const person = people.find((p) => p.userId === question.userId);
  const name = person?.name ?? "";
  const actionLabel =
    actions.find((option) => option.value === question.action)?.label ??
    question.action;
  const objectLabel = question.boardId
    ? (boards.find((board) => board.value === question.boardId)?.label ?? "")
    : workspaceName;
  const base = copy.roles[ROLE[explanation.effectiveRole]];
  const decisive = decisiveOrder(explanation);
  const steps = explanation.steps.filter((step) => step.code !== "result");
  const decisiveCode =
    steps.find((step) => step.order === decisive)?.code ?? null;
  const hint = explanation.allowed
    ? null
    : explanation.sources.includes("deny-rule")
      ? a.hint["deny-rule"]
      : decisiveCode === "role-removes"
        ? a.hint["role-removes"]
        : steps.some((step) => step.code === "private")
          ? a.hint.private
          : decisiveCode === "baseline"
            ? a.hint.baseline
            : null;

  const sourceLabel = (source: string): string | null => {
    switch (source) {
      case "custom-role":
        return formatCopy(a.source["custom-role"], {
          role: explanation.customRoleName ?? "",
        });
      case "role-baseline":
        return formatCopy(a.source["role-baseline"], { role: base });
      default:
        return source in a.source
          ? a.source[source as keyof typeof a.source]
          : null;
    }
  };

  const stepBody = (step: AccessCheckStep): string | null => {
    switch (step.code) {
      case "membership":
        return formatCopy(a.stepBody.membership, {
          stored: copy.roles[ROLE[explanation.storedRole]],
        });
      case "custom-role":
        return formatCopy(a.stepBody["custom-role"], {
          custom: explanation.customRoleName ?? "",
          base,
        });
      case "rule":
        return step.outcome === "denies"
          ? a.stepBody.ruleDenies
          : a.stepBody.ruleAllows;
      case "baseline":
        return formatCopy(
          step.outcome === "denies"
            ? a.stepBody.baselineDenies
            : a.stepBody.baselineAllows,
          { base },
        );
      default:
        return step.code in a.stepBody
          ? a.stepBody[step.code as keyof typeof a.stepBody]
          : null;
    }
  };

  return (
    <article
      aria-label={explanation.allowed ? a.allowed : a.denied}
      className="flex flex-col gap-4 rounded-lg border border-border p-4"
    >
      <header className="flex flex-col gap-2">
        <span className="text-metadata text-muted-foreground">
          {[name, person?.roleLabel, actionLabel, objectLabel]
            .filter(Boolean)
            .join(" · ")}
        </span>
        <span className="flex flex-wrap items-center gap-2">
          <Badge
            variant="outline"
            className={cn(
              "gap-1",
              explanation.allowed
                ? "border-success-subtle bg-success-subtle text-success-text"
                : "border-danger-subtle bg-danger-subtle text-danger-text",
            )}
          >
            {explanation.allowed ? (
              <CircleCheck aria-hidden="true" className="size-3.5" />
            ) : (
              <CircleX aria-hidden="true" className="size-3.5" />
            )}
            {explanation.allowed ? a.allowed : a.denied}
          </Badge>
          <h3 className="text-section-heading text-foreground">
            {formatCopy(
              explanation.allowed ? a.headlineAllowed : a.headlineDenied,
              { name, action: actionLabel, object: objectLabel },
            )}
          </h3>
        </span>
      </header>

      {explanation.sources.length > 0 ? (
        <div className="flex flex-col gap-1.5">
          <span className="text-metadata text-muted-foreground">
            {a.sourcesLabel}
          </span>
          <ul className="flex flex-wrap gap-1.5">
            {explanation.sources.map((source) => {
              const label = sourceLabel(source);
              return label ? (
                <li key={source}>
                  <Badge variant="secondary">{label}</Badge>
                </li>
              ) : null;
            })}
          </ul>
        </div>
      ) : null}

      <div className="flex flex-col gap-1.5">
        <span className="text-metadata text-muted-foreground">
          {a.stepsLabel}
        </span>
        <ol className="flex flex-col divide-y divide-border rounded-md border border-border">
          {steps.map((step, index) => {
            const title =
              step.code in a.step
                ? a.step[step.code as keyof typeof a.step]
                : step.code;
            const isDecisive = step.order === decisive;
            return (
              <li
                key={step.order}
                aria-current={isDecisive ? "step" : undefined}
                className={cn(
                  "flex items-start gap-3 px-3 py-2.5",
                  isDecisive &&
                    (explanation.allowed
                      ? "bg-success-subtle/50"
                      : "bg-danger-subtle/50"),
                )}
              >
                <span className="mt-px w-5 shrink-0 text-metadata text-muted-foreground tabular-nums">
                  {index + 1}
                </span>
                <span className="flex min-w-0 flex-1 flex-col gap-0.5">
                  <span className="text-label text-foreground">{title}</span>
                  {stepBody(step) ? (
                    <span className="text-metadata text-muted-foreground">
                      {stepBody(step)}
                    </span>
                  ) : null}
                </span>
                <Badge
                  variant="outline"
                  className={cn(
                    "shrink-0",
                    isDecisive
                      ? explanation.allowed
                        ? "border-success-subtle bg-success-subtle text-success-text"
                        : "border-danger-subtle bg-danger-subtle text-danger-text"
                      : "text-muted-foreground",
                  )}
                >
                  {isDecisive ? a.decisive : a[step.outcome]}
                </Badge>
              </li>
            );
          })}
        </ol>
      </div>

      {hint ? (
        <p className="flex items-start gap-2 rounded-md bg-muted px-3 py-2 text-metadata text-foreground">
          <Info aria-hidden="true" className="mt-0.5 size-3.5 shrink-0" />
          {hint}
        </p>
      ) : null}
    </article>
  );
}
