import { useMemo } from "react";
import { useRouter } from "@tanstack/react-router";
import {
  AccountDangerSurface,
  AccountGeneralSurface,
  AccountPeopleSurface,
  AccountRegionSurface,
  AccountRoutesSurface,
  useAccountAdminCopy,
} from "@notrelix/features-account";
import { createAccountService } from "@notrelix/features-account/core";
import { useLocale } from "@notrelix/i18n";
import { useAppRuntime } from "@notrelix/runtime-web";
import { accountAdminLinks } from "./admin-links";
import { useRouteWorkspaceId } from "./account/use-account-pages";

/** What every administration section is given: copy, the Account service and the nav. */
function useAdministration() {
  const { api: runtimeClient } = useAppRuntime();
  const router = useRouter();
  const workspaceId = useRouteWorkspaceId();
  const { locale } = useLocale();
  const copy = useAccountAdminCopy();
  const service = useMemo(
    () => createAccountService(runtimeClient.api, runtimeClient.endpoints),
    [runtimeClient],
  );
  const formatDate = useMemo(() => {
    const format = new Intl.DateTimeFormat(
      locale === "vi" ? "vi-VN" : "en-GB",
      {
        day: "2-digit",
        month: "2-digit",
        year: "numeric",
      },
    );
    return (iso: string) => format.format(new Date(iso));
  }, [locale]);
  return {
    copy,
    service,
    formatDate,
    links: accountAdminLinks(workspaceId),
    onNavigate: (to: string) => void router.navigate({ to }),
  };
}

export function AccountGeneralPage() {
  const { formatDate: _unused, ...props } = useAdministration();
  return <AccountGeneralSurface {...props} />;
}

export function AccountMembersPage() {
  const props = useAdministration();
  return <AccountPeopleSurface {...props} origin={window.location.origin} />;
}

export function AccountRegionPage() {
  const { formatDate: _unused, ...props } = useAdministration();
  return <AccountRegionSurface {...props} />;
}

export function AccountRoutesPage() {
  const { formatDate: _unused, ...props } = useAdministration();
  return <AccountRoutesSurface {...props} />;
}

export function AccountDangerPage() {
  const props = useAdministration();
  return <AccountDangerSurface {...props} />;
}
