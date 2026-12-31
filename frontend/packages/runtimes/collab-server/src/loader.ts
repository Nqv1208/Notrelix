import * as Y from "yjs";
import { DotnetHttpError, type DotnetApi } from "./dotnet";
import type { Logger } from "./log";

export class Semaphore {
  private active = 0;
  private queue: (() => void)[] = [];
  constructor(private limit: number) {}
  get waiting(): number {
    return this.queue.length;
  }
  async run<T>(fn: () => Promise<T>): Promise<T> {
    if (this.active >= this.limit)
      await new Promise<void>((r) => this.queue.push(r));
    this.active += 1;
    try {
      return await fn();
    } finally {
      this.active -= 1;
      this.queue.shift()?.();
    }
  }
}

export interface LoadedPage {
  /** Full Y state to apply to the live document. */
  update: Uint8Array;
  epoch: number;
  snapshotSeq: number;
  contiguousSeq: number;
  rowsSinceSnapshot: number;
  bytesSinceSnapshot: number;
  /** Highest seq the block rows already show. */
  projectedSeq: number;
}

/**
 * Loads a page's CRDT state through the .NET contract. A page with no state
 * is seeded from its blocks; if another instance seeded first (409), that
 * state is loaded instead, so each block exists exactly once.
 */
export async function loadPage(o: {
  api: DotnetApi;
  pageId: string;
  userId: string;
  buildSeed: (blocks: unknown[]) => Uint8Array;
  log: Logger;
}): Promise<LoadedPage> {
  const { api, pageId, userId } = o;
  for (let attempt = 0; attempt < 3; attempt++) {
    const state = await api.getState(pageId, userId);
    if (state.seed) {
      const update = o.buildSeed(state.seed.blocks);
      try {
        await api.postSnapshot(pageId, state.epoch, 0, update, userId);
        return {
          update,
          epoch: state.epoch,
          snapshotSeq: 0,
          contiguousSeq: 0,
          rowsSinceSnapshot: 0,
          bytesSinceSnapshot: 0,
          projectedSeq: 0,
        };
      } catch (e) {
        if (e instanceof DotnetHttpError && e.status === 409) {
          o.log.info("seed lost the race, reloading", { pageId });
          continue;
        }
        throw e;
      }
    }
    const doc = new Y.Doc();
    if (state.hasSnapshot) {
      const snapshot = await api.getSnapshot(pageId, state.epoch, userId);
      if (snapshot) Y.applyUpdate(doc, snapshot);
    }
    const { frames, lastSeq } = await api.getUpdates(
      pageId,
      state.epoch,
      state.snapshotSeq,
      userId,
    );
    let bytes = 0;
    for (const f of frames) {
      Y.applyUpdate(doc, f);
      bytes += f.length;
    }
    const update = Y.encodeStateAsUpdate(doc);
    doc.destroy();
    return {
      update,
      epoch: state.epoch,
      snapshotSeq: state.snapshotSeq,
      contiguousSeq: Math.max(state.snapshotSeq, lastSeq),
      rowsSinceSnapshot: frames.length,
      bytesSinceSnapshot: bytes,
      projectedSeq: state.lastProjectedSeq,
    };
  }
  throw new Error("could not load or seed the page");
}
