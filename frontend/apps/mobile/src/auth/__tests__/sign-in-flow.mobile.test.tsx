import React from "react";
import { act, create } from "react-test-renderer";
import { describe, expect, it } from "vitest";
import {
  initialSignInState,
  isPlausibleEmail,
  signInReducer,
  useSignInFlow,
  type SignInFlow,
  type SignInState,
} from "../sign-in-flow";
import { SignInError } from "../sign-in-gateway";
import { createFakeGateway } from "../../dev/fake-sign-in-gateway";
import "./render";

const reduce = (
  state: SignInState,
  ...actions: Parameters<typeof signInReducer>[1][]
) => actions.reduce(signInReducer, state);

describe("sign-in reducer", () => {
  it("starts on the email step", () => {
    expect(initialSignInState.step).toBe("email");
    expect(initialSignInState.loading).toBe(false);
  });

  it("moves email to password to code to workspaces", () => {
    const ws = [{ id: "a", name: "A", memberCount: 3 }];
    let s = reduce(
      initialSignInState,
      { type: "email", value: "a@b.co" },
      { type: "start" },
    );
    expect(s.loading).toBe(true);
    s = reduce(s, { type: "identified" });
    expect(s).toMatchObject({ step: "password", loading: false });
    s = reduce(s, { type: "signedIn", requiresCode: true, workspaces: ws });
    expect(s.step).toBe("code");
    s = reduce(s, { type: "verified", workspaces: ws });
    expect(s).toMatchObject({ step: "workspaces", workspaces: ws });
  });

  it("skips the code when none is required", () => {
    const s = reduce(
      { ...initialSignInState, step: "password" },
      {
        type: "signedIn",
        requiresCode: false,
        workspaces: [{ id: "a", name: "A", memberCount: null }],
      },
    );
    expect(s.step).toBe("workspaces");
  });

  it("keeps the step on failure and clears the error when the user edits", () => {
    let s = reduce(
      { ...initialSignInState, step: "password" },
      { type: "start" },
      { type: "fail", failure: "invalid_credentials" },
    );
    expect(s).toMatchObject({
      step: "password",
      loading: false,
      error: "invalid_credentials",
    });
    s = reduce(s, { type: "password", value: "x" });
    expect(s.error).toBeNull();
  });

  it("changes the email by going back and keeping only the address", () => {
    const s = reduce(
      {
        ...initialSignInState,
        step: "code",
        email: "a@b.co",
        password: "secret",
        code: "12",
      },
      { type: "changeEmail" },
    );
    expect(s).toMatchObject({
      step: "email",
      email: "a@b.co",
      password: "",
      code: "",
    });
  });

  it("toggles recovery mode and clears the code", () => {
    const s = reduce(
      { ...initialSignInState, step: "code", code: "123" },
      { type: "toggleRecovery" },
    );
    expect(s).toMatchObject({ recovery: true, code: "" });
  });

  it("checks email shape", () => {
    expect(isPlausibleEmail("an@congty.vn")).toBe(true);
    expect(isPlausibleEmail("  an@congty.vn ")).toBe(true);
    expect(isPlausibleEmail("an@congty")).toBe(false);
    expect(isPlausibleEmail("")).toBe(false);
  });
});

describe("sign-in reducer: back and forgot", () => {
  it("back from the password returns to the email and drops the password", () => {
    const s = reduce(
      {
        ...initialSignInState,
        step: "password",
        email: "a@b.co",
        password: "x",
      },
      { type: "back" },
    );
    expect(s).toMatchObject({ step: "email", email: "a@b.co", password: "" });
  });

  it("back from the code returns to the password and leaves recovery mode", () => {
    const s = reduce(
      { ...initialSignInState, step: "code", recovery: true, code: "ABC" },
      { type: "back" },
    );
    expect(s).toMatchObject({ step: "password", recovery: false, code: "" });
  });

  it("forgot opens from the password and goes back to it", () => {
    let s = reduce(
      { ...initialSignInState, step: "password" },
      { type: "forgot" },
    );
    expect(s).toMatchObject({ step: "forgot", forgotSent: false });
    s = reduce(s, { type: "start" }, { type: "forgotSent" });
    expect(s).toMatchObject({ forgotSent: true, loading: false });
    s = reduce(s, { type: "back" });
    expect(s).toMatchObject({ step: "password", forgotSent: false });
  });
});

describe("useSignInFlow", () => {
  function setup(gateway = createFakeGateway()) {
    let flow!: SignInFlow;
    function Probe() {
      flow = useSignInFlow(gateway);
      return null;
    }
    let renderer!: ReturnType<typeof create>;
    act(() => {
      renderer = create(<Probe />);
    });
    return {
      gateway,
      get flow() {
        return flow;
      },
      renderer,
    };
  }
  const run = async (fn: () => void) => act(async () => fn());

  it("walks email, password, code, workspaces against the gateway", async () => {
    const h = setup();
    await run(() => h.flow.setEmail("an@congty.vn"));
    await run(() => h.flow.submit());
    expect(h.flow.state.step).toBe("password");
    await run(() => h.flow.setPassword("matkhau-dai"));
    await run(() => h.flow.submit());
    expect(h.flow.state.step).toBe("code");
    await run(() => h.flow.submit("123456"));
    expect(h.flow.state).toMatchObject({ step: "workspaces" });
    expect(h.flow.state.workspaces).toHaveLength(2);
    expect(h.gateway.calls).toEqual([
      "identify:an@congty.vn",
      "signIn:an@congty.vn",
      "verify:123456:false",
    ]);
  });

  it("a wrong password stays on the password step with the failure", async () => {
    const h = setup();
    await run(() => h.flow.setEmail("an@congty.vn"));
    await run(() => h.flow.submit());
    await run(() => h.flow.setPassword("short"));
    await run(() => h.flow.submit());
    expect(h.flow.state).toMatchObject({
      step: "password",
      error: "invalid_credentials",
    });
  });

  it("an expired second-step challenge goes back to the password with the failure shown", async () => {
    const gateway = createFakeGateway();
    gateway.verifyCode = async () => {
      throw new SignInError("challenge_expired");
    };
    const h = setup(gateway);
    await run(() => h.flow.setEmail("an@congty.vn"));
    await run(() => h.flow.submit());
    await run(() => h.flow.setPassword("matkhau-dai"));
    await run(() => h.flow.submit());
    await run(() => h.flow.submit("123456"));
    expect(h.flow.state).toMatchObject({
      step: "password",
      error: "challenge_expired",
    });
  });

  it("sends the reset link, then confirms it", async () => {
    const h = setup();
    await run(() => h.flow.setEmail("an@congty.vn"));
    await run(() => h.flow.forgot());
    await run(() => h.flow.submit());
    expect(h.gateway.calls).toContain("forgot:an@congty.vn");
    expect(h.flow.state.forgotSent).toBe(true);
  });

  it("another account ends the session and starts over", async () => {
    const h = setup();
    await run(() => h.flow.setEmail("an@congty.vn"));
    await run(() => h.flow.useAnotherAccount());
    expect(h.gateway.calls).toContain("signOut");
    expect(h.flow.state).toEqual(initialSignInState);
  });
});
