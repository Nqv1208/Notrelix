import { describe, expect, it } from "vitest";
import {
  initialSignInState,
  isPlausibleEmail,
  signInReducer,
  type SignInState,
} from "../sign-in-flow";
import { SignInError, createFakeSignInGateway } from "../sign-in-gateway";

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
    const ws = [{ id: "a", name: "A" }];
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
        workspaces: [{ id: "a", name: "A" }],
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

describe("fake gateway", () => {
  const gateway = createFakeSignInGateway(0);
  it("rejects a short password and the code 000000", async () => {
    await expect(gateway.signIn("a@b.co", "short")).rejects.toBeInstanceOf(
      SignInError,
    );
    await expect(
      gateway.verifyCode({ code: "000000", recovery: false }),
    ).rejects.toMatchObject({ failure: "invalid_code" });
  });
  it("accepts a good password and code", async () => {
    await expect(gateway.signIn("a@b.co", "longenough")).resolves.toMatchObject(
      { requiresCode: true },
    );
    await expect(
      gateway.verifyCode({ code: "123456", recovery: false }),
    ).resolves.toMatchObject({ workspaces: expect.any(Array) });
  });
});
