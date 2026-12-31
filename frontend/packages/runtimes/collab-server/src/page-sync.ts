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
  /** The connected people who may write, as acting users. */
  editors?: () => string[];
  /** Everyone connected; enough to read the stored document. */
  readers?: () => string[];
  /** Gives new ids to repeated and refused blocks; answers the changes it made. */
  rename?: (refused: ReadonlySet<string>) => Uint8Array[];
  /** Applies what another writer stored to the open document. */
  applyStored?: (update: Uint8Array) => void;
  /** The open document as block rows; without it rows are not projected. */
  blocks?: () => unknown[];
  /** Highest seq the rows already show. */
  projectedSeq?: number;
  projectIntervalMs?: number;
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
  private projectTimer?: ReturnType<typeof setTimeout>;
  private projectedSeq: number;
  /** The last acting user the API accepted: still a way in when nobody who may write is connected. */
  private accepted?: string;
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
    this.projectedSeq = o.projectedSeq ?? this.contiguousSeq;
    // A restart between storing and projecting leaves the rows behind.
    if (this.projectedSeq < this.contiguousSeq) this.scheduleProjection();
  }

  get epoch(): number {
    return this.o.epoch;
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
    this.clearProjectTimer();
    this.chain = this.chain.then(() => this.doProject());
    this.chain = this.chain.then(() =>
      this.rows > 0 ? this.doCompact() : undefined,
    );
    await this.chain;
  }

  dispose(): void {
    this.dead = true;
    this.clearTimer();
    this.clearProjectTimer();
  }

  private clearProjectTimer() {
    if (this.projectTimer) clearTimeout(this.projectTimer);
    this.projectTimer = undefined;
  }

  private scheduleProjection() {
    if (!this.o.blocks || this.projectTimer || this.dead) return;
    this.projectTimer = setTimeout(() => {
      this.projectTimer = undefined;
      this.chain = this.chain.then(() => this.doProject());
    }, this.o.projectIntervalMs ?? 2000);
  }

  private writers(): string[] {
    return [
      this.accepted,
      ...(this.o.editors?.() ?? []),
      this.o.actingUser(),
    ].filter((u) => u !== undefined);
  }

  private readers(): string[] {
    return [...this.writers(), ...(this.o.readers?.() ?? [])];
  }

  /**
   * Makes a call as the first of these people the API still lets through.
   * Whoever opened the page may be a viewer, or have lost it since.
   */
  private async as<T>(
    users: readonly string[],
    call: (user: string) => Promise<T>,
  ): Promise<{ value: T; user: string }> {
    let refused: unknown;
    for (const user of new Set(users)) {
      try {
        return { value: await call(user), user };
      } catch (e) {
        if (!(e instanceof DotnetHttpError) || ![403, 404].includes(e.status))
          throw e;
        refused = e;
      }
    }
    throw refused;
  }

  /** Reads what another writer stored, so nothing built from this copy drops it. */
  private async pull(): Promise<void> {
    const { pageId, epoch, api } = this.o;
    const { value: state, user } = await this.as(this.readers(), (u) =>
      api.getState(pageId, u),
    );
    if (state.epoch !== epoch) throw new DotnetHttpError(409, "epoch");
    if (state.lastSeq <= this.contiguousSeq) return;
    if (state.snapshotSeq > this.contiguousSeq) {
      const snapshot = await api.getSnapshot(pageId, epoch, user);
      if (snapshot) this.o.applyStored?.(snapshot);
      this.contiguousSeq = state.snapshotSeq;
    }
    const { frames, lastSeq } = await api.getUpdates(
      pageId,
      epoch,
      this.contiguousSeq,
      user,
    );
    for (const frame of frames) this.o.applyStored?.(frame);
    this.contiguousSeq = Math.max(this.contiguousSeq, lastSeq);
  }

  /** Stores new ids before any row carries them, so every copy agrees. */
  private async rename(refused: ReadonlySet<string>): Promise<boolean> {
    for (const update of this.o.rename?.(refused) ?? []) this.record(update);
    await this.doFlush();
    return !this.dead && this.updates.length === 0;
  }

  private async doProject(): Promise<void> {
    if (this.dead || !this.o.blocks) return;
    try {
      await this.pull();
      if (!(await this.rename(new Set()))) return this.scheduleProjection();
      if (this.contiguousSeq <= this.projectedSeq) return;
      // A second pass writes the blocks the API refused, under their new ids.
      for (let pass = 0; pass < 2; pass++) {
        const seq = this.contiguousSeq;
        const blocks = this.o.blocks();
        const { value } = await this.as(this.writers(), (u) =>
          this.o.api.postProjection(
            this.o.pageId,
            this.o.epoch,
            seq,
            blocks,
            u,
          ),
        );
        if (value.unwritten.length)
          this.o.log.warn("blocks of unknown type are not in the rows", {
            pageId: this.o.pageId,
            blocks: value.unwritten.join(","),
          });
        if (!value.refused.length) {
          if (!value.unwritten.length) this.projectedSeq = seq;
          this.o.metrics.count("projections");
          return;
        }
        if (!(await this.rename(new Set(value.refused))))
          return this.scheduleProjection();
      }
      this.o.log.warn("blocks refused twice", { pageId: this.o.pageId });
    } catch (e) {
      const status = e instanceof DotnetHttpError ? e.status : 0;
      if (status === 409) {
        this.dead = true;
        this.o.onEpochMismatch();
        return;
      }
      // Rows stay at the last good state; the next change tries again.
      this.o.metrics.count("projectionFailures");
      this.o.log.warn("projection failed", { pageId: this.o.pageId, status });
      if (status === 0 || status >= 500) this.scheduleProjection();
    }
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
    const last =
      this.last ?? actors.at(-1) ?? this.accepted ?? this.o.actingUser();
    this.updates = [];
    this.actors = [];
    this.last = undefined;
    const started = Date.now();
    try {
      const { seq } = await this.append(merged, last, actors);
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
      this.scheduleProjection();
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
      if (actors.length && (status === 403 || status === 404)) {
        // None of its authors may edit any more: the text is not stored, and
        // everyone reloads what is.
        this.dead = true;
        this.updates = [];
        this.o.log.warn("no author may edit, dropping the batch", {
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

  /**
   * The batch is stored as one of its authors. Someone who has just lost the
   * right to edit cannot hold back what the others typed with them.
   */
  private async append(merged: Uint8Array, last: string, actors: string[]) {
    // People's text is stored only in the name of one of them. A change the
    // server made itself has no author and may go under anyone still allowed.
    const { value, user } = await this.as(
      actors.length ? [last, ...actors] : this.writers(),
      (u) =>
        this.o.api.postUpdates(
          this.o.pageId,
          this.o.epoch,
          merged,
          u,
          actors.length ? actors : [u],
        ),
    );
    this.accepted = user;
    return value;
  }

  private async doCompact(): Promise<void> {
    // Claim only a seq whose predecessors this process has seen: never drop a foreign row.
    const upTo = this.contiguousSeq;
    if (this.dead || upTo <= this.snapshotSeq) return;
    try {
      const snapshot = this.o.snapshotState();
      await this.as(this.readers(), (u) =>
        this.o.api.postSnapshot(this.o.pageId, this.o.epoch, upTo, snapshot, u),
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
