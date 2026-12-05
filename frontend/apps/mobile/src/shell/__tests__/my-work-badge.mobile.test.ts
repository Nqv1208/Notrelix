import { QueryClient } from "@tanstack/react-query";
import { workspaceQueryKey } from "@notrelix/query";
import { describe, expect, it } from "vitest";
import { shellKeys } from "../shell-queries";

describe("the Việc của tôi tab badge", () => {
  it("is refreshed by the invalidation every task write already makes on the work feed", async () => {
    const client = new QueryClient();
    client.setQueryData(shellKeys.myWork("w1"), { count: 1, items: [] });
    client.setQueryData(shellKeys.myWork("w2"), { count: 4, items: [] });
    await client.invalidateQueries({
      queryKey: workspaceQueryKey("w1", "work-management", "my-work-extended"),
      refetchType: "none",
    });
    expect(client.getQueryState(shellKeys.myWork("w1"))?.isInvalidated).toBe(
      true,
    );
    expect(client.getQueryState(shellKeys.myWork("w2"))?.isInvalidated).toBe(
      false,
    );
  });
});
