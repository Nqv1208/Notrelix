import type { ReactElement } from "react";
import { vi } from "vitest";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { AccountScopeProvider } from "@notrelix/query";
import { render } from "@notrelix/testing";

import type { AccountService } from "../../../core/api/account.service";
import type { AccountInfo } from "../../../core/administration";
import { accountAdminCopy } from "../account-admin.copy";
import type { AdministrationProps } from "../account-administration-kit";

export const copy = accountAdminCopy("en");
export const t = copy.administration;

export const info = (rest: Partial<AccountInfo> = {}): AccountInfo => ({
  id: "acc-1",
  name: "Minh An",
  slug: "minh-an",
  legalName: "",
  status: "Active",
  version: 3,
  myRole: "Owner",
  ...rest,
});

export const refusal = (status: number, code?: string, ruleCode?: string) =>
  Object.assign(new Error("refused"), {
    status,
    code,
    details: ruleCode ? { ruleCode } : null,
  });

export const links = {
  workspaces: "/w/workspaces",
  billing: "/w/billing",
  general: "/w/admin/general",
  members: "/w/admin/members",
  region: "/w/admin/region",
  routes: "/w/admin/routes",
  danger: "/w/admin/danger",
};

/** Mounts a surface over a partial service; every call is a mock the test can read. */
export function mount<P extends AdministrationProps>(
  surface: (props: P) => ReactElement,
  service: Partial<AccountService>,
  extra: Omit<P, keyof AdministrationProps> = {} as Omit<
    P,
    keyof AdministrationProps
  >,
) {
  const onNavigate = vi.fn();
  const client = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  const props = {
    copy,
    service: service as unknown as AccountService,
    links,
    onNavigate,
    ...extra,
  } as unknown as P;
  render(
    <QueryClientProvider client={client}>
      <AccountScopeProvider accountId="acc-1">
        {surface(props)}
      </AccountScopeProvider>
    </QueryClientProvider>,
  );
  return { onNavigate, client };
}
