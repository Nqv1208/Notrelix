import { useMemo } from "react";
import { useRouter, useSearch } from "@tanstack/react-router";
import {
  AccountInvitationAcceptSurface,
  useAccountAdminCopy,
} from "@notrelix/features-account";
import { createAccountService } from "@notrelix/features-account/core";
import { useAppRuntime } from "@notrelix/runtime-web";
import { AuthGuard } from "../../shell/guards/auth-guard";

/** The page behind an Account invitation link (`?token=`): signed in first, then the invitation is accepted. */
export function AccountInvitationPage() {
  const { api: runtimeClient } = useAppRuntime();
  const router = useRouter();
  const copy = useAccountAdminCopy();
  const { token } = useSearch({ strict: false }) as { token?: string };
  const service = useMemo(
    () => createAccountService(runtimeClient.api, runtimeClient.endpoints),
    [runtimeClient],
  );
  return (
    <AuthGuard>
      <AccountInvitationAcceptSurface
        copy={copy}
        service={service}
        token={token ?? ""}
        onOpen={() =>
          void router.navigate({ to: "/home", search: { open: "default" } })
        }
        onHome={() => void router.navigate({ to: "/home" })}
      />
    </AuthGuard>
  );
}
