import { describe, expect, it, vi } from "vitest";
import { openExternal } from "../external-links";
import type { InvokeFn } from "../vault";

describe("openExternal", () => {
  it("asks the shell to open the URL and leaves validation to Rust", async () => {
    const invoke = vi.fn(async () => undefined) as unknown as InvokeFn;

    await openExternal("https://notrelix.me/docs", invoke);

    expect(invoke).toHaveBeenCalledWith("open_external", {
      url: "https://notrelix.me/docs",
    });
  });

  it("rejects when the shell refuses the link", async () => {
    const refusal = { kind: "invalid", message: "Only http and https" };
    const invoke = (async () => Promise.reject(refusal)) as unknown as InvokeFn;

    await expect(openExternal("file:///etc/passwd", invoke)).rejects.toBe(
      refusal,
    );
  });
});
