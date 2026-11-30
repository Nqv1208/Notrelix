import React, { type ReactElement } from "react";
import { act, create, type ReactTestInstance } from "react-test-renderer";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { ThemeProvider, ToastProvider } from "@notrelix/ui-mobile";
import { ChatHostProvider } from "../host/chat-host";
import {
  FAKE_NOW,
  FAKE_VIEWER,
  FAKE_WORKSPACE,
  PEOPLE,
  createFakeChat,
  createFakeRealtime,
  type FakeChat,
} from "../fixtures/fake-chat";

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

export interface MountOptions {
  readonly fake?: FakeChat;
  readonly preference?: "lam" | "dem";
  readonly settle?: boolean;
  readonly realtime?: boolean;
  readonly copyText?: (text: string) => void;
  readonly pickFiles?: () => Promise<readonly File[]>;
}

export async function mountChat(ui: ReactElement, options: MountOptions = {}) {
  const fake = options.fake ?? createFakeChat();
  const live = createFakeRealtime();
  const queryClient = new QueryClient({
    defaultOptions: {
      queries: { retry: false, gcTime: Infinity },
      mutations: { retry: false },
    },
  });
  const tree = (
    <ThemeProvider initialPreference={options.preference ?? "lam"}>
      <ToastProvider>
        <QueryClientProvider client={queryClient}>
          <ChatHostProvider
            client={{ api: fake.api, endpoints: fake.endpoints }}
            workspaceId={FAKE_WORKSPACE}
            viewer={FAKE_VIEWER}
            people={PEOPLE}
            realtime={options.realtime === false ? undefined : live.realtime}
            now={() => FAKE_NOW}
            copyText={options.copyText}
            pickFiles={options.pickFiles}
            lifecycle={{ onHidden: () => () => {} }}
          >
            {ui}
          </ChatHostProvider>
        </QueryClientProvider>
      </ToastProvider>
    </ThemeProvider>
  );
  let renderer!: ReturnType<typeof create>;
  await act(async () => {
    renderer = create(tree);
  });
  if (options.settle !== false) await flush();
  return {
    root: renderer.root,
    fake,
    live,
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

/** Presses the first control with this accessibility label that can be pressed. */
export async function pressLabel(root: Node, label: string): Promise<void> {
  const node = byLabel(root, label).find(
    (n) => typeof n.props.onPress === "function",
  );
  if (!node) throw new Error(`No pressable control labelled "${label}"`);
  await press(node);
}

export async function typeInto(node: Node, text: string, caret = text.length) {
  await act(async () => {
    (node.props.onChangeText as (t: string) => void)(text);
    (node.props.onSelectionChange as (e: unknown) => void)?.({
      nativeEvent: { selection: { start: caret, end: caret } },
    });
  });
  await flush(2);
}
