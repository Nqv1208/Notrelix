import React, { type ReactElement } from "react";
import { act, create, type ReactTestInstance } from "react-test-renderer";
import { ThemeProvider, type ThemePreference } from "@notrelix/ui-mobile";

(
  globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }
).IS_REACT_ACT_ENVIRONMENT = true;

export type Node = ReactTestInstance;

export function render(ui: ReactElement, preference: ThemePreference = "lam") {
  let renderer!: ReturnType<typeof create>;
  act(() => {
    renderer = create(
      <ThemeProvider initialPreference={preference}>{ui}</ThemeProvider>,
    );
  });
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
    .map((c) => (typeof c === "string" ? c : textOf(c)))
    .join("");
}

export function styleOf(node: Node): Record<string, unknown> {
  const flat = (s: unknown): Record<string, unknown> =>
    Array.isArray(s)
      ? Object.assign({}, ...s.map(flat))
      : s && typeof s === "object"
        ? (s as Record<string, unknown>)
        : {};
  return flat(node.props.style);
}

export const press = async (node: Node, handler = "onPress") => {
  await act(async () => {
    (node.props[handler] as () => void)();
  });
};

export const type = async (node: Node, text: string) => {
  await act(async () => {
    (node.props.onChangeText as (t: string) => void)(text);
  });
};

/** The text input named `label` (the input, not its wrappers). */
export const input = (root: Node, label: string) =>
  root.findAll(
    (n) => n.type === "input" && n.props.accessibilityLabel === label,
  )[0]!;
