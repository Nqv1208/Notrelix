import * as Y from "yjs";
import { DotnetHttpError, type DotnetApi } from "./dotnet";
import type { Logger } from "./log";
import type { Metrics } from "./metrics";

export const COMPACT_ROWS = 200;
export const COMPACT_BYTES = 1024 * 1024;
const MAX_BACKOFF_MS = 30_000;

export interface PageSyncOptions {
  pageId: string;
  epoch: number;
  /** Highest seq this process has seen with no gap before it. */
  contiguousSeq: number;
  snapshotSeq: number;
  rowsSinceSnapshot: number;
  bytesSinceSnapshot: number;
  api: DotnetApi;
  metrics: Metrics;
  log: Logger;
  /** Acting user for snapshot calls. */
  actingUser: () => string;
  snapshotState: () => Uint8Array;
  onEpochMismatch: () => void;
  onTooLarge?: () => void;
  flushIntervalMs?: number;
}

/**
 * Buffers one document's update deltas and stores them as one merged batch per
 * flush interval. Appends are retried with backoff; the buffer survives
 * failures, so a restart loses at most the last interval.
 */
export class PageSync {
  private updates: Uint8Array[] = [];
  private actors: string[] = [];
  private last?: string;
  private timer?: ReturnType<typeof setTimeout>;
  private lastFlushAt = 0;
  private retryMs = 1000;
  private failing = false;
  private dead = false;
  private chain: Promise<void> = Promise.resolve();
  private contiguousSeq: number;
  private snapshotSeq: number;
  private rows: number;
  private bytes: number;
  private readonly interval: number;

  constructor(private o: PageSyncOptions) {
    this.contiguousSeq = o.contiguousSeq;
    this.snapshotSeq = o.snapshotSeq;
    this.rows = o.rowsSinceSnapshot;
    this.bytes = o.bytesSinceSnapshot;
    this.interval = o.flushIntervalMs ?? 1000;
  }

  get hasPending(): boolean {
    return this.updates.length > 0;
  }

  record(update: Uint8Array, userId?: string): void {
    if (this.dead) return;
    this.updates.push(update);
    if (userId) {
      if (!this.actors.includes(userId)) this.actors.push(userId);
      this.last = userId;
    }
    this.schedule(Math.max(0, this.interval - (Date.now() - this.lastFlushAt)));
  }

  idle(): Promise<void> {
    return this.chain;
  }

  flush(): Promise<void> {
    this.chain = this.chain.then(() => this.doFlush());
    return this.chain;
  }

  /** Last client left or the process is draining: store everything and compact. */
  async closeNow(): Promise<void> {
    this.clearTimer();
    await this.flush();
    this.chain = this.chain.then(() =>
      this.rows > 0 ? this.doCompact() : undefined,
    );
    await this.chain;
  }

  dispose(): void {
    this.dead = true;
    this.clearTimer();
  }

  private clearTimer() {
    if (this.timer) clearTimeout(this.timer);
    this.timer = undefined;
  }

  private schedule(delay: number) {
    if (this.timer || this.dead) return;
    this.timer = setTimeout(() => {
      this.timer = undefined;
      void this.flush();
    }, delay);
  }

  private async doFlush(): Promise<void> {
    if (this.dead || this.updates.length === 0) return;
    const merged = Y.mergeUpdates(this.updates);
    const actors = this.actors;
    const last = this.last ?? actors.at(-1) ?? this.o.actingUser();
    this.updates = [];
    this.actors = [];
    this.last = undefined;
    const started = Date.now();
    try {
      const { seq } = await this.o.api.postUpdates(
        this.o.pageId,
        this.o.epoch,
        merged,
        last,
        actors,
      );
      this.o.metrics.count("flushes");
      this.o.metrics.observeFlush((Date.now() - started) / 1000);
      this.lastFlushAt = Date.now();
      this.failing = false;
      this.retryMs = 1000;
      if (seq === this.contiguousSeq + 1) this.contiguousSeq = seq;
      else
        this.o.log.warn("update seq gap, another writer is active", {
          pageId: this.o.pageId,
        });
      this.rows += 1;
      this.bytes += merged.length;
      if (this.rows > COMPACT_ROWS || this.bytes > COMPACT_BYTES)
        await this.doCompact();
    } catch (e) {
      this.o.metrics.count("flushFailures");
      const status = e instanceof DotnetHttpError ? e.status : 0;
      if (status === 409) {
        this.dead = true;
        this.o.log.warn("epoch mismatch, closing document", {
          pageId: this.o.pageId,
        });
        this.o.onEpochMismatch();
        return;
      }
      if (status === 413) {
        this.dead = true;
        this.o.onTooLarge?.();
        return;
      }
      // Put the batch back in front of anything recorded meanwhile.
      this.updates.unshift(merged);
      this.actors = [
        ...actors,
        ...this.actors.filter((a) => !actors.includes(a)),
      ];
      this.last = this.last ?? last;
      this.failing = true;
      this.o.log.warn("flush failed, will retry", {
        pageId: this.o.pageId,
        status,
        retryMs: this.retryMs,
      });
      const delay = this.retryMs;
      this.retryMs = Math.min(this.retryMs * 2, MAX_BACKOFF_MS);
      this.schedule(delay);
    }
  }

  private async doCompact(): Promise<void> {
    // Claim only a seq whose predecessors this process has seen: never drop a foreign row.
    const upTo = this.contiguousSeq;
    if (this.dead || upTo <= this.snapshotSeq) return;
    try {
      await this.o.api.postSnapshot(
        this.o.pageId,
        this.o.epoch,
        upTo,
        this.o.snapshotState(),
        this.o.actingUser(),
      );
      this.snapshotSeq = upTo;
      this.rows = 0;
      this.bytes = 0;
      this.o.metrics.count("snapshots");
    } catch (e) {
      const status = e instanceof DotnetHttpError ? e.status : 0;
      this.o.log.warn("snapshot failed", { pageId: this.o.pageId, status });
      if (status === 409 && this.failing === false)
        this.snapshotSeq = Math.max(this.snapshotSeq, upTo);
    }
  }
}
