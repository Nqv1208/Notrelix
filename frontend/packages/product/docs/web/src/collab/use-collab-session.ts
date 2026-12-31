import { useCallback, useEffect, useRef, useState } from "react";
import { HocuspocusProvider } from "@hocuspocus/provider";
import * as Y from "yjs";
import type { CollabApi, CollabTicket } from "@notrelix/docs-state";

/**
 * - `checking`: asking whether the page is live; the editor waits.
 * - `classic`: live editing is off; blocks are saved as before.
 * - `connecting`: the shared document is loading.
 * - `live`: the editor is bound to the shared document.
 * - `unavailable`: a live page whose shared document cannot be reached; read only.
 */
export type CollabStatus =
  "checking" | "classic" | "connecting" | "live" | "unavailable";

export interface CollabSession {
  readonly doc: Y.Doc;
  readonly provider: HocuspocusProvider;
}

export interface CollabView {
  readonly status: CollabStatus;
  /** The shared document once it has loaded. */
  readonly session: CollabSession | null;
  readonly connected: boolean;
  /** Edits the server has not acknowledged yet. */
  readonly pending: boolean;
  readonly viewOnly: boolean;
  /** Names of the others typing on this page now. */
  readonly typing: readonly string[];
  /** Says this person is typing; it clears itself. */
  readonly noteTyping: () => void;
}

const LOAD_TIMEOUT_MS = 8_000;
const TYPING_MS = 3_000;
/** How long a closed page keeps sending what was typed offline. */
const FLUSH_MS = 60_000;

/** Destroys the socket once the server has every edit, or after a minute. */
function retire({ provider, doc }: CollabSession): void {
  const end = () => {
    clearTimeout(timer);
    provider.destroy();
    doc.destroy();
  };
  const timer = setTimeout(end, provider.unsyncedChanges > 0 ? FLUSH_MS : 0);
  if (provider.unsyncedChanges > 0)
    provider.on("unsyncedChanges", ({ number }: { number: number }) => {
      if (number === 0) end();
    });
}

export function useCollabSession(input: {
  readonly api: CollabApi;
  readonly pageId: string;
  /** The page has been read. */
  readonly ready: boolean;
  readonly canEdit: boolean;
  /** The server says the page is already live. */
  readonly isLive: boolean;
  /** The session ended (restore, lost right): reread the page. */
  readonly onEnded?: () => void;
}): CollabView {
  const { api, pageId, ready } = input;
  const inputRef = useRef(input);
  inputRef.current = input;
  const [generation, setGeneration] = useState(0);
  const [status, setStatus] = useState<CollabStatus>("checking");
  const [session, setSession] = useState<CollabSession | null>(null);
  const [connected, setConnected] = useState(true);
  const [pending, setPending] = useState(false);
  const [viewOnly, setViewOnly] = useState(false);
  const [typing, setTyping] = useState<readonly string[]>([]);
  const sessionRef = useRef<CollabSession | null>(null);
  // A classic page that someone else turns live is joined again.
  const [wasLive, setWasLive] = useState(input.isLive);
  if (input.isLive && !wasLive) setWasLive(true);

  useEffect(() => {
    if (!ready) return;
    let stopped = false;
    let opened: CollabSession | null = null;
    let restart: ReturnType<typeof setTimeout> | undefined;
    let timeout: ReturnType<typeof setTimeout> | undefined;
    setStatus("checking");
    setSession(null);
    setPending(false);
    setTyping([]);

    const again = () => {
      if (stopped || restart) return;
      inputRef.current.onEnded?.();
      restart = setTimeout(() => setGeneration((n) => n + 1), 500);
    };

    const open = async () => {
      let ticket: CollabTicket;
      try {
        if (inputRef.current.canEdit && !inputRef.current.isLive)
          await api.enable(pageId).catch(() => undefined);
        ticket = await api.ticket(pageId);
        if (!ticket?.ticket || !ticket.webSocketUrl)
          throw new Error("no ticket");
      } catch {
        if (!stopped)
          setStatus(inputRef.current.isLive ? "unavailable" : "classic");
        return;
      }
      if (stopped) return;
      setStatus("connecting");
      setViewOnly(ticket.mode === "view");
      const doc = new Y.Doc();
      let first: CollabTicket | null = ticket;
      const provider = new HocuspocusProvider({
        url: ticket.webSocketUrl,
        name: pageId,
        document: doc,
        // Every connect needs its own single-use ticket.
        token: async () => {
          const next = first ?? (await api.ticket(pageId));
          first = null;
          if (next.epoch !== ticket.epoch) again();
          return next.ticket;
        },
        onSynced: () => {
          if (stopped) return;
          clearTimeout(timeout);
          setSession(opened);
          setStatus("live");
        },
        onStatus: ({ status: socket }) => {
          if (!stopped) setConnected(socket === "connected");
        },
        onClose: ({ event }) => {
          // 4403: no longer allowed. 4409: the document was started again.
          if (event?.code === 4403 || event?.code === 4409) again();
        },
        onAuthenticationFailed: again,
      });
      opened = { doc, provider };
      sessionRef.current = opened;
      provider.on("unsyncedChanges", ({ number }: { number: number }) => {
        if (!stopped) setPending(number > 0);
      });
      const awareness = provider.awareness;
      awareness?.on("change", () => {
        if (stopped) return;
        const names = new Set<string>();
        for (const [client, state] of awareness.getStates()) {
          if (client === doc.clientID || state.typing !== true) continue;
          const name = (state.user as { name?: string } | undefined)?.name;
          if (name) names.add(name);
        }
        setTyping((current) =>
          current.join("\n") === [...names].join("\n") ? current : [...names],
        );
      });
      timeout = setTimeout(() => {
        if (!stopped && !provider.isSynced) setStatus("unavailable");
      }, LOAD_TIMEOUT_MS);
    };
    void open();

    return () => {
      stopped = true;
      clearTimeout(restart);
      clearTimeout(timeout);
      sessionRef.current = null;
      if (opened) retire(opened);
    };
  }, [api, pageId, ready, generation, wasLive]);

  const typingTimer = useRef<ReturnType<typeof setTimeout>>(undefined);
  const noteTyping = useCallback(() => {
    const awareness = sessionRef.current?.provider.awareness;
    if (!awareness) return;
    if (typingTimer.current === undefined)
      awareness.setLocalStateField("typing", true);
    else clearTimeout(typingTimer.current);
    typingTimer.current = setTimeout(() => {
      typingTimer.current = undefined;
      awareness.setLocalStateField("typing", false);
    }, TYPING_MS);
  }, []);

  return {
    status,
    session,
    connected,
    pending,
    viewOnly,
    typing,
    noteTyping,
  };
}
