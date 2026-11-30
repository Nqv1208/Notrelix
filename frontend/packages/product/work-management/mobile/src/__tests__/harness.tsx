import React, { type ReactElement } from "react";
import { act, create, type ReactTestInstance } from "react-test-renderer";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { ThemeProvider, ToastProvider } from "@notrelix/ui-mobile";
import { WorkHostProvider } from "../host/work-host";
import {
  FAKE_NOW,
  FAKE_VIEWER,
  FAKE_WORKSPACE,
  createFakeWork,
  type FakeWork,
} from "../fixtures";

(
  globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }
).IS_REACT_ACT_ENVIRONMENT = true;

export type Node = ReactTestInstance;

/** Lets pending promises and query notifications settle inside `act`. */
export async function flush(times = 6): Promise<void> {
  for (let i = 0; i < times; i += 1) {
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve, 0));
    });
  }
}

export async function mountWork(
  ui: ReactElement,
  fake: FakeWork = createFakeWork(),
  preference: "lam" | "dem" = "lam",
  settle = true,
) {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false, gcTime: Infinity } },
  });
  const tree = (
    <ThemeProvider initialPreference={preference}>
      <ToastProvider>
        <QueryClientProvider client={queryClient}>
          <WorkHostProvider
            client={fake.client}
            services={fake.services}
            workspaceId={FAKE_WORKSPACE}
            viewer={FAKE_VIEWER}
            now={() => FAKE_NOW}
          >
            {ui}
          </WorkHostProvider>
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

export async function typeInto(node: Node, text: string): Promise<void> {
  await act(async () => {
    (node.props.onChangeText as (t: string) => void)(text);
  });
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
