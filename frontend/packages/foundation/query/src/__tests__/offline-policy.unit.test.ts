import { afterEach, describe, expect, it, vi } from "vitest";
import { onlineManager } from "@tanstack/react-query";
import { createQueryClient } from "../query-client";

afterEach(() => onlineManager.setOnline(true));

describe("web offline policy (reads cached, writes not queued)", () => {
  it("holds a read back while offline, keeps the cached data, and reads again when the network returns", async () => {
    const client = createQueryClient();
    client.mount(); // the provider mounts the client, which is what resumes paused reads on reconnect
    const fetcher = vi.fn().mockResolvedValue("fresh");
    client.setQueryData(["list"], "cached");
    onlineManager.setOnline(false);

    const pending = client.fetchQuery({
      queryKey: ["list"],
      queryFn: fetcher,
      staleTime: 0,
    });
    await Promise.resolve();

    expect(fetcher).not.toHaveBeenCalled();
    expect(client.getQueryData(["list"])).toBe("cached");
    expect(client.getQueryState(["list"])?.fetchStatus).toBe("paused");

    onlineManager.setOnline(true);
    await expect(pending).resolves.toBe("fresh");
    expect(fetcher).toHaveBeenCalledTimes(1);
    client.unmount();
  });

  it("runs a write at once while offline instead of queueing it, so it can fail and be reported", async () => {
    const client = createQueryClient();
    const failure = new Error("network down");
    const write = vi.fn().mockRejectedValue(failure);
    onlineManager.setOnline(false);

    const mutation = client
      .getMutationCache()
      .build(client, { mutationFn: write });
    await expect(mutation.execute({ title: "x" })).rejects.toBe(failure);

    expect(write).toHaveBeenCalledTimes(1);
    expect(mutation.state.status).toBe("error");
    expect(mutation.state.isPaused).toBe(false);
  });
});
