import {
  createContext,
  createElement,
  useContext,
  type ReactNode,
} from "react";
import type { QueryClient } from "@tanstack/react-query";
import { setActiveAccountId } from "@notrelix/kernel";
import { runSessionReset } from "./session-reset";

/**
 * Active Account scope for the client cache.
 *
 * The Account is the one the signed-in person acts in: by default their own
 * (the `accountId` the backend returns in `GET /auth/bootstrap`, which is not the
 * `User.id`), or another Account they chose and belong to. The host resolves it
 * per signed-in person and feeds this provider; account-scoped
 * hooks read the ID with `useAccountId()`, which fails loudly when no Account is
 * active, so the host renders them only once it is known.
 */
const AccountScopeContext = createContext<string | null>(null);

/**
 * What a switch of the active Account ended as. `lost`: the person is no longer
 * an active member (the previous Account stays). `superseded`: a later switch
 * started first, so only that one applies. `unavailable`: it could not be checked.
 */
export type AccountSwitchResult =
  "switched" | "already" | "lost" | "superseded" | "unavailable";

export interface AccountSwitch {
  /** Checks the membership, then makes the Account the active one; the server keeps no choice. */
  readonly switchAccount: (accountId: string) => Promise<AccountSwitchResult>;
}

const AccountSwitchContext = createContext<AccountSwitch | null>(null);

export function AccountSwitchProvider({
  value,
  children,
}: {
  readonly value: AccountSwitch;
  readonly children?: ReactNode;
}) {
  return createElement(AccountSwitchContext.Provider, { value }, children);
}

/** Null where no host offers a switch (a screen rendered on its own). */
export function useAccountSwitch(): AccountSwitch | null {
  return useContext(AccountSwitchContext);
}

export function AccountScopeProvider({
  accountId,
  children,
}: {
  readonly accountId: string | null;
  readonly children?: ReactNode;
}) {
  // Idempotent, so a repeated render is harmless.
  setActiveAccountId(accountId);
  return createElement(
    AccountScopeContext.Provider,
    { value: accountId },
    children,
  );
}

export function useAccountId(): string {
  const accountId = useContext(AccountScopeContext);
  if (accountId === null || accountId.length === 0) {
    throw new Error(
      "useAccountId requires an active Account; render under AccountScopeProvider with an authenticated principal",
    );
  }
  return accountId;
}

/**
 * Principal/Account transition boundary (FE-STATE-038/039).
 *
 * Cancels in-flight requests and drops every cached query so the previous
 * principal's data is unreachable. Removed queries discard late responses, and
 * keys are Account-scoped, so a late response cannot populate the new scope.
 */
export function resetCacheForAccountTransition(queryClient: QueryClient): void {
  void queryClient.cancelQueries();
  queryClient.clear();
  runSessionReset();
}
