import { describe, expect, it, vi } from "vitest";
import { createDesktopVault, type InvokeFn } from "../vault";

describe("desktop refresh-token vault", () => {
  it("maps read, write and clear to the three keychain commands", async () => {
    const invoke = vi.fn(async (command: string) =>
      command === "vault_read" ? "refresh-1" : undefined,
    ) as unknown as InvokeFn;
    const vault = createDesktopVault(invoke);

    expect(await vault.read()).toBe("refresh-1");
    await vault.write("refresh-2");
    await vault.clear();

    expect(invoke).toHaveBeenNthCalledWith(1, "vault_read");
    expect(invoke).toHaveBeenNthCalledWith(2, "vault_write", {
      refreshToken: "refresh-2",
    });
    expect(invoke).toHaveBeenNthCalledWith(3, "vault_clear");
  });

  it("passes the Rust failure through so the session store can decide", async () => {
    const failure = { kind: "unavailable", message: "locked" };
    const vault = createDesktopVault((async () =>
      Promise.reject(failure)) as unknown as InvokeFn);

    await expect(vault.read()).rejects.toBe(failure);
  });
});
