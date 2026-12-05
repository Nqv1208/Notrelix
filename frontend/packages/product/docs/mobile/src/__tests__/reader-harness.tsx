import React, { type ReactElement } from "react";
import { act, create, type ReactTestInstance } from "react-test-renderer";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { ThemeProvider } from "@notrelix/ui-mobile";
import { endpoints, type NotrelixClient } from "@notrelix/contracts";
import { DocsHostProvider } from "../host/docs-host";

(
  globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }
).IS_REACT_ACT_ENVIRONMENT = true;

export type Node = ReactTestInstance;

export const NOW = new Date(2026, 10, 30, 18, 0).getTime();
export const WORKSPACE = "ws-1";

export async function flush(times = 8): Promise<void> {
  for (let i = 0; i < times; i += 1) {
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve, 0));
    });
  }
}

type Reply = unknown | ((url: string) => unknown);

/** A client whose GETs answer from a url-prefix table; a thrown `{status}` is an HTTP refusal. */
export function fakeClient(routes: Record<string, Reply>) {
  const seen: string[] = [];
  const get = async (url: string) => {
    seen.push(url);
    const key = Object.keys(routes)
      .sort((a, b) => b.length - a.length)
      .find((prefix) => url.startsWith(prefix));
    if (key === undefined) throw Object.assign(new Error(url), { status: 404 });
    const reply = routes[key];
    const value =
      typeof reply === "function"
        ? (reply as (u: string) => unknown)(url)
        : reply;
    if (value instanceof Error) throw value;
    return value;
  };
  const client = { api: { get }, endpoints } as unknown as NotrelixClient;
  return { client, seen };
}

export const httpError = (status: number) =>
  Object.assign(new Error(`HTTP ${status}`), { status });

export async function mount(ui: ReactElement, client: NotrelixClient) {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false, gcTime: Infinity } },
  });
  let renderer!: ReturnType<typeof create>;
  await act(async () => {
    renderer = create(
      <ThemeProvider initialPreference="lam">
        <QueryClientProvider client={queryClient}>
          <DocsHostProvider
            client={client}
            workspaceId={WORKSPACE}
            now={() => NOW}
          >
            {ui}
          </DocsHostProvider>
        </QueryClientProvider>
      </ThemeProvider>,
    );
  });
  await flush();
  return { root: renderer.root, unmount: () => act(() => renderer.unmount()) };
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

export async function pressLabel(root: Node, label: string): Promise<void> {
  const node = byLabel(root, label).find(
    (n) => typeof n.props.onPress === "function",
  );
  if (!node) throw new Error(`No pressable control labelled "${label}"`);
  await act(async () => {
    (node.props.onPress as () => void)();
  });
  await flush();
}

const text = (t: string) => ({ v: 1, runs: [{ text: t, marks: [] }] });

export const pageDto = (over: Record<string, unknown> = {}) => ({
  id: "p1",
  workspaceId: WORKSPACE,
  title: "Quy trình nhập hoá đơn đầu vào",
  createdAt: new Date(2026, 10, 1, 9, 0).toISOString(),
  updatedAt: new Date(2026, 10, 29, 16, 20).toISOString(),
  spaceId: "sp1",
  people: [{ id: "u1", name: "Lý Thu Trang" }],
  ...over,
});

export const blockDtos = [
  {
    id: "b1",
    pageId: "p1",
    type: "Text",
    content: text("Mở đầu."),
    properties: {},
    position: "a",
    version: 1,
    createdAt: "2026-11-01T00:00:00Z",
  },
  {
    id: "b2",
    pageId: "p1",
    type: "Heading2",
    content: text("1. Tiếp nhận hoá đơn"),
    properties: {},
    position: "b",
    version: 1,
    createdAt: "2026-11-01T00:00:00Z",
  },
  {
    id: "b3",
    pageId: "p1",
    type: "Text",
    content: text("Nhận hoá đơn qua email."),
    properties: {},
    position: "c",
    version: 1,
    createdAt: "2026-11-01T00:00:00Z",
  },
  {
    id: "b4",
    pageId: "p1",
    type: "Heading2",
    content: text("2. Thời hạn xử lý"),
    properties: {},
    position: "d",
    version: 1,
    createdAt: "2026-11-01T00:00:00Z",
  },
];

export const commentDtos = [
  {
    id: "c1",
    userId: "u1",
    contentMd: "Cần bổ sung mẫu hoá đơn.",
    createdAt: new Date(2026, 10, 29, 10, 0).toISOString(),
    isEdited: false,
    version: 1,
    resolvedAt: null,
    reactions: [{ emoji: "👍", count: 2, reactedByMe: true, users: [] }],
  },
  {
    id: "c2",
    userId: "u2",
    contentMd: "Đã thêm.",
    createdAt: new Date(2026, 10, 29, 11, 0).toISOString(),
    isEdited: false,
    version: 1,
    parentCommentId: "c1",
  },
  {
    id: "c3",
    userId: "u1",
    contentMd: "Xong mục 2.",
    createdAt: new Date(2026, 10, 28, 9, 0).toISOString(),
    isEdited: false,
    version: 1,
    resolvedAt: "2026-11-28T10:00:00Z",
  },
];

export function happyRoutes(overrides: Record<string, Reply> = {}) {
  return {
    "/pages/p1/breadcrumb": [{ id: "root", title: "Quy trình" }],
    "/pages/p1/blocks": { items: blockDtos, nextCursor: null },
    "/pages/p1/comments/page": { items: commentDtos, nextCursor: null },
    "/pages/p1": pageDto(),
    [`/workspaces/${WORKSPACE}/pages`]: {
      items: [
        pageDto({ id: "root", title: "Quy trình", parentId: null }),
        pageDto({ id: "p1", parentId: "root" }),
        pageDto({ id: "p2", title: "Báo cáo tháng", parentId: "root" }),
      ],
      nextCursor: null,
    },
    ...overrides,
  };
}
