import React, { type ReactElement, type ReactNode } from "react";
import { act, create } from "react-test-renderer";

export interface Seen {
  readonly type: string;
  readonly props: Record<string, unknown>;
  readonly children: (Seen | string)[];
}

(
  globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }
).IS_REACT_ACT_ENVIRONMENT = true;

type Json = {
  type: string;
  props: Record<string, unknown>;
  children: (Json | string)[] | null;
};

function toSeen(node: Json | string): Seen | string {
  if (typeof node === "string") return node;
  return {
    type: node.type,
    props: node.props,
    children: (node.children ?? []).map(toSeen),
  };
}

/**
 * Renders a React element tree with the test renderer (hooks and context work,
 * so themed components render under their default theme) and returns the host
 * elements (View, Text, ...) it produced.
 */
export function expand(node: ReactNode): (Seen | string)[] {
  let renderer!: ReturnType<typeof create>;
  act(() => {
    renderer = create(node as ReactElement);
  });
  const json = renderer.toJSON() as Json | Json[] | string | null;
  renderer.unmount();
  if (json === null) return [];
  return (Array.isArray(json) ? json : [json]).map(toSeen);
}

export function textOf(nodes: readonly (Seen | string)[]): string {
  return nodes
    .map((n) => (typeof n === "string" ? n : textOf(n.children)))
    .join("");
}

export function findAll(
  nodes: readonly (Seen | string)[],
  match: (seen: Seen) => boolean,
): Seen[] {
  return nodes.flatMap((n) =>
    typeof n === "string"
      ? []
      : [...(match(n) ? [n] : []), ...findAll(n.children, match)],
  );
}

export const h = React.createElement;
