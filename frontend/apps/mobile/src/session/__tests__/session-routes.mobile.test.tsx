import React from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { SessionSnapshot } from "@notrelix/runtime-mobile";
import { routeForSession } from "../session-gate";
import { webFlowUrl } from "../../auth/web-flows";
import { render, textOf, type Node } from "../../auth/__tests__/render";

const state = vi.hoisted(() => ({
  session: {
    status: "restoring",
    reason: null,
    user: null,
    generation: "0",
  } as SessionSnapshot,
}));

vi.mock("expo-router", () => ({
  Redirect: ({ href }: { href: string }) =>
    React.createElement("redirect", { href }),
  Stack: () => React.createElement("stack"),
}));
vi.mock("expo-web-browser", () => ({ openBrowserAsync: vi.fn() }));
vi.mock("../use-session", () => ({ useSession: () => state.session }));

const withStatus = (status: SessionSnapshot["status"]) => {
  state.session = { ...state.session, status };
};
const hostOf = (root: Node, tag: string) => root.findAll((n) => n.type === tag);

beforeEach(() => withStatus("restoring"));

describe("session gate", () => {
  it("routes by session status", () => {
    expect(routeForSession({ status: "restoring" })).toBe("bootstrap");
    expect(routeForSession({ status: "signedOut" })).toBe("auth");
    expect(routeForSession({ status: "signedIn" })).toBe("app");
  });
});

describe("bootstrap route", () => {
  it("shows the full-screen loader while the session restores", async () => {
    const { default: Bootstrap } = await import("../../../app/index");
    const { root } = render(<Bootstrap />);
    expect(textOf(root as never)).toContain("Đang mở Notrelix");
    expect(hostOf(root, "redirect")).toHaveLength(0);
  });

  it("sends a signed-out person to sign-in and a signed-in one into the app", async () => {
    const { default: Bootstrap } = await import("../../../app/index");
    withStatus("signedOut");
    expect(hostOf(render(<Bootstrap />).root, "redirect")[0]!.props.href).toBe(
      "/sign-in",
    );
    withStatus("signedIn");
    expect(hostOf(render(<Bootstrap />).root, "redirect")[0]!.props.href).toBe(
      "/workspaces",
    );
  });
});

describe("(app) guard", () => {
  it("waits on the loader, redirects a signed-out person, lets a signed-in one through", async () => {
    const { default: Guard } = await import("../../../app/(app)/_layout");
    expect(textOf(render(<Guard />).root as never)).toContain(
      "Đang mở Notrelix",
    );

    withStatus("signedOut");
    expect(hostOf(render(<Guard />).root, "redirect")[0]!.props.href).toBe(
      "/sign-in",
    );

    withStatus("signedIn");
    const ui = render(<Guard />);
    expect(hostOf(ui.root, "redirect")).toHaveLength(0);
    expect(hostOf(ui.root, "stack")).toHaveLength(1);
  });

  it("an expired session is sent back to sign-in like a signed-out one", async () => {
    const { default: Guard } = await import("../../../app/(app)/_layout");
    state.session = {
      status: "signedOut",
      reason: "expired",
      user: null,
      generation: "3",
    };
    expect(hostOf(render(<Guard />).root, "redirect")[0]!.props.href).toBe(
      "/sign-in",
    );
  });
});

describe("web flows", () => {
  const origins = {
    apiUrl: "https://api.notrelix.test/api/v1/",
    appUrl: "https://app.notrelix.test/",
  };
  it("opens the provider redirect on the API and the rest on the web app", () => {
    expect(webFlowUrl("google", origins)).toBe(
      "https://api.notrelix.test/api/v1/auth/oauth/google/start",
    );
    expect(webFlowUrl("apple", origins)).toBe(
      "https://api.notrelix.test/api/v1/auth/oauth/apple/start",
    );
    expect(webFlowUrl("sign-up", origins)).toBe(
      "https://app.notrelix.test/sign-up",
    );
    expect(webFlowUrl("sso", origins)).toBe(
      "https://app.notrelix.test/sign-in",
    );
  });
});
