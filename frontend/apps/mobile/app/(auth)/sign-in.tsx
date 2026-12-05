import { useMemo } from "react";
import { useRouter } from "expo-router";
import { useMobileRuntime } from "@notrelix/runtime-mobile";
import { expoNativeSignInPlatform } from "../../src/auth/native-sign-in-platform";
import { createSignInGateway } from "../../src/auth/sign-in-gateway";
import { SignInScreen } from "../../src/auth/sign-in-screen";
import { openWebFlow } from "../../src/auth/web-flows";
import { env } from "../../src/config/env";
import { devicePreferences } from "../../src/shell/device-preferences";
import { useSession } from "../../src/session/use-session";

export default function SignInRoute() {
  const router = useRouter();
  const runtime = useMobileRuntime();
  const gateway = useMemo(
    () => createSignInGateway(runtime, expoNativeSignInPlatform),
    [runtime],
  );
  const session = useSession();
  return (
    <SignInScreen
      gateway={gateway}
      expired={session.reason === "expired"}
      onDone={(workspace) => {
        // The workspace picked at sign-in is the one the app opens on.
        if (workspace)
          devicePreferences.write({ activeWorkspaceId: workspace.id });
        router.replace("/home");
      }}
      onOpenWeb={(flow) => openWebFlow(flow, env)}
    />
  );
}
