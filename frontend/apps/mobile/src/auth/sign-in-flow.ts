import { useCallback, useEffect, useReducer, useRef } from "react";
import { hapticError } from "@notrelix/ui-mobile";
import {
  SignInError,
  type SignInFailure,
  type SignInGateway,
  type SignInProvider,
  type Workspace,
} from "./sign-in-gateway";

export type SignInStep =
  "email" | "password" | "code" | "forgot" | "workspaces";

export interface SignInState {
  readonly step: SignInStep;
  readonly email: string;
  readonly password: string;
  readonly code: string;
  /** The code step takes a recovery code instead of the 6-digit code. */
  readonly recovery: boolean;
  readonly error: SignInFailure | null;
  readonly loading: boolean;
  /** The provider whose browser sign-in is under way (loading too). */
  readonly provider: SignInProvider | null;
  /** The second step follows a provider sign-in: going back returns to the email, there is no password. */
  readonly viaProvider: boolean;
  /** The reset link was requested: the forgot step shows its confirmation. */
  readonly forgotSent: boolean;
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
  provider: null,
  viaProvider: false,
  forgotSent: false,
  workspaces: [],
};

export type SignInAction =
  | { type: "email"; value: string }
  | { type: "password"; value: string }
  | { type: "code"; value: string }
  | { type: "start"; provider?: SignInProvider }
  /** The browser was closed without finishing. */
  | { type: "idle" }
  | { type: "fail"; failure: SignInFailure }
  | { type: "identified" }
  | {
      type: "signedIn";
      requiresCode: boolean;
      workspaces: readonly Workspace[];
      provider?: SignInProvider;
    }
  | { type: "verified"; workspaces: readonly Workspace[] }
  | { type: "changeEmail" }
  | { type: "back" }
  | { type: "forgot" }
  | { type: "forgotSent" }
  | { type: "reset" }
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
      return {
        ...state,
        loading: true,
        provider: action.provider ?? null,
        error: null,
      };
    case "idle":
      return { ...state, loading: false, provider: null };
    case "fail":
      return {
        ...state,
        loading: false,
        provider: null,
        error: action.failure,
      };
    case "identified":
      return { ...state, loading: false, step: "password" };
    case "signedIn":
      return action.requiresCode
        ? {
            ...state,
            loading: false,
            provider: null,
            step: "code",
            viaProvider: action.provider !== undefined,
          }
        : {
            ...state,
            loading: false,
            provider: null,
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
    case "back":
      // From the second step back to the password, from the password back to the email.
      return state.step === "code" && state.viaProvider
        ? {
            ...state,
            step: "email",
            code: "",
            recovery: false,
            viaProvider: false,
            error: null,
          }
        : state.step === "code"
          ? {
              ...state,
              step: "password",
              code: "",
              recovery: false,
              error: null,
            }
          : state.step === "forgot"
            ? { ...state, step: "password", forgotSent: false, error: null }
            : { ...state, step: "email", password: "", error: null };
    case "forgot":
      return { ...state, step: "forgot", forgotSent: false, error: null };
    case "forgotSent":
      return { ...state, loading: false, forgotSent: true };
    case "reset":
      return initialSignInState;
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
  /** Signs in through the browser with GitHub, Google, Microsoft or (with the email typed) the company's provider. */
  readonly signInWithProvider: (provider: SignInProvider) => void;
  readonly changeEmail: () => void;
  readonly back: () => void;
  readonly forgot: () => void;
  /** Ends the session this sign-in opened and starts over at the email. */
  readonly useAnotherAccount: () => void;
  readonly toggleRecovery: () => void;
}

export function useSignInFlow(
  gateway: SignInGateway,
  initial: Partial<SignInState> = {},
): SignInFlow {
  const [state, dispatch] = useReducer(signInReducer, {
    ...initialSignInState,
    ...initial,
  });
  const latest = useRef(state);
  latest.current = state;

  // A rejected step gets a light error haptic.
  useEffect(() => {
    if (state.error) hapticError();
  }, [state.error]);

  const run = useCallback(
    async (step: () => Promise<void>, provider?: SignInProvider) => {
      dispatch({ type: "start", provider });
      try {
        await step();
      } catch (error) {
        const failure =
          error instanceof SignInError ? error.failure : ("network" as const);
        // The challenge is gone: the password has to go first again.
        if (failure === "challenge_expired") dispatch({ type: "back" });
        dispatch({ type: "fail", failure });
      }
    },
    [],
  );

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
      } else if (s.step === "forgot") {
        if (s.forgotSent) {
          dispatch({ type: "back" });
          return;
        }
        if (!isPlausibleEmail(s.email)) {
          dispatch({ type: "fail", failure: "invalid_email" });
          return;
        }
        void run(async () => {
          await gateway.forgotPassword(s.email.trim());
          dispatch({ type: "forgotSent" });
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

  const signInWithProvider = useCallback(
    (provider: SignInProvider) => {
      const s = latest.current;
      if (s.loading || s.step !== "email") return;
      if (provider === "sso" && !isPlausibleEmail(s.email)) {
        dispatch({ type: "fail", failure: "invalid_email" });
        return;
      }
      void run(async () => {
        const result = await gateway.signInWithProvider(
          provider,
          s.email.trim(),
        );
        dispatch(
          result ? { type: "signedIn", ...result, provider } : { type: "idle" },
        );
      }, provider);
    },
    [gateway, run],
  );

  return {
    state,
    signInWithProvider,
    setEmail: useCallback((value) => dispatch({ type: "email", value }), []),
    setPassword: useCallback(
      (value) => dispatch({ type: "password", value }),
      [],
    ),
    setCode: useCallback((value) => dispatch({ type: "code", value }), []),
    submit,
    changeEmail: useCallback(() => dispatch({ type: "changeEmail" }), []),
    back: useCallback(() => dispatch({ type: "back" }), []),
    forgot: useCallback(() => dispatch({ type: "forgot" }), []),
    useAnotherAccount: useCallback(() => {
      void gateway.signOut().catch(() => {});
      dispatch({ type: "reset" });
    }, [gateway]),
    toggleRecovery: useCallback(() => dispatch({ type: "toggleRecovery" }), []),
  };
}
