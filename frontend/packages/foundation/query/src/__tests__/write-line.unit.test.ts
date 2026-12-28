import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { QueryClient } from "@tanstack/react-query";
import {
  WRITE_ANSWER_LIMIT_MS,
  WriteUnansweredError,
  takeWriteTurn,
  type WriteTurn,
} from "../write-line";

/** Lets every promise that can settle do so. */
const settle = () => new Promise((resolve) => setTimeout(resolve, 0));

async function isReady(turn: WriteTurn) {
  let ready = false;
  void turn.ready.then(() => (ready = true));
  await settle();
  return ready;
}

describe("takeWriteTurn", () => {
  it("lets writes to one row go one after another, in the order they were made", async () => {
    const client = new QueryClient();
    const [first, second, third] = [1, 2, 3].map(() =>
      takeWriteTurn(client, ["item-1"]),
    ) as [WriteTurn, WriteTurn, WriteTurn];
    expect(await isReady(first)).toBe(true);
    expect(await isReady(second)).toBe(false);
    first.end();
    expect(await isReady(second)).toBe(true);
    expect(await isReady(third)).toBe(false);
    second.end();
    expect(await isReady(third)).toBe(true);
  });

  it("never makes a write wait for one to another row, or of another client", async () => {
    const client = new QueryClient();
    takeWriteTurn(client, ["item-1"]);
    expect(await isReady(takeWriteTurn(client, ["item-2"]))).toBe(true);
    expect(await isReady(takeWriteTurn(new QueryClient(), ["item-1"]))).toBe(
      true,
    );
  });

  it("names the version the write before left, not the one the screen showed", async () => {
    const client = new QueryClient();
    const first = takeWriteTurn(client, ["item-1"]);
    const second = takeWriteTurn(client, ["item-1"]);
    expect(first.versionOf("item-1", 3)).toBe(3);
    first.left("item-1", 5);
    first.end();
    await second.ready;
    expect(second.versionOf("item-1", 3)).toBe(5);
  });

  it("names the version of the write before again when that one failed", async () => {
    const client = new QueryClient();
    const first = takeWriteTurn(client, ["item-1"]);
    const second = takeWriteTurn(client, ["item-1"]);
    first.versionOf("item-1", 3);
    first.end();
    await second.ready;
    // The screen already showed the version the first one was going to make.
    expect(second.versionOf("item-1", 4)).toBe(3);
  });

  it("does not excuse an old version once the write before is answered", () => {
    const client = new QueryClient();
    const first = takeWriteTurn(client, ["item-1"]);
    first.versionOf("item-1", 3);
    first.left("item-1", 4);
    first.end();
    expect(takeWriteTurn(client, ["item-1"]).versionOf("item-1", 3)).toBe(3);
  });

  it("waits for every row a write changes and keeps their versions apart", async () => {
    const client = new QueryClient();
    const one = takeWriteTurn(client, ["a"]);
    const two = takeWriteTurn(client, ["b"]);
    const both = takeWriteTurn(client, ["a", "b", "c"]);
    one.versionOf("a", 1);
    one.left("a", 2);
    one.end();
    expect(await isReady(both)).toBe(false);
    two.versionOf("b", 7);
    two.left("b", 8);
    two.end();
    expect(await isReady(both)).toBe(true);
    expect(["a", "b", "c"].map((row) => both.versionOf(row, 1))).toEqual([
      2, 8, 1,
    ]);
    expect(await isReady(takeWriteTurn(client, ["c"]))).toBe(false);
  });
});

describe("a write that is never answered", () => {
  beforeEach(() => void vi.useFakeTimers());
  afterEach(() => void vi.useRealTimers());
  const never = () => new Promise<never>(() => undefined);
  const pass = (ms: number) => vi.advanceTimersByTimeAsync(ms);

  /** What each turn had heard when the test asks. */
  function watch(turn: WriteTurn) {
    const heard = { ready: false };
    void turn.ready.then(() => (heard.ready = true));
    return heard;
  }

  it("holds the next one up for the limit only, which then names the old version", async () => {
    const client = new QueryClient();
    const first = takeWriteTurn(client, ["item-1"]);
    const second = takeWriteTurn(client, ["item-1"]);
    const third = takeWriteTurn(client, ["item-1"]);
    const [atSecond, atThird] = [watch(second), watch(third)];
    first.versionOf("item-1", 3);

    await pass(WRITE_ANSWER_LIMIT_MS - 1);
    expect(atSecond.ready).toBe(false);
    await pass(1);
    expect(atSecond.ready).toBe(true);
    // The screen already showed the version the first one was going to make.
    expect(second.versionOf("item-1", 4)).toBe(3);

    // The third waits for the second, and no longer for the first.
    expect(atThird.ready).toBe(false);
    second.left("item-1", 4);
    second.end();
    await pass(0);
    expect(atThird.ready).toBe(true);
    expect(third.versionOf("item-1", 5)).toBe(4);
  });

  it("is told that the line went on without it", async () => {
    const turn = takeWriteTurn(new QueryClient(), ["item-1"]);
    const told = vi.fn();
    turn.answer(never()).catch(told);
    await pass(WRITE_ANSWER_LIMIT_MS - 1);
    expect(told).not.toHaveBeenCalled();
    await pass(1);
    expect(told).toHaveBeenCalledWith(expect.any(WriteUnansweredError));
  });

  it("has its own time when it had to wait itself", async () => {
    const client = new QueryClient();
    const first = takeWriteTurn(client, ["item-1"]);
    const second = takeWriteTurn(client, ["item-1"]);
    const told = vi.fn();
    second.ready.then(() => second.answer(never())).catch(told);
    await pass(WRITE_ANSWER_LIMIT_MS - 1);
    first.end();
    await pass(WRITE_ANSWER_LIMIT_MS - 1);
    expect(told).not.toHaveBeenCalled();
    await pass(1);
    expect(told).toHaveBeenCalledTimes(1);
  });

  it("leaves no timer behind once it ended", async () => {
    const client = new QueryClient();
    const first = takeWriteTurn(client, ["item-1"]);
    const second = takeWriteTurn(client, ["item-1"]);
    await expect(first.answer(Promise.resolve("saved"))).resolves.toBe("saved");
    first.end();
    second.end();
    await pass(0);
    expect(vi.getTimerCount()).toBe(0);
  });
});
