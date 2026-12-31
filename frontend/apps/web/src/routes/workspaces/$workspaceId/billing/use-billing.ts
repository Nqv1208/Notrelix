import { useMemo } from "react";
import { useNavigate } from "@tanstack/react-router";
import { useQuery } from "@tanstack/react-query";
import { workspaceQueryKey } from "@notrelix/query";
import { useAppRuntime } from "@notrelix/runtime-web";
import type { BillingLinks } from "@notrelix/features-workspace/web";
import { useWorkspaceContext } from "@/providers/workspace-provider";
import { createBillingApi, type BillingApiClient } from "./billing-api";

/** The billing calls on the app's runtime client. */
export function useBillingApi() {
  const { api: runtimeClient } = useAppRuntime();
  return useMemo(
    () => createBillingApi(runtimeClient.api as unknown as BillingApiClient),
    [runtimeClient],
  );
}

/**
 * The read of what billing grants, for every page that shows or enforces a limit. A limit changes without this browser
 * doing anything (plan, operator override, expiry), so a kept answer is never fresh: each mount and each return to the
 * window reads it again. The server refuses by the live limit whatever a page still shows.
 */
export function capabilitiesQuery(
  api: Pick<ReturnType<typeof createBillingApi>, "capabilities">,
  workspaceId: string,
) {
  return {
    queryKey: billingKeys.capabilities(workspaceId),
    queryFn: () => api.capabilities(workspaceId),
    retry: false,
    staleTime: 0,
    refetchOnWindowFocus: "always",
  } as const;
}

/** Workspace-scoped query keys of the Plans and billing pages. */
export const billingKeys = {
  all: (workspaceId: string) => workspaceQueryKey(workspaceId, "billing"),
  capabilities: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "billing", "capabilities"),
  usage: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "billing", "usage"),
  plan: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "billing", "plan"),
  managers: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "billing", "managers"),
  subscription: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "billing", "subscription"),
  endPreview: (workspaceId: string, planCode?: string) =>
    workspaceQueryKey(
      workspaceId,
      "billing",
      "end-preview",
      ...(planCode ? [planCode] : []),
    ),
  invoiceProfile: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "billing", "invoice-profile"),
  paymentMethods: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "billing", "payment-methods"),
  overview: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "billing", "overview"),
  plans: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "billing", "plans"),
  invoices: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "billing", "invoices"),
  invoice: (workspaceId: string, invoiceId: string) =>
    workspaceQueryKey(workspaceId, "billing", "invoice", invoiceId),
  seats: (workspaceId: string) =>
    workspaceQueryKey(workspaceId, "billing", "seat-summary"),
} as const;

/** Who manages billing from this workspace: account Owners and delegates. Empty while unread, and for a Guest. */
export function useBillingManagers(workspaceId: string, enabled: boolean) {
  const api = useBillingApi();
  const query = useQuery({
    queryKey: billingKeys.managers(workspaceId),
    queryFn: () => api.managers(workspaceId),
    enabled,
    retry: false,
  });
  return query.data ?? NO_MANAGERS;
}

const NO_MANAGERS: never[] = [];

const ROUTE = "/workspaces/$workspaceId/billing";

/** Where the pages of Plans and billing live. */
export function useBillingLinks(): BillingLinks {
  const { workspaceId } = useWorkspaceContext();
  const navigate = useNavigate();
  return useMemo(() => {
    const base = `/workspaces/${encodeURIComponent(workspaceId)}`;
    const page = (
      search: Record<string, string> | undefined,
    ): { href: string; onNavigate: () => void } => {
      const query = search ? `?${new URLSearchParams(search).toString()}` : "";
      return {
        href: `${base}/billing${query}`,
        onNavigate: () =>
          void navigate({
            to: ROUTE,
            params: { workspaceId },
            search,
          } as never),
      };
    };
    return {
      overview: page(undefined),
      compare: page({ view: "compare" }),
      invoices: page({ view: "invoices" }),
      invoice: (invoiceId) => page({ view: "invoices", invoice: invoiceId }),
      downgrade: (planCode) => page({ view: "downgrade", plan: planCode }),
      integrations: {
        href: `${base}/integrations`,
        onNavigate: () =>
          void navigate({
            to: "/workspaces/$workspaceId/integrations",
            params: { workspaceId },
          } as never),
      },
    };
  }, [navigate, workspaceId]);
}
