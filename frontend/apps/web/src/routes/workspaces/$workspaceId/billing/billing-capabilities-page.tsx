import { useSearch } from "@tanstack/react-router";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  BillingCapabilitiesSurface,
  BillingCatalogSurface,
  WorkspaceSetupFrame,
  useFeatureAvailabilityCopy,
  useWorkspaceTeamsCopy,
  type BillingCapabilitiesState,
  type SectionState,
  type BillingCatalogDto,
} from "@notrelix/features-workspace/web";
import { useFormatters } from "@notrelix/i18n";
import { useWorkspaceContext } from "@/providers/workspace-provider";
import { useSetupFrame } from "@/shell/workspace/use-setup-frame";
import type { BillingSearch } from "../../../../router/schemas/billing-search-schema";
import { billingKeys, useBillingApi, useBillingLinks } from "./use-billing";

const ROUTE = "/workspaces/$workspaceId/billing";

function isForbidden(error: unknown): boolean {
  return (
    typeof error === "object" &&
    error !== null &&
    "kind" in error &&
    error.kind === "forbidden"
  );
}

/**
 * Plans and billing on a backend that serves what the workspace's billing grants (the capabilities with their limit and
 * use), the plan the account is on and the plan catalog. `?view=compare` shows the plans side by side. Everything else on the
 * page is said to be not available yet.
 */
export function BillingCapabilitiesPage() {
  const { workspaceId } = useWorkspaceContext();
  const copy = useFeatureAvailabilityCopy();
  const teamsCopy = useWorkspaceTeamsCopy();
  const formatters = useFormatters();
  const frame = useSetupFrame("billing");
  const api = useBillingApi();
  const links = useBillingLinks();
  const queryClient = useQueryClient();
  const search: BillingSearch = useSearch({ from: ROUTE });

  const capabilities = useQuery({
    queryKey: billingKeys.capabilities(workspaceId),
    queryFn: () => api.capabilities(workspaceId),
    retry: false,
  });
  const plan = useQuery({
    queryKey: billingKeys.plan(workspaceId),
    queryFn: () => api.plan(workspaceId),
    retry: false,
  });
  const contact = useMutation({
    mutationFn: () => api.contactSales(workspaceId),
    onSuccess: () =>
      queryClient.invalidateQueries({
        queryKey: billingKeys.plan(workspaceId),
      }),
  });
  const state: BillingCapabilitiesState = capabilities.data
    ? { status: "ready", data: capabilities.data }
    : capabilities.isError
      ? isForbidden(capabilities.error)
        ? { status: "forbidden" }
        : { status: "error" }
      : { status: "loading" };
  const forbidden = state.status === "forbidden" || isForbidden(plan.error);

  const catalogState: SectionState<BillingCatalogDto> = plan.data
    ? { status: "ready", data: plan.data.catalog }
    : plan.isError
      ? { status: "error" }
      : { status: "loading" };

  return (
    <WorkspaceSetupFrame copy={teamsCopy} frame={frame} hideNav={forbidden}>
      {search.view === "compare" && !forbidden ? (
        <BillingCatalogSurface
          copy={copy}
          formatters={formatters}
          back={links.overview}
          state={catalogState}
          contact={
            contact.isPending ? "sending" : contact.isError ? "failed" : "idle"
          }
          onContactSales={() => contact.mutate()}
          onRetry={() => void plan.refetch()}
        />
      ) : (
        <BillingCapabilitiesSurface
          copy={copy}
          state={state}
          onRetry={() => void capabilities.refetch()}
          formatters={formatters}
          compare={links.compare}
          plan={
            plan.data
              ? {
                  currentCode: plan.data.currentCode,
                  currentName: plan.data.currentName,
                  priceAmount: plan.data.currentPriceAmount,
                  contractPriced: plan.data.currentContractPriced,
                }
              : undefined
          }
        />
      )}
    </WorkspaceSetupFrame>
  );
}
