import * as React from "react";
import { useQueryClient } from "@tanstack/react-query";
import { useAccountId, useAccountSwitch } from "@notrelix/query";
import { accountQueryKeys } from "../../../query/keys";

/** Why an Account could not be opened; the previous Account stays active. */
export type OpenAccountRefusal = "lost" | "unavailable";

/**
 * Opens (switches to) another Account of the signed-in person. Opening the active Account is a no-op; an
 * Account the person can no longer reach is refused and the list is read again; a later open replaces an
 * earlier one that is still being checked. After a switch the whole tree is mounted again by the host, so
 * nothing here is touched.
 */
export function useOpenAccount() {
  const accountSwitch = useAccountSwitch();
  const activeAccountId = useAccountId();
  const queryClient = useQueryClient();
  const [opening, setOpening] = React.useState<string | null>(null);
  const [refusal, setRefusal] = React.useState<{
    readonly name: string;
    readonly reason: OpenAccountRefusal;
  } | null>(null);

  const open = React.useCallback(
    async ({ id, name }: { readonly id: string; readonly name: string }) => {
      if (!accountSwitch || id === activeAccountId) return;
      setRefusal(null);
      setOpening(id);
      const result = await accountSwitch.switchAccount(id);
      if (result === "switched") return;
      if (result === "superseded") return;
      setOpening(null);
      if (result === "lost") {
        void queryClient.invalidateQueries({
          queryKey: accountQueryKeys.myAccounts(activeAccountId),
        });
      }
      if (result === "lost" || result === "unavailable") {
        setRefusal({ name, reason: result });
      }
    },
    [accountSwitch, activeAccountId, queryClient],
  );

  return {
    /** Null where the host offers no switch. */
    open: accountSwitch ? open : null,
    activeAccountId,
    opening,
    refusal,
    dismissRefusal: () => setRefusal(null),
  };
}
