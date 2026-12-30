import { describe, expect, it, vi } from "vitest";
import { createQueryClient } from "@notrelix/query";
import { capabilitiesQuery } from "../use-billing";

describe("capabilitiesQuery", () => {
  it("reads the limit again although the app keeps other answers for 30 s", async () => {
    const api = { capabilities: vi.fn().mockResolvedValue([]) };
    const client = createQueryClient();

    await client.fetchQuery(capabilitiesQuery(api, "w1"));
    await client.fetchQuery(capabilitiesQuery(api, "w1"));

    expect(api.capabilities).toHaveBeenCalledTimes(2);
  });
});
