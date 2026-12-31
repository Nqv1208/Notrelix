import { useCallback, useEffect, useRef, useState } from "react";
import { HocuspocusProvider } from "@hocuspocus/provider";
import { yXmlFragmentToProsemirrorJSON } from "@tiptap/y-tiptap";
import * as Y from "yjs";
import type { BlockDraft } from "@notrelix/docs-core";
import type { CollabApi, CollabTicket } from "@notrelix/docs-state";
import { docToDrafts } from "../editor/block-mapping";
import { FRAGMENT } from "./live-extensions";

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
const RETRY_MS = 500;
const RETRY_MAX_MS = 30_000;
/** A session that lasted this long was a good one: the next retry is quick again. */
const STABLE_MS = 10_000;

const statusOf = (error: unknown) =>
  (error as { status?: unknown } | null)?.status;

/** The blocks this person changed and the server has not acknowledged. */
function trackUnsent({ doc, provider }: CollabSession): () => BlockDraft[] {
  const fragment = doc.getXmlFragment(FRAGMENT);
  const touched = new Set<Y.XmlElement>();
  fragment.observeDeep((events, transaction) => {
    if (!transaction.local) return;
    for (const event of events) {
      const nodes =
        event.target === fragment
          ? [...event.changes.added].flatMap((item) =>
              item.content.getContent(),
            )
          : [fragment.get(Number(event.path[0]))];
      for (const node of nodes)
        if (node instanceof Y.XmlElement) touched.add(node);
    }
  });
  provider.on("unsyncedChanges", ({ number }: { number: number }) => {
    if (number === 0) touched.clear();
  });
  return () => {
    if (touched.size === 0) return [];
    // Read now: the server may have given a block another id since.
    const ids = new Set(
      [...touched].map((node) => node.getAttribute("blockId")),
    );
    return docToDrafts(yXmlFragmentToProsemirrorJSON(fragment)).filter(
      (draft) => ids.has(draft.id),
    );
  };
}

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
  /** The session ended (restore, lost right): reread the page. These changes never reached the server. */
  readonly onEnded?: (unsent: readonly BlockDraft[]) => void;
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
  const attempts = useRef(0);
  // A classic page that someone else turns live is joined again.
  const [wasLive, setWasLive] = useState(input.isLive);
  if (input.isLive && !wasLive) setWasLive(true);

  useEffect(() => {
    if (!ready) return;
    let stopped = false;
    let opened: CollabSession | null = null;
    let unsent = (): BlockDraft[] => [];
    let syncedAt = 0;
    let restart: ReturnType<typeof setTimeout> | undefined;
    let timeout: ReturnType<typeof setTimeout> | undefined;
    // A retry keeps what is on screen until there is something better.
    setStatus((current) =>
      generation === 0
        ? "checking"
        : current === "unavailable"
          ? current
          : "connecting",
    );
    setSession(null);
    setPending(false);
    setTyping([]);

    const delay = () =>
      Math.min(RETRY_MS * 2 ** attempts.current++, RETRY_MAX_MS);
    const retry = () => {
      if (stopped || restart) return;
      restart = setTimeout(() => setGeneration((n) => n + 1), delay());
    };
    /**
     * Ends this copy for good. It is never synced again: the server may hold a
     * new generation (a version restore), and merging this one into it would
     * put the whole page there twice.
     */
    const end = () => {
      const ended = opened;
      if (!ended) return;
      opened = null;
      const lost = unsent();
      ended.provider.destroy();
      if (stopped) return;
      clearTimeout(timeout);
      sessionRef.current = null;
      if (syncedAt && Date.now() - syncedAt > STABLE_MS) attempts.current = 0;
      setSession(null);
      setStatus("connecting");
      inputRef.current.onEnded?.(lost);
      retry();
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
        if (stopped) return;
        setStatus(inputRef.current.isLive ? "unavailable" : "classic");
        if (inputRef.current.isLive) retry();
        return;
      }
      if (stopped) return;
      setStatus("connecting");
      setViewOnly(ticket.mode === "view");
      const doc = new Y.Doc();
      let first: CollabTicket | null = ticket;
      let waiting = false;
      const provider = new HocuspocusProvider({
        url: ticket.webSocketUrl,
        name: pageId,
        document: doc,
        // Every connect needs its own single-use ticket.
        token: async () => {
          const given = first;
          first = null;
          if (given) return given.ticket;
          let next: CollabTicket;
          try {
            next = await api.ticket(pageId);
          } catch (error) {
            // Only a refusal ends the session; an outage is waited out.
            const code = statusOf(error);
            waiting = code !== 403 && code !== 404;
            throw error;
          }
          if (next.epoch !== ticket.epoch) throw new Error("a new generation");
          return next.ticket;
        },
        onSynced: () => {
          if (stopped) return;
          clearTimeout(timeout);
          syncedAt = Date.now();
          setSession(opened);
          setStatus("live");
        },
        onStatus: ({ status: socket }) => {
          if (!stopped) setConnected(socket === "connected");
        },
        onClose: ({ event }) => {
          // 4403: no longer allowed. 4409: the document was started again.
          if (event?.code === 4403 || event?.code === 4409) end();
        },
        onAuthenticationFailed: () => {
          if (!waiting) return end();
          waiting = false;
          setTimeout(() => {
            if (opened?.provider !== provider) return;
            provider.disconnect();
            void provider.connect();
          }, delay());
        },
      });
      opened = { doc, provider };
      unsent = trackUnsent(opened);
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
