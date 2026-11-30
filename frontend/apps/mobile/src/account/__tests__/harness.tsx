import React, { type ReactElement } from "react";
import { act, create, type ReactTestInstance } from "react-test-renderer";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { ThemeProvider, ToastProvider } from "@notrelix/ui-mobile";
import { AccountServicesProvider } from "../account-services";

(
  globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }
).IS_REACT_ACT_ENVIRONMENT = true;

export type Node = ReactTestInstance;
export const NOW = new Date(2026, 10, 30, 18, 0).getTime();

export async function flush(times = 8): Promise<void> {
  for (let i = 0; i < times; i += 1) {
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve, 0));
    });
  }
}

export const endpoints = {
  auth: {
    bootstrap: "/auth/bootstrap",
    sessions: "/auth/sessions",
    sessionRevoke: (id: string) => `/auth/sessions/${id}/revoke`,
    sessionsRevokeOthers: "/auth/sessions/revoke-others",
    securitySummary: "/auth/security/summary",
    changePassword: "/auth/change-password",
    stepUpRequirement: "/auth/step-up/requirement",
    stepUpCompletePassword: "/auth/step-up/password",
    stepUpCompleteMfa: "/auth/step-up/mfa",
  },
  notifications: { preferences: "/profile/notification-preferences" },
};

export interface Call {
  readonly method: string;
  readonly url: string;
  readonly body: unknown;
}
type Handler = (call: Call) => unknown | Promise<unknown>;

export const httpError = (
  status: number,
  extra: Record<string, unknown> = {},
) => Object.assign(new Error(`HTTP ${status}`), { status, ...extra });

/** A client that answers from `routes["METHOD /path"]`; a thrown value is an HTTP refusal. */
export function fakeClient(routes: Record<string, unknown | Handler>) {
  const calls: Call[] = [];
  const run = async (method: string, url: string, body?: unknown) => {
    const call = { method, url, body };
    calls.push(call);
    const key = `${method} ${url.split("?")[0]}`;
    if (!(key in routes)) throw httpError(404);
    const reply = routes[key];
    const value =
      typeof reply === "function" ? await (reply as Handler)(call) : reply;
    if (value instanceof Error) throw value;
    return value;
  };
  const api = {
    get: (url: string) => run("GET", url),
    post: (url: string, body: unknown) => run("POST", url, body),
    patch: (url: string, body: unknown) => run("PATCH", url, body),
    put: (url: string, body: unknown) => run("PUT", url, body),
    delete: (url: string) => run("DELETE", url),
  };
  return { client: { api, endpoints }, calls };
}

export async function mount(
  ui: ReactElement,
  client: { api: unknown; endpoints: unknown },
) {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false, gcTime: Infinity } },
  });
  let renderer!: ReturnType<typeof create>;
  await act(async () => {
    renderer = create(
      <ThemeProvider initialPreference="lam">
        <ToastProvider>
          <QueryClientProvider client={queryClient}>
            <AccountServicesProvider client={client} scope="u1">
              {ui}
            </AccountServicesProvider>
          </QueryClientProvider>
        </ToastProvider>
      </ThemeProvider>,
    );
  });
  await flush();
  return { root: renderer.root };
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

/** Presses the first control whose label contains `fragment`. */
export async function pressLabelLike(
  root: Node,
  fragment: string,
): Promise<void> {
  const node = hosts(
    root,
    (p) =>
      typeof p.accessibilityLabel === "string" &&
      p.accessibilityLabel.includes(fragment) &&
      typeof p.onPress === "function",
  )[0];
  if (!node)
    throw new Error(`No pressable control labelled like "${fragment}"`);
  await act(async () => {
    (node.props.onPress as () => void)();
  });
  await flush();
}

export async function typeInto(
  root: Node,
  label: string,
  text: string,
): Promise<void> {
  const node = byLabel(root, label).find(
    (n) => typeof n.props.onChangeText === "function",
  );
  if (!node) throw new Error(`No input labelled "${label}"`);
  await act(async () => {
    (node.props.onChangeText as (t: string) => void)(text);
  });
}

export const isOn = (root: Node, label: string): boolean | undefined =>
  (
    byLabel(root, label)[0]?.props.accessibilityState as
      { checked?: boolean } | undefined
  )?.checked;

const rows = [
  "assigned",
  "mention",
  "approval",
  "overdue",
  "watching",
  "invitation",
  "digest",
].map((type) => ({ type, inApp: true, email: type === "digest" }));

export const prefsWire = (over: Record<string, unknown> = {}) => ({
  version: 3,
  rows,
  quietHours: { enabled: false, from: "21:00", to: "07:00", days: "weekdays" },
  ...over,
});

export const sessionsWire = [
  {
    id: "s1",
    status: 0,
    createdAt: new Date(2026, 10, 30, 9, 5).toISOString(),
    expiresAt: "2027-01-01T00:00:00Z",
    isCurrent: true,
    ipAddress: "10.0.0.1",
    userAgent: "Mozilla/5.0 (iPhone) Mobile Safari/604",
  },
  {
    id: "s2",
    status: 0,
    createdAt: new Date(2026, 10, 29, 16, 20).toISOString(),
    expiresAt: "2027-01-01T00:00:00Z",
    isCurrent: false,
    ipAddress: "10.0.0.2",
    userAgent: "Mozilla/5.0 (Windows NT 10.0) Chrome/120 Safari/537",
  },
  {
    id: "s3",
    status: 1,
    createdAt: "2026-10-01T00:00:00Z",
    expiresAt: "2027-01-01T00:00:00Z",
    isCurrent: false,
    ipAddress: null,
    userAgent: null,
  },
];

export const summaryWire = (over: Record<string, unknown> = {}) => ({
  serverTime: "2026-11-30T11:00:00Z",
  hasPasswordCredential: true,
  passwordChangedAt: new Date(2026, 10, 29, 10, 0).toISOString(),
  mfa: { isEnabled: false, recoveryCodesRemaining: 0 },
  activeSessionCount: 2,
  linkedProviders: [],
  ...over,
});
