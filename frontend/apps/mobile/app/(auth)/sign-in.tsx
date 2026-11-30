import { useMemo } from "react";
import { useRouter } from "expo-router";
import { useMobileRuntime } from "@notrelix/runtime-mobile";
import { createSignInGateway } from "../../src/auth/sign-in-gateway";
import { SignInScreen } from "../../src/auth/sign-in-screen";
import { openWebFlow } from "../../src/auth/web-flows";
import { env } from "../../src/config/env";
import { useSession } from "../../src/session/use-session";

export default function SignInRoute() {
  const router = useRouter();
  const runtime = useMobileRuntime();
  const gateway = useMemo(() => createSignInGateway(runtime), [runtime]);
  const session = useSession();
  return (
    <SignInScreen
      gateway={gateway}
      expired={session.reason === "expired"}
      onDone={(workspace) =>
        router.replace(
          workspace ? `/workspaces/${workspace.id}` : "/workspaces",
        )
      }
      onOpenWeb={(flow) => openWebFlow(flow, env)}
    />
  );
}
