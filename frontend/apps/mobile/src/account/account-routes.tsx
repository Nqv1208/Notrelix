import React from "react";
import { useRouter } from "expo-router";
import { useMobileRuntime } from "@notrelix/runtime-mobile";
import { useSession } from "../session/use-session";
import { AccountServicesProvider } from "./account-services";
import { NotificationsSettingsScreen } from "./notifications-screen";
import { ChangePasswordScreen } from "./password-screen";
import { SecurityScreen } from "./security-screen";
import { SessionsScreen } from "./sessions-screen";
import { openAppWebPage } from "./web-links";

/** The account's own page on the web (the account frame outside any workspace). */
export const ACCOUNT_WEB_PATH = "/account/workspaces";

function useAccountRoute() {
  const runtime = useMobileRuntime();
  const router = useRouter();
  return {
    runtime,
    router,
    openWeb: () => openAppWebPage(runtime.env.appUrl ?? "", ACCOUNT_WEB_PATH),
  };
}

function Provided({ children }: { children: React.ReactNode }) {
  const { client } = useMobileRuntime();
  const scope = useSession().user?.id ?? "";
  return (
    <AccountServicesProvider client={client} scope={scope}>
      {children}
    </AccountServicesProvider>
  );
}

export function NotificationsRoute(): React.ReactNode {
  const { router } = useAccountRoute();
  return (
    <Provided>
      <NotificationsSettingsScreen onBack={() => router.back()} />
    </Provided>
  );
}

export function SessionsRoute(): React.ReactNode {
  const { router, openWeb } = useAccountRoute();
  return (
    <Provided>
      <SessionsScreen onBack={() => router.back()} onOpenWeb={openWeb} />
    </Provided>
  );
}

export function PasswordRoute(): React.ReactNode {
  const { router, runtime, openWeb } = useAccountRoute();
  return (
    <Provided>
      <ChangePasswordScreen
        onBack={() => router.back()}
        // The producer ended every session; clearing ours lets the session guard show sign-in.
        onSignedOut={() => void runtime.session.signOut()}
        onOpenWeb={openWeb}
      />
    </Provided>
  );
}

export function SecurityRoute(): React.ReactNode {
  const { router, openWeb } = useAccountRoute();
  return (
    <Provided>
      <SecurityScreen
        onBack={() => router.back()}
        onPassword={() => router.push("/account/password")}
        onSessions={() => router.push("/account/sessions")}
        onDeleteAccount={openWeb}
      />
    </Provided>
  );
}
