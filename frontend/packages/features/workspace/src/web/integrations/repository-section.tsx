import { useState, type FormEvent } from "react";
import { formatCopy } from "../shell/shell-models";
import type { IntegrationsCopy } from "./integrations.copy";

export interface RepositoryRow {
  readonly id: string;
  readonly repository: string;
  readonly listening: boolean;
  readonly boardId: string | null;
  readonly syncStopped: boolean;
  readonly importing: boolean;
  readonly importedCount: number;
  readonly importError: string | null;
  readonly importFinishedAt: string | null;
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
  /** Resolves false when the server refused. */
  readonly onImport: (id: string) => Promise<boolean>;
  /** The boards the reader sees; undefined while they load. */
  readonly boards?: readonly { readonly id: string; readonly name: string }[];
  /** Null turns issue sync off. Resolves false when the server refused. */
  readonly onSync: (id: string, boardId: string | null) => Promise<boolean>;
}

const BUTTON =
  "inline-flex h-8 items-center rounded-[7px] border border-line bg-popover px-3 text-compact font-semibold outline-none focus-visible:ring-2 focus-visible:ring-focus-ring disabled:opacity-60";

/** The repositories a GitHub connection listens to. */
export function RepositorySection(props: RepositorySectionProps) {
  const t = props.copy.repositories;
  const state = props.state;
  const [name, setName] = useState("");
  const [failed, setFailed] = useState(false);
  const [syncFailed, setSyncFailed] = useState(false);
  const [importFailed, setImportFailed] = useState(false);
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
      <p className="m-0 text-compact text-muted-foreground">{t.syncHelp}</p>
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
            <li
              key={row.id}
              className="flex flex-wrap items-center gap-2 text-compact"
            >
              <span className="min-w-0 flex-1 break-all">
                {row.repository}
                {row.listening ? null : (
                  <span className="block text-muted-foreground">
                    {t.paused}
                  </span>
                )}
                {row.syncStopped ? (
                  <span role="status" className="block text-destructive">
                    {t.syncStopped}
                  </span>
                ) : null}
              </span>
              <label className="flex items-center gap-1.5">
                <span className="text-muted-foreground">{t.syncBoard}</span>
                <select
                  aria-label={formatCopy(t.syncBoardNamed, {
                    name: row.repository,
                  })}
                  value={row.boardId ?? ""}
                  disabled={props.busy || props.boards === undefined}
                  onChange={(event) => {
                    setSyncFailed(false);
                    void props
                      .onSync(row.id, event.target.value || null)
                      .then((ok) => setSyncFailed(!ok));
                  }}
                  className="h-8 max-w-48 rounded-[7px] border border-line bg-background px-2 text-compact outline-none focus-visible:ring-2 focus-visible:ring-focus-ring"
                >
                  <option value="">{t.syncOff}</option>
                  {row.boardId &&
                  !props.boards?.some((board) => board.id === row.boardId) ? (
                    // Sync runs on it: saying "off" would be untrue.
                    <option value={row.boardId}>
                      {props.boards ? t.syncHidden : t.syncBoardsLoading}
                    </option>
                  ) : null}
                  {props.boards?.map((board) => (
                    <option key={board.id} value={board.id}>
                      {board.name}
                    </option>
                  ))}
                </select>
              </label>
              {row.boardId && row.listening ? (
                <button
                  type="button"
                  className={BUTTON}
                  disabled={props.busy || row.importing}
                  aria-label={formatCopy(t.importNamed, {
                    name: row.repository,
                  })}
                  onClick={() => {
                    setImportFailed(false);
                    void props
                      .onImport(row.id)
                      .then((ok) => setImportFailed(!ok));
                  }}
                >
                  {t.importIssues}
                </button>
              ) : null}
              <button
                type="button"
                className={BUTTON}
                disabled={props.busy}
                aria-label={formatCopy(t.unlinkNamed, { name: row.repository })}
                onClick={() => props.onUnlink(row.id)}
              >
                {t.unlink}
              </button>
              {row.importing || row.importFinishedAt ? (
                <p role="status" className="m-0 basis-full">
                  {formatCopy(
                    row.importing
                      ? t.importing
                      : row.importError
                        ? t.importStopped
                        : t.imported,
                    { count: String(row.importedCount) },
                  )}
                </p>
              ) : null}
            </li>
          ))}
        </ul>
      )}
      {importFailed ? (
        <p role="alert" className="m-0 text-compact text-destructive">
          {t.importFailed}
        </p>
      ) : null}
      {syncFailed ? (
        <p role="alert" className="m-0 text-compact text-destructive">
          {t.syncFailed}
        </p>
      ) : null}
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
