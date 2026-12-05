import React, { type ReactElement } from "react";
import { act, create, type ReactTestInstance } from "react-test-renderer";
import { ThemeProvider, type ThemePreference } from "../theme/theme-provider";

(
  globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }
).IS_REACT_ACT_ENVIRONMENT = true;

export type Node = ReactTestInstance;

/** Renders under a ThemeProvider and returns the root instance. */
export function render(ui: ReactElement, preference: ThemePreference = "lam") {
  let renderer!: ReturnType<typeof create>;
  act(() => {
    renderer = create(
      <ThemeProvider initialPreference={preference}>{ui}</ThemeProvider>,
    );
  });
  return {
    root: renderer.root,
    rerender: (next: ReactElement) =>
      act(() => {
        renderer.update(
          <ThemeProvider initialPreference={preference}>{next}</ThemeProvider>,
        );
      }),
    unmount: () => act(() => renderer.unmount()),
  };
}

/** Host (string-typed) instances matching `match`: what a screen reader sees. */
export function hosts(
  root: Node,
  match: (props: Record<string, unknown>) => boolean,
): Node[] {
  return root.findAll((n) => typeof n.type === "string" && match(n.props));
}

export const byRole = (root: Node, role: string) =>
  hosts(root, (p) => p.accessibilityRole === role);

export const byLabel = (root: Node, label: string) =>
  hosts(root, (p) => p.accessibilityLabel === label);

/** All text drawn under `node`, concatenated. */
export function textOf(node: Node): string {
  return node.children
    .map((child) => (typeof child === "string" ? child : textOf(child)))
    .join("");
}

/** Style of a host node, flattened. */
export function styleOf(node: Node): Record<string, unknown> {
  const flat = (s: unknown): Record<string, unknown> =>
    Array.isArray(s)
      ? Object.assign({}, ...s.map(flat))
      : s && typeof s === "object"
        ? (s as Record<string, unknown>)
        : {};
  return flat(node.props.style);
}

export const press = (node: Node, handler = "onPress") =>
  act(() => {
    (node.props[handler] as () => void)();
  });
