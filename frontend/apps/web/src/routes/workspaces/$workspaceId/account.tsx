import { useMemo } from "react";
import {
  Outlet,
  useLocation,
  useParams,
  useRouter,
} from "@tanstack/react-router";
import {
  AccountFrame,
  createUseProfile,
  useAccountNavCopy,
  type AccountTab,
} from "@notrelix/features-account";
import { useAppRuntime } from "@notrelix/runtime-web";
import { useAccountLinks } from "./account/use-account-pages";

const TABS: readonly AccountTab[] = [
  "profile",
  "appearance",
  "security",
  "notifications",
  "email",
  "providers",
  "tokens",
  "workspaces",
  "accounts",
];

/** The tab of the account page the path shows, or `null` on the account itself (the phone list). */
function pathTab(pathname: string): AccountTab | null {
  const last = pathname.replace(/\/+$/, "").split("/").pop() ?? "";
  return TABS.find((tab) => tab === last) ?? null;
}

export function AccountLayout() {
  const { workspaceId } = useParams({
    from: "/workspaces/$workspaceId/account",
  });
  const location = useLocation();
  const copy = useAccountNavCopy();
  const links = useAccountLinks(workspaceId);
  const router = useRouter();
  const listTo = `/workspaces/${workspaceId}/account`;
  const tab = pathTab(location.pathname);
  const { api: runtimeClient } = useAppRuntime();
  const useProfile = useMemo(
    () =>
      createUseProfile({
        api: runtimeClient.api,
        endpoints: runtimeClient.endpoints,
      }),
    [runtimeClient],
  );
  const { profile } = useProfile();

  return (
    <AccountFrame
      copy={copy}
      identity={{
        name: profile?.name ?? "",
        email: profile?.email ?? "",
        avatarUrl: profile?.avatarUrl ?? null,
      }}
      active={tab ?? "profile"}
      phoneList={tab === null}
      listLink={{
        href: listTo,
        onNavigate: () => void router.navigate({ to: listTo }),
      }}
      links={links}
    >
      <Outlet />
    </AccountFrame>
  );
}
