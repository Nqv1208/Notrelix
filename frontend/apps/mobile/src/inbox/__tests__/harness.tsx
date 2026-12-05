import React, { type ReactElement } from "react";
import { act, create, type ReactTestInstance } from "react-test-renderer";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { AccountScopeProvider } from "@notrelix/query";
import {
  MobileRuntimeProvider,
  type MobileRuntime,
} from "@notrelix/runtime-mobile";
import { ThemeProvider, ToastProvider } from "@notrelix/ui-mobile";
import { WorkHostProvider } from "@notrelix/work-management-mobile";
import {
  FAKE_ACCOUNT,
  FAKE_NOW,
  FAKE_VIEWER,
  FAKE_WORKSPACE,
  createFakeInbox,
  type FakeInbox,
} from "../fixtures/fake-inbox";

(
  globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }
).IS_REACT_ACT_ENVIRONMENT = true;

export type Node = ReactTestInstance;

/** Lets pending promises and query notifications settle inside `act`. */
export async function flush(times = 8): Promise<void> {
  for (let i = 0; i < times; i += 1) {
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve, 0));
    });
  }
}

export async function mountInbox(
  ui: ReactElement,
  fake: FakeInbox = createFakeInbox(),
  options: { preference?: "lam" | "dem"; settle?: boolean; now?: number } = {},
) {
  const { preference = "lam", settle = true, now = FAKE_NOW } = options;
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false, gcTime: Infinity } },
  });
  const runtime = { realtime: fake.realtime } as unknown as MobileRuntime;
  const tree = (
    <ThemeProvider initialPreference={preference}>
      <ToastProvider>
        <QueryClientProvider client={queryClient}>
          <AccountScopeProvider accountId={FAKE_ACCOUNT}>
            <MobileRuntimeProvider runtime={runtime}>
              <WorkHostProvider
                client={fake.client}
                workspaceId={FAKE_WORKSPACE}
                viewer={FAKE_VIEWER}
                now={() => now}
              >
                {ui}
              </WorkHostProvider>
            </MobileRuntimeProvider>
          </AccountScopeProvider>
        </QueryClientProvider>
      </ToastProvider>
    </ThemeProvider>
  );
  let renderer!: ReturnType<typeof create>;
  await act(async () => {
    renderer = create(tree);
  });
  if (settle) await flush();
  return {
    root: renderer.root,
    fake,
    queryClient,
    unmount: () => act(() => renderer.unmount()),
  };
}

export const hosts = (
  root: Node,
  match: (p: Record<string, unknown>) => boolean,
) => root.findAll((n) => typeof n.type === "string" && match(n.props));

export const byLabel = (root: Node, label: string) =>
  hosts(root, (p) => p.accessibilityLabel === label);

/** Controls whose label starts with `prefix` (rows carry their sentence in the label). */
export const byLabelStart = (root: Node, prefix: string) =>
  hosts(
    root,
    (p) =>
      typeof p.accessibilityLabel === "string" &&
      p.accessibilityLabel.startsWith(prefix),
  );

export const byRole = (root: Node, role: string) =>
  hosts(root, (p) => p.accessibilityRole === role);

export function textOf(node: Node): string {
  return node.children
    .map((child) => (typeof child === "string" ? child : textOf(child)))
    .join("");
}

export const allText = (root: Node) => textOf(root);

export async function press(node: Node, handler = "onPress"): Promise<void> {
  await act(async () => {
    (node.props[handler] as () => void)();
  });
  await flush();
}

/** Presses the first control with this accessibility label that can be pressed. */
export async function pressLabel(
  root: Node,
  label: string,
  last = false,
): Promise<void> {
  const nodes = byLabel(root, label).filter(
    (n) => typeof n.props.onPress === "function",
  );
  const node = last ? nodes.at(-1) : nodes[0];
  if (!node) throw new Error(`No pressable control labelled "${label}"`);
  await press(node);
}
