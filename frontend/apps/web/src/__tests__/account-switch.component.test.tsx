import { act, useEffect, type ReactNode } from "react";
import { createRoot, type Root } from "react-dom/client";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { createAuthProvider, useAuth } from "@notrelix/features-auth";
import { endpoints } from "@notrelix/contracts";
import { I18nProvider } from "@notrelix/i18n";
import { AppError } from "@notrelix/kernel";
import {
  useAccountId,
  useAccountSwitch,
  type AccountSwitchResult,
} from "@notrelix/query";
import { AppRuntimeProvider } from "@notrelix/runtime-web";
import { ThemeProvider } from "@notrelix/ui-web";
import { ApplicationServicesProvider } from "../composition/application-services-context";
import { webCatalogs } from "../i18n/catalogs";
import { AccountScopeBridge } from "../providers/account-scope-bridge";

(
  globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }
).IS_REACT_ACT_ENVIRONMENT = true;

let root: Root | undefined;
let host: HTMLElement | undefined;

const user = { id: "user-1", email: "a@b.vn", name: "An", avatarUrl: null };
const STORED = `notrelix.active-account.${user.id}`;

beforeEach(() => window.localStorage.clear());
afterEach(() => {
  act(() => root?.unmount());
  host?.remove();
  root = undefined;
  host = undefined;
  window.localStorage.clear();
});

const refused = (status: number) =>
  new AppError({
    kind: status === 403 ? "forbidden" : "not_found",
    status,
    message: "Refused.",
  });

function deferred<T>() {
  let resolve!: (value: T) => void;
  const promise = new Promise<T>((r) => {
    resolve = r;
  });
  return { promise, resolve };
}

/** `member(accountId)` answers the Account read that names `accountId` in `X-Account-Id`. */
async function mount({
  member,
}: {
  member: (accountId: string) => Promise<unknown>;
}) {
  const events: string[] = [];
  const checked: string[] = [];
  const transitions: Array<string | null> = [];
  const navigateAfterSwitch = vi.fn(() => events.push("navigate"));
  const switcher: { current: (id: string) => Promise<AccountSwitchResult> } = {
    current: () => Promise.reject(new Error("not mounted")),
  };
  const get = vi.fn(
    (url: string, options?: { headers?: Record<string, string> }) => {
      if (url === endpoints.auth.profile) return Promise.resolve(user);
      if (url === endpoints.auth.bootstrap)
        return Promise.resolve({ accountId: "acc-default" });
      if (url === endpoints.accounts.current) {
        const named = options?.headers?.["X-Account-Id"] ?? "";
        checked.push(named);
        return member(named);
      }
      return Promise.reject(new Error(`unexpected GET ${url}`));
    },
  );
  const api = { get, post: vi.fn(() => Promise.resolve(undefined)) } as never;
  const queryClient = new QueryClient();
  const lifecycle = {
    prepareAccountTransition(id: string | null) {
      transitions.push(id);
      events.push(`transition:${id}`);
    },
  };
  const AuthProvider = createAuthProvider({ api, endpoints });

  function Scoped(): ReactNode {
    const accountId = useAccountId();
    const accountSwitch = useAccountSwitch();
    switcher.current = (id) => accountSwitch!.switchAccount(id);
    useEffect(() => {
      events.push(`mount:${accountId}`);
      return () => {
        events.push(`unmount:${accountId}`);
      };
    }, [accountId]);
    return <p data-testid="scoped">{`scoped:${accountId}`}</p>;
  }
  function Child(): ReactNode {
    const { user: signedIn } = useAuth();
    return signedIn ? <Scoped /> : null;
  }

  host = document.createElement("div");
  document.body.appendChild(host);
  root = createRoot(host);
  await act(async () => {
    root?.render(
      <QueryClientProvider client={queryClient}>
        <ApplicationServicesProvider services={{ lifecycle } as never}>
          <AppRuntimeProvider runtime={{ api: { api, endpoints } } as never}>
            <AuthProvider>
              <I18nProvider catalogs={webCatalogs} initialLocale="en">
                <ThemeProvider>
                  <AccountScopeBridge navigateAfterSwitch={navigateAfterSwitch}>
                    <Child />
                  </AccountScopeBridge>
                </ThemeProvider>
              </I18nProvider>
            </AuthProvider>
          </AppRuntimeProvider>
        </ApplicationServicesProvider>
      </QueryClientProvider>,
    );
  });
  return { events, checked, transitions, navigateAfterSwitch, switcher };
}

const text = () => host?.textContent ?? "";
const settled = () => act(async () => undefined);
const scopedTo = (id: string) => () => text().includes(`scoped:${id}`);
async function until(check: () => boolean) {
  await vi.waitFor(() => expect(check()).toBe(true));
}

describe("switching the Account", () => {
  it("starts in the Account the bootstrap names when nothing was chosen", async () => {
    const m = await mount({ member: () => Promise.resolve({}) });
    await until(scopedTo("acc-default"));
    expect(m.checked).toEqual([]);
    expect(m.transitions.filter((id) => id !== null)).toEqual(["acc-default"]);
  });

  it("switches to an Account the server accepts: the old tree unmounts, the route leaves, the new one mounts", async () => {
    const m = await mount({ member: () => Promise.resolve({ id: "acc-b" }) });
    await until(scopedTo("acc-default"));

    let result: AccountSwitchResult | undefined;
    await act(async () => {
      result = await m.switcher.current("acc-b");
    });
    await until(scopedTo("acc-b"));

    expect(result).toBe("switched");
    expect(m.checked).toEqual(["acc-b"]);
    expect(m.navigateAfterSwitch).toHaveBeenCalledTimes(1);
    // The old Account's tree is gone before the route changes and before the new tree mounts.
    expect(m.events.slice(m.events.indexOf("unmount:acc-default"))).toEqual([
      "unmount:acc-default",
      "navigate",
      "transition:acc-b",
      "mount:acc-b",
    ]);
    expect(window.localStorage.getItem(STORED)).toBe("acc-b");
  });

  it("keeps the previous Account when the person is no longer a member there", async () => {
    const m = await mount({ member: () => Promise.reject(refused(403)) });
    await until(scopedTo("acc-default"));

    let result: AccountSwitchResult | undefined;
    await act(async () => {
      result = await m.switcher.current("acc-gone");
    });

    expect(result).toBe("lost");
    expect(text()).toContain("scoped:acc-default");
    expect(m.navigateAfterSwitch).not.toHaveBeenCalled();
    expect(m.transitions.filter((id) => id !== null)).toEqual(["acc-default"]);
    expect(window.localStorage.getItem(STORED)).toBeNull();
  });

  it("treats an Account the server cannot find like a lost one", async () => {
    const m = await mount({ member: () => Promise.reject(refused(404)) });
    await until(scopedTo("acc-default"));
    let result: AccountSwitchResult | undefined;
    await act(async () => {
      result = await m.switcher.current("acc-deleted");
    });
    expect(result).toBe("lost");
    expect(text()).toContain("scoped:acc-default");
  });

  it("changes nothing when the Account is already the active one, and asks the server nothing", async () => {
    const m = await mount({ member: () => Promise.resolve({}) });
    await until(scopedTo("acc-default"));
    let result: AccountSwitchResult | undefined;
    await act(async () => {
      result = await m.switcher.current("acc-default");
    });
    expect(result).toBe("already");
    expect(m.checked).toEqual([]);
    expect(m.navigateAfterSwitch).not.toHaveBeenCalled();
  });

  it("reports an Account that could not be checked and stays where it is", async () => {
    const m = await mount({
      member: () =>
        Promise.reject(new AppError({ kind: "network", message: "Down." })),
    });
    await until(scopedTo("acc-default"));
    let result: AccountSwitchResult | undefined;
    await act(async () => {
      result = await m.switcher.current("acc-b");
    });
    expect(result).toBe("unavailable");
    expect(text()).toContain("scoped:acc-default");
    expect(window.localStorage.getItem(STORED)).toBeNull();
  });

  it("two quick switches keep only the last", async () => {
    const slow = deferred<unknown>();
    const m = await mount({
      member: (id) => (id === "acc-slow" ? slow.promise : Promise.resolve({})),
    });
    await until(scopedTo("acc-default"));

    const results: AccountSwitchResult[] = [];
    await act(async () => {
      const first = m.switcher.current("acc-slow");
      const second = m.switcher.current("acc-fast");
      results.push(await second);
      slow.resolve({});
      results.push(await first);
    });
    await until(scopedTo("acc-fast"));

    expect(results).toEqual(["switched", "superseded"]);
    expect(m.navigateAfterSwitch).toHaveBeenCalledTimes(1);
    expect(window.localStorage.getItem(STORED)).toBe("acc-fast");
  });

  it("opens in the chosen Account after a reload once the server confirms the membership", async () => {
    window.localStorage.setItem(STORED, "acc-b");
    const m = await mount({ member: () => Promise.resolve({}) });
    await until(scopedTo("acc-b"));
    expect(m.checked).toEqual(["acc-b"]);
    // The unverified choice never renders a tree of its own: the first one is already the chosen Account.
    expect(m.events).not.toContain("mount:acc-default");
    expect(m.navigateAfterSwitch).not.toHaveBeenCalled();
  });

  it("falls back to the default and forgets a stored choice the person lost", async () => {
    window.localStorage.setItem(STORED, "acc-lost");
    const m = await mount({ member: () => Promise.reject(refused(403)) });
    await until(scopedTo("acc-default"));
    expect(m.checked).toEqual(["acc-lost"]);
    expect(window.localStorage.getItem(STORED)).toBeNull();
    await settled();
    expect(text()).toContain("scoped:acc-default");
  });

  it("uses the default for now, and keeps the choice, when it cannot be checked", async () => {
    window.localStorage.setItem(STORED, "acc-b");
    await mount({
      member: () =>
        Promise.reject(new AppError({ kind: "network", message: "Down." })),
    });
    await until(scopedTo("acc-default"));
    expect(window.localStorage.getItem(STORED)).toBe("acc-b");
  });
});
