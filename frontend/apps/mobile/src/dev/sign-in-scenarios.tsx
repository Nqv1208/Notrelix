import React from "react";
import type { SignInState } from "../auth/sign-in-flow";
import { SignInScreen } from "../auth/sign-in-screen";
import { WORKSPACES, createFakeGateway } from "./fake-sign-in-gateway";

const EMAIL = "ha.nguyen@minhan.vn";
const password = { step: "password", email: EMAIL } as const;

/** Every state of the sign-in screens, for screenshots (dev routes only). */
export const SIGN_IN_SCENARIOS: Record<string, Partial<SignInState>> = {
  email: {},
  "email-filled": { email: EMAIL },
  "email-error": { email: "ha.nguyen@minhan", error: "invalid_email" },
  "email-offline": { email: EMAIL, error: "network" },
  "provider-waiting": { email: "", loading: true, provider: "github" },
  "provider-denied": { error: "provider:providerDenied" },
  "provider-not-linked": { error: "provider:providerNotLinked" },
  password: { ...password },
  "password-filled": { ...password, password: "matkhau-an-toan" },
  busy: { ...password, password: "matkhau-an-toan", loading: true },
  "wrong-password": {
    ...password,
    password: "sai-roi",
    error: "invalid_credentials",
  },
  locked: { ...password, password: "sai-roi", error: "locked" },
  offline: { ...password, password: "matkhau-an-toan", error: "network" },
  code: { step: "code", email: EMAIL },
  "code-filled": { step: "code", email: EMAIL, code: "4821" },
  "code-error": {
    step: "code",
    email: EMAIL,
    code: "000000",
    error: "invalid_code",
  },
  recovery: { step: "code", email: EMAIL, recovery: true },
  forgot: { step: "forgot", email: EMAIL },
  "forgot-sent": { step: "forgot", email: EMAIL, forgotSent: true },
  workspaces: {
    step: "workspaces",
    email: EMAIL,
    workspaces: [
      ...WORKSPACES,
      { id: "ws-bp", name: "Công ty Bình Phát", memberCount: 12 },
    ],
  },
};

export function SignInScenario({
  name,
}: {
  readonly name: string;
}): React.ReactNode {
  const gateway = React.useMemo(() => createFakeGateway({ delayMs: 600 }), []);
  return (
    <SignInScreen
      key={name}
      gateway={gateway}
      initialState={SIGN_IN_SCENARIOS[name] ?? {}}
      expired={name === "expired"}
      onDone={() => {}}
      onOpenWeb={() => {}}
    />
  );
}
