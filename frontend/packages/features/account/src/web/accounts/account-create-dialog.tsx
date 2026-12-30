import { useEffect, useId, useState, type FormEvent } from "react";
import {
  Button,
  Dialog,
  DialogContent,
  DialogFooter,
  DialogHeader,
  DialogTitle,
  Field,
  FieldDescription,
  FieldError,
  FieldLabel,
  Input,
} from "@notrelix/ui-web";
import {
  ACCOUNT_NAME_MAX,
  isAccountSlug,
  slugFromName,
  type CreateAccountFailure,
  type CreateAccountInput,
} from "../../core/my-accounts";
import { Note } from "../shared/account-parts";
import type { AccountAccountsCopy } from "./account-accounts.copy";

export interface AccountCreateDialogProps {
  readonly copy: AccountAccountsCopy["create"];
  readonly open: boolean;
  readonly pending: boolean;
  /** Why the last attempt failed; the typed values are kept. */
  readonly failure: CreateAccountFailure | null;
  readonly onOpenChange: (open: boolean) => void;
  readonly onSubmit: (input: CreateAccountInput) => void;
}

/**
 * Names a new team account and its address (Acc-Create). The address follows the name until the person edits it. Errors
 * grow in place under the field they belong to: the address when it is taken or malformed, the name when it is empty;
 * a refusal of the person (unconfirmed email, the limit) is one alert above the fields.
 */
export function AccountCreateDialog({
  copy,
  open,
  pending,
  failure,
  onOpenChange,
  onSubmit,
}: AccountCreateDialogProps) {
  const [name, setName] = useState("");
  const [slug, setSlug] = useState("");
  const [slugEdited, setSlugEdited] = useState(false);
  const [touched, setTouched] = useState(false);
  const nameId = useId();
  const nameErrorId = useId();
  const slugId = useId();
  const slugHintId = useId();
  const slugErrorId = useId();
  const alertId = useId();

  useEffect(() => {
    if (!open) {
      setName("");
      setSlug("");
      setSlugEdited(false);
      setTouched(false);
    }
  }, [open]);

  const trimmed = name.trim();
  const slugValue = slug.trim();
  const nameMessage = touched && trimmed === "" ? copy.nameRequired : null;
  const slugMessage =
    slugValue !== "" && !isAccountSlug(slugValue)
      ? touched || slugEdited
        ? copy.slugInvalid
        : null
      : failure === "slug-taken"
        ? copy.slugTaken
        : null;
  const takenMessage =
    failure === "slug-taken" && slugMessage === null ? copy.slugTaken : null;
  const slugError = slugMessage ?? takenMessage;
  const alert =
    failure === "limit"
      ? copy.limit
      : failure === "denied"
        ? copy.denied
        : failure === "failed" || failure === "invalid"
          ? copy.failed
          : null;

  const submit = (event: FormEvent) => {
    event.preventDefault();
    setTouched(true);
    if (
      pending ||
      trimmed === "" ||
      (slugValue !== "" && !isAccountSlug(slugValue))
    )
      return;
    onSubmit({ name: trimmed, slug: slugValue === "" ? null : slugValue });
  };

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="sm:max-w-[520px]" aria-describedby={undefined}>
        <form onSubmit={submit} noValidate className="flex flex-col gap-4">
          <DialogHeader className="max-md:pr-11">
            <DialogTitle>{copy.title}</DialogTitle>
          </DialogHeader>
          {alert ? (
            <p
              id={alertId}
              role="alert"
              className="m-0 rounded-[10px] bg-danger-subtle px-3.5 py-3 text-compact leading-normal text-danger-text"
            >
              {alert}
            </p>
          ) : null}
          <Field data-invalid={nameMessage ? true : undefined}>
            <FieldLabel htmlFor={nameId}>{copy.nameLabel}</FieldLabel>
            <Input
              id={nameId}
              value={name}
              autoFocus
              maxLength={ACCOUNT_NAME_MAX}
              placeholder={copy.namePlaceholder}
              aria-invalid={nameMessage ? true : undefined}
              aria-describedby={nameMessage ? nameErrorId : undefined}
              onChange={(event) => {
                setName(event.target.value);
                if (!slugEdited) setSlug(slugFromName(event.target.value));
              }}
              className="max-md:h-touch"
            />
            {nameMessage ? (
              <FieldError id={nameErrorId}>{nameMessage}</FieldError>
            ) : null}
          </Field>
          <Field data-invalid={slugError ? true : undefined}>
            <FieldLabel htmlFor={slugId}>{copy.slugLabel}</FieldLabel>
            <div className="flex items-center">
              <Input
                id={slugId}
                value={slug}
                autoCapitalize="none"
                spellCheck={false}
                aria-invalid={slugError ? true : undefined}
                aria-describedby={slugError ? slugErrorId : slugHintId}
                onChange={(event) => {
                  setSlug(event.target.value);
                  setSlugEdited(true);
                }}
                className="rounded-r-none border-r-0 max-md:h-touch"
              />
              <span className="inline-flex h-9 items-center rounded-r-[8px] border border-line-strong bg-state-hover-strong px-2.5 text-compact whitespace-nowrap text-muted-foreground max-md:h-touch">
                {copy.slugPrefix}
              </span>
            </div>
            {slugError ? (
              <FieldError id={slugErrorId}>{slugError}</FieldError>
            ) : (
              <FieldDescription id={slugHintId}>
                {copy.slugHint}
              </FieldDescription>
            )}
          </Field>
          <Note>{copy.owner}</Note>
          <DialogFooter className="sm:justify-between">
            <Button
              type="button"
              variant="outline"
              onClick={() => onOpenChange(false)}
              className="max-md:h-touch"
            >
              {copy.cancel}
            </Button>
            <Button type="submit" disabled={pending} className="max-md:h-touch">
              {pending ? copy.submitting : copy.submit}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
