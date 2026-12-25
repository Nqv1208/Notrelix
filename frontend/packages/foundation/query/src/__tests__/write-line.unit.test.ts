import { describe, expect, it } from "vitest";
import { QueryClient } from "@tanstack/react-query";
import { takeWriteTurn, type WriteTurn } from "../write-line";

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
