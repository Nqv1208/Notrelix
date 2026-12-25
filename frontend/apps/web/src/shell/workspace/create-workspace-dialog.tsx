import { useId, useMemo, useState, type FormEvent } from "react";
import {
  createUseCreateWorkspace,
  type WorkspaceShellCopy,
} from "@notrelix/features-workspace/web";
import {
  BILLING_UNAVAILABLE_CODE,
  describeWorkspaceFailure,
  SEAT_UNAVAILABLE_RULE,
  SEATS_ON_HOLD_RULE,
  WORKSPACE_PLAN_LIMIT_CODE,
  type WorkspaceSummary,
} from "@notrelix/features-workspace/core";
import { TriangleAlert } from "lucide-react";
import { useAppRuntime } from "@notrelix/runtime-web";
import {
  Button,
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
  Input,
  Label,
} from "@notrelix/ui-web";

/** The producer's rule on a workspace name (Workspaces domain). */
const NAME_MAX = 160;

/** The words the person sees for a refused create: what happened and what to do about it. */
function failureText(error: unknown, copy: WorkspaceShellCopy): string {
  const failure = describeWorkspaceFailure(error);
  if (failure.reason === "email-not-confirmed")
    return copy.createWorkspace.errorEmailNotConfirmed;
  if (failure.errorCode === BILLING_UNAVAILABLE_CODE)
    return copy.createWorkspace.errorBillingUnavailable;
  if (failure.kind === "forbidden") return copy.createWorkspace.errorForbidden;
  if (failure.kind === "network") return copy.createWorkspace.errorOffline;
  if (failure.kind === "validation") return copy.createWorkspace.nameTooLong;
  return copy.createWorkspace.error;
}

/** What the plan refuses, in words that say who can change it; null when the plan is not the reason. */
function planStop(
  error: unknown,
  copy: WorkspaceShellCopy,
): { title: string; description: string } | null {
  const failure = describeWorkspaceFailure(error);
  const words = copy.createWorkspace;
  if (failure.errorCode === WORKSPACE_PLAN_LIMIT_CODE)
    return {
      title: words.planLimitTitle,
      description: words.planLimitDescription,
    };
  // The creator is the first member of the new workspace, so a create can also run out of seats.
  if (failure.ruleCode === SEAT_UNAVAILABLE_RULE)
    return {
      title: words.seatLimitTitle,
      description: words.seatLimitDescription,
    };
  if (failure.ruleCode === SEATS_ON_HOLD_RULE)
    return {
      title: words.seatsOnHoldTitle,
      description: words.seatsOnHoldDescription,
    };
  return null;
}

/** The one create-workspace dialog (replaces the two switcher copies). */
export function CreateWorkspaceDialog({
  copy,
  open,
  onOpenChange,
  onCreated,
  onOpenBilling,
}: {
  copy: WorkspaceShellCopy;
  open: boolean;
  onOpenChange: (open: boolean) => void;
  onCreated: (workspace: WorkspaceSummary) => void;
  /** Opens the plans page; the plan-limited state offers it when given. */
  onOpenBilling?: () => void;
}) {
  const { api: runtimeClient } = useAppRuntime();
  const useCreateWorkspace = useMemo(
    () =>
      createUseCreateWorkspace({
        api: runtimeClient.api,
        endpoints: runtimeClient.endpoints,
      }),
    [runtimeClient],
  );
  const createWorkspace = useCreateWorkspace();
  const [name, setName] = useState("");
  const inputId = useId();
  const errorId = useId();
  const trimmed = name.trim();
  const stop = createWorkspace.isError
    ? planStop(createWorkspace.error, copy)
    : null;

  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (!trimmed || createWorkspace.isPending) return;
    createWorkspace.mutate(
      { name: trimmed, isPersonal: false },
      {
        onSuccess: (workspace) => {
          setName("");
          onOpenChange(false);
          onCreated(workspace);
        },
      },
    );
  };

  return (
    <Dialog
      open={open}
      onOpenChange={(next) => {
        if (!next) createWorkspace.reset();
        onOpenChange(next);
      }}
    >
      <DialogContent showCloseButton={false} className="sm:max-w-md">
        <form onSubmit={submit} className="grid gap-5">
          <DialogHeader>
            <DialogTitle className="text-section-heading">
              {copy.createWorkspace.title}
            </DialogTitle>
            <DialogDescription className="text-body">
              {copy.createWorkspace.description}
            </DialogDescription>
          </DialogHeader>
          <div className="grid gap-2">
            <Label htmlFor={inputId}>{copy.createWorkspace.nameLabel}</Label>
            <Input
              id={inputId}
              autoFocus
              value={name}
              onChange={(event) => {
                setName(event.target.value);
                if (createWorkspace.isError) createWorkspace.reset();
              }}
              placeholder={copy.createWorkspace.namePlaceholder}
              aria-invalid={createWorkspace.isError || undefined}
              aria-describedby={createWorkspace.isError ? errorId : undefined}
              maxLength={NAME_MAX}
              className="max-md:h-touch"
            />
            {stop ? (
              <div
                id={errorId}
                role="alert"
                className="flex items-start gap-2.5 rounded-lg bg-warning-subtle px-3 py-2.5 text-compact text-warning-subtle-foreground"
              >
                <TriangleAlert
                  aria-hidden="true"
                  className="mt-0.5 size-4 shrink-0"
                />
                <div className="grid gap-1">
                  <p className="font-semibold">{stop.title}</p>
                  <p className="text-metadata">{stop.description}</p>
                  {onOpenBilling ? (
                    <Button
                      type="button"
                      size="sm"
                      variant="outline"
                      onClick={onOpenBilling}
                      className="mt-1.5 w-fit max-md:h-touch!"
                    >
                      {copy.createWorkspace.planLimitAction}
                    </Button>
                  ) : null}
                </div>
              </div>
            ) : createWorkspace.isError ? (
              <p
                id={errorId}
                role="alert"
                className="text-metadata text-danger-text"
              >
                {failureText(createWorkspace.error, copy)}
              </p>
            ) : null}
          </div>
          <DialogFooter>
            <Button
              type="button"
              variant="ghost"
              onClick={() => onOpenChange(false)}
              className="max-md:h-touch!"
            >
              {copy.createWorkspace.cancel}
            </Button>
            <Button
              type="submit"
              disabled={!trimmed || createWorkspace.isPending || stop !== null}
              aria-describedby={stop ? errorId : undefined}
              className="max-md:h-touch!"
            >
              {createWorkspace.isPending
                ? copy.createWorkspace.submitting
                : copy.createWorkspace.submit}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
