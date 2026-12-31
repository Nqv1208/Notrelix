import { useState, type FormEvent } from "react";
import { formatCopy } from "../shell/shell-models";
import type { IntegrationsCopy } from "./integrations.copy";

export interface RepositoryRow {
  readonly id: string;
  readonly repository: string;
  readonly listening: boolean;
}

export interface RepositorySectionProps {
  readonly copy: IntegrationsCopy;
  readonly state:
    | { readonly status: "loading" | "error" }
    | { readonly status: "ready"; readonly rows: readonly RepositoryRow[] };
  readonly busy: boolean;
  /** Resolves false when the server refused; what was typed is kept. */
  readonly onLink: (repository: string) => Promise<boolean>;
  readonly onUnlink: (id: string) => void;
  readonly onReload: () => void;
}

const BUTTON =
  "inline-flex h-8 items-center rounded-[7px] border border-line bg-popover px-3 text-compact font-semibold outline-none focus-visible:ring-2 focus-visible:ring-focus-ring disabled:opacity-60";

/** The repositories a GitHub connection listens to. */
export function RepositorySection(props: RepositorySectionProps) {
  const t = props.copy.repositories;
  const state = props.state;
  const [name, setName] = useState("");
  const [failed, setFailed] = useState(false);
  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (name.trim() === "") return;
    setFailed(false);
    void props.onLink(name.trim()).then((ok) => {
      if (ok) setName("");
      else setFailed(true);
    });
  };
  return (
    <section
      aria-label={t.title}
      className="flex flex-col gap-2.5 rounded-[10px] border border-line bg-popover px-4 py-3.5"
    >
      <h3 className="m-0 text-item-ui font-semibold">{t.title}</h3>
      <p className="m-0 text-compact text-muted-foreground">{t.body}</p>
      {state.status !== "ready" ? (
        state.status === "loading" ? (
          <p role="status" className="m-0 text-compact">
            {t.loading}
          </p>
        ) : (
          <div role="alert" className="flex items-center gap-2 text-compact">
            {t.error}
            <button type="button" className={BUTTON} onClick={props.onReload}>
              {t.retry}
            </button>
          </div>
        )
      ) : state.rows.length === 0 ? (
        <p className="m-0 text-compact">{t.empty}</p>
      ) : (
        <ul className="m-0 flex list-none flex-col gap-1.5 p-0">
          {state.rows.map((row) => (
            <li key={row.id} className="flex items-center gap-2 text-compact">
              <span className="min-w-0 flex-1 break-all">
                {row.repository}
                {row.listening ? null : (
                  <span className="block text-muted-foreground">
                    {t.paused}
                  </span>
                )}
              </span>
              <button
                type="button"
                className={BUTTON}
                disabled={props.busy}
                aria-label={formatCopy(t.unlinkNamed, { name: row.repository })}
                onClick={() => props.onUnlink(row.id)}
              >
                {t.unlink}
              </button>
            </li>
          ))}
        </ul>
      )}
      <form onSubmit={submit} className="flex items-center gap-2">
        <input
          aria-label={t.name}
          aria-invalid={failed}
          placeholder={t.placeholder}
          value={name}
          maxLength={200}
          autoComplete="off"
          onChange={(event) => setName(event.target.value)}
          className="h-8 min-w-0 flex-1 rounded-[7px] border border-line bg-background px-2.5 text-compact outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
        />
        <button type="submit" className={BUTTON} disabled={props.busy}>
          {t.link}
        </button>
      </form>
      {failed ? (
        <p role="alert" className="m-0 text-compact text-destructive">
          {t.failed}
        </p>
      ) : null}
    </section>
  );
}
