import { useCallback, useEffect, useReducer, useRef } from "react";
import { hapticError } from "@notrelix/ui-mobile";
import {
  SignInError,
  type SignInFailure,
  type SignInGateway,
  type Workspace,
} from "./sign-in-gateway";

export type SignInStep = "email" | "password" | "code" | "workspaces";

export interface SignInState {
  readonly step: SignInStep;
  readonly email: string;
  readonly password: string;
  readonly code: string;
  /** The code step takes a recovery code instead of the 6-digit code. */
  readonly recovery: boolean;
  readonly error: SignInFailure | null;
  readonly loading: boolean;
  readonly workspaces: readonly Workspace[];
}

export const initialSignInState: SignInState = {
  step: "email",
  email: "",
  password: "",
  code: "",
  recovery: false,
  error: null,
  loading: false,
  workspaces: [],
};

export type SignInAction =
  | { type: "email"; value: string }
  | { type: "password"; value: string }
  | { type: "code"; value: string }
  | { type: "start" }
  | { type: "fail"; failure: SignInFailure }
  | { type: "identified" }
  | {
      type: "signedIn";
      requiresCode: boolean;
      workspaces: readonly Workspace[];
    }
  | { type: "verified"; workspaces: readonly Workspace[] }
  | { type: "changeEmail" }
  | { type: "toggleRecovery" };

export function signInReducer(
  state: SignInState,
  action: SignInAction,
): SignInState {
  switch (action.type) {
    case "email":
      return { ...state, email: action.value, error: null };
    case "password":
      return { ...state, password: action.value, error: null };
    case "code":
      return { ...state, code: action.value, error: null };
    case "start":
      return { ...state, loading: true, error: null };
    case "fail":
      return { ...state, loading: false, error: action.failure };
    case "identified":
      return { ...state, loading: false, step: "password" };
    case "signedIn":
      return action.requiresCode
        ? { ...state, loading: false, step: "code" }
        : {
            ...state,
            loading: false,
            step: "workspaces",
            workspaces: action.workspaces,
          };
    case "verified":
      return {
        ...state,
        loading: false,
        step: "workspaces",
        workspaces: action.workspaces,
      };
    case "changeEmail":
      return { ...initialSignInState, email: state.email };
    case "toggleRecovery":
      return { ...state, recovery: !state.recovery, code: "", error: null };
  }
}

/** Same address check the sign-in form of the web app starts with. */
export const isPlausibleEmail = (value: string) =>
  /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(value.trim());

export interface SignInFlow {
  readonly state: SignInState;
  readonly setEmail: (value: string) => void;
  readonly setPassword: (value: string) => void;
  readonly setCode: (value: string) => void;
  /** Runs the current step. `code` lets the code field submit what it just completed. */
  readonly submit: (code?: string) => void;
  readonly changeEmail: () => void;
  readonly toggleRecovery: () => void;
}

export function useSignInFlow(gateway: SignInGateway): SignInFlow {
  const [state, dispatch] = useReducer(signInReducer, initialSignInState);
  const latest = useRef(state);
  latest.current = state;

  // A rejected step gets a light error haptic.
  useEffect(() => {
    if (state.error) hapticError();
  }, [state.error]);

  const run = useCallback(async (step: () => Promise<void>) => {
    dispatch({ type: "start" });
    try {
      await step();
    } catch (error) {
      dispatch({
        type: "fail",
        failure: error instanceof SignInError ? error.failure : "network",
      });
    }
  }, []);

  const submit = useCallback(
    (codeOverride?: string) => {
      const s = latest.current;
      if (s.loading) return;
      if (s.step === "email") {
        if (!isPlausibleEmail(s.email)) {
          dispatch({ type: "fail", failure: "invalid_email" });
          return;
        }
        void run(async () => {
          await gateway.identify(s.email.trim());
          dispatch({ type: "identified" });
        });
      } else if (s.step === "password") {
        if (!s.password) {
          dispatch({ type: "fail", failure: "invalid_credentials" });
          return;
        }
        void run(async () => {
          const result = await gateway.signIn(s.email.trim(), s.password);
          dispatch({ type: "signedIn", ...result });
        });
      } else if (s.step === "code") {
        const code = codeOverride ?? s.code;
        if (!code) {
          dispatch({ type: "fail", failure: "invalid_code" });
          return;
        }
        void run(async () => {
          const result = await gateway.verifyCode({
            code,
            recovery: s.recovery,
          });
          dispatch({ type: "verified", ...result });
        });
      }
    },
    [gateway, run],
  );

  return {
    state,
    setEmail: useCallback((value) => dispatch({ type: "email", value }), []),
    setPassword: useCallback(
      (value) => dispatch({ type: "password", value }),
      [],
    ),
    setCode: useCallback((value) => dispatch({ type: "code", value }), []),
    submit,
    changeEmail: useCallback(() => dispatch({ type: "changeEmail" }), []),
    toggleRecovery: useCallback(() => dispatch({ type: "toggleRecovery" }), []),
  };
}
