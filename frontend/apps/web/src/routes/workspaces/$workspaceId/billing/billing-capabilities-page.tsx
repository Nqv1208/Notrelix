import { useEffect, useRef, useState } from "react";
import { useNavigate, useSearch } from "@tanstack/react-router";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import {
  BillingCapabilitiesSurface,
  BillingCatalogSurface,
  BillingPaymentMethodsSurface,
  BillingSubscriptionSurface,
  WorkspaceSetupFrame,
  useBillingCopy,
  useFeatureAvailabilityCopy,
  useWorkspaceTeamsCopy,
  type BillingCapabilitiesState,
  type SectionState,
  type BillingCatalogDto,
  type BillingTrialState,
  type BillingPaymentMethodBusy,
  type BillingPaymentMethodDto,
  type BillingPaymentMethodNotice,
} from "@notrelix/features-workspace/web";
import { useFormatters } from "@notrelix/i18n";
import { useWorkspaceContext } from "@/providers/workspace-provider";
import { useSetupFrame } from "@/shell/workspace/use-setup-frame";
import type { BillingSearch } from "../../../../router/schemas/billing-search-schema";
import { billingKeys, useBillingApi, useBillingLinks } from "./use-billing";
import { useBillingOperation } from "./use-billing-operation";

const ROUTE = "/workspaces/$workspaceId/billing";
const CHECKOUT_POLL_MS = 3000;
const CHECKOUT_WAIT_MS = 120_000;

function isForbidden(error: unknown): boolean {
  return (
    typeof error === "object" &&
    error !== null &&
    "kind" in error &&
    error.kind === "forbidden"
  );
}

/** What a refused payment method call is called to the person; anything unnamed is "failed". */
function noticeOf(failure: unknown): BillingPaymentMethodNotice {
  const code = (failure as { ruleCode?: unknown } | null)?.ruleCode;
  switch (code) {
    case "billing.payments.not-configured":
      return "notConfigured";
    case "billing.payment-methods.last-paid":
      return "lastPaid";
    case "billing.payment-methods.conflict":
      return "conflict";
    case "billing.payment-methods.setup-incomplete":
      return "incomplete";
    default:
      return "failed";
  }
}

/**
 * Plans and billing on a backend that serves what the workspace's billing grants (the capabilities with their limit and
 * use), the plan the account is on and the plan catalog. `?view=compare` shows the plans side by side, with a checkout of a
 * paid plan for an account on Free; the plan card opens the provider's billing portal. Both run as operations the page waits
 * for, then sends the browser to the provider's page. Everything else on the page is said to be not available yet.
 */
export function BillingCapabilitiesPage() {
  const { workspaceId } = useWorkspaceContext();
  const copy = useFeatureAvailabilityCopy();
  const billingCopy = useBillingCopy();
  const teamsCopy = useWorkspaceTeamsCopy();
  const formatters = useFormatters();
  const frame = useSetupFrame("billing");
  const api = useBillingApi();
  const links = useBillingLinks();
  const queryClient = useQueryClient();
  const search: BillingSearch = useSearch({ from: ROUTE });

  // Back from the provider's checkout the payment is confirmed by the provider's own message, a moment after the redirect:
  // the page reads again every few seconds until the plan is paid, for two minutes at most.
  const [waitingForPlan, setWaitingForPlan] = useState(
    search.checkout === "success",
  );
  const capabilities = useQuery({
    queryKey: billingKeys.capabilities(workspaceId),
    queryFn: () => api.capabilities(workspaceId),
    retry: false,
    refetchInterval: waitingForPlan ? CHECKOUT_POLL_MS : false,
  });
  const plan = useQuery({
    queryKey: billingKeys.plan(workspaceId),
    queryFn: () => api.plan(workspaceId),
    retry: false,
  });
  const subscription = useQuery({
    queryKey: billingKeys.subscription(workspaceId),
    queryFn: () => api.subscription(workspaceId),
    retry: false,
    refetchInterval: waitingForPlan ? CHECKOUT_POLL_MS : false,
  });
  const paid =
    subscription.data !== undefined && subscription.data.planCode !== "free";
  useEffect(() => {
    if (!waitingForPlan) return;
    if (paid) {
      setWaitingForPlan(false);
      void queryClient.invalidateQueries({
        queryKey: billingKeys.all(workspaceId),
      });
      return;
    }
    const stop = setTimeout(() => setWaitingForPlan(false), CHECKOUT_WAIT_MS);
    return () => clearTimeout(stop);
  }, [waitingForPlan, paid, queryClient, workspaceId]);
  // One key per attempt: a retry after a lost answer returns the trial that already started.
  const attempt = useRef<string | null>(null);
  const [trial, setTrial] = useState<BillingTrialState>("idle");
  const startTrial = useMutation({
    mutationFn: (planCode: string) => {
      attempt.current ??= crypto.randomUUID();
      return api.startTrial(workspaceId, planCode, attempt.current);
    },
    onMutate: () => setTrial("starting"),
    onSuccess: async (started) => {
      attempt.current = null;
      setTrial("idle");
      // The new plan changes the limits the page shows, so every billing read is fetched again.
      await queryClient.invalidateQueries({
        queryKey: billingKeys.all(workspaceId),
      });
      toast.success(
        billingCopy.subscription.started
          .replace("{{plan}}", started.planName)
          .replace(
            "{{date}}",
            formatters.date(started.trialEndsAt, { timeZone: "UTC" }),
          ),
      );
    },
    onError: (failure) => {
      attempt.current = null;
      const code = (failure as { code?: unknown } | null)?.code;
      setTrial(
        code === "billing.trial.already-used"
          ? "used"
          : code === "billing.trial.not-eligible"
            ? "notEligible"
            : "failed",
      );
      void queryClient.invalidateQueries({
        queryKey: billingKeys.subscription(workspaceId),
      });
    },
  });
  const checkout = useBillingOperation(api, workspaceId, "checkout");
  const portal = useBillingOperation(api, workspaceId, "portal");
  const navigate = useNavigate();
  const methods = useQuery({
    queryKey: billingKeys.paymentMethods(workspaceId),
    queryFn: () => api.paymentMethods(workspaceId),
    retry: false,
  });
  const [busy, setBusy] = useState<BillingPaymentMethodBusy | null>(null);
  const [notice, setNotice] = useState<BillingPaymentMethodNotice | null>(null);
  const reloadMethods = () =>
    queryClient.invalidateQueries({
      queryKey: billingKeys.paymentMethods(workspaceId),
    });
  const startSetup = useMutation({
    mutationFn: () => api.startPaymentMethodSetup(workspaceId),
    onMutate: () => {
      setNotice(null);
      setBusy({ kind: "adding" });
    },
    // The person leaves for the provider's page; the busy state stays until the browser has gone.
    onSuccess: ({ url }) => window.location.assign(url),
    onError: (failure) => {
      setBusy(null);
      setNotice(noticeOf(failure));
    },
  });
  const confirmSetup = useMutation({
    mutationFn: (setupId: string) =>
      api.confirmPaymentMethodSetup(workspaceId, setupId),
    onMutate: () => setBusy({ kind: "confirming" }),
    onSuccess: (items) => {
      setBusy(null);
      setNotice("added");
      queryClient.setQueryData(billingKeys.paymentMethods(workspaceId), items);
    },
    onError: (failure) => {
      setBusy(null);
      setNotice(noticeOf(failure));
    },
  });
  const makeDefault = useMutation({
    mutationFn: (method: BillingPaymentMethodDto) =>
      api.setDefaultPaymentMethod(workspaceId, method.id, method.version),
    onMutate: (method) => {
      setNotice(null);
      setBusy({ kind: "default", id: method.id });
    },
    onError: (failure) => setNotice(noticeOf(failure)),
    onSettled: async () => {
      await reloadMethods();
      setBusy(null);
    },
  });
  const removeMethod = useMutation({
    mutationFn: (method: BillingPaymentMethodDto) =>
      api.removePaymentMethod(workspaceId, method.id),
    onMutate: (method) => {
      setNotice(null);
      setBusy({ kind: "remove", id: method.id });
    },
    onError: (failure) => setNotice(noticeOf(failure)),
    onSettled: async () => {
      await reloadMethods();
      setBusy(null);
    },
  });
  // The provider's hosted page returns here with how it ended: confirm a finished setup once, then clean the address.
  const returned = useRef(false);
  const outcome = search["payment-method"];
  const setupId = search.setup;
  useEffect(() => {
    if (!outcome || returned.current) return;
    returned.current = true;
    if (outcome === "success" && setupId) confirmSetup.mutate(setupId);
    else setNotice("canceled");
    void navigate({
      to: ROUTE,
      params: { workspaceId },
      search: {},
      replace: true,
    } as never);
  }, [outcome, setupId]);
  const methodsState: SectionState<readonly BillingPaymentMethodDto[]> =
    methods.data
      ? { status: "ready", data: methods.data }
      : methods.isError
        ? { status: "error" }
        : { status: "loading" };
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
          checkout={checkout.state}
          onSubscribe={(planCode) => checkout.start(planCode)}
          onRetry={() => void plan.refetch()}
        />
      ) : (
        <>
          <BillingCapabilitiesSurface
            copy={copy}
            state={state}
            onRetry={() => void capabilities.refetch()}
            formatters={formatters}
            compare={links.compare}
            portal={{ state: portal.state, onOpen: () => portal.start() }}
            subscription={
              <BillingSubscriptionSurface
                copy={billingCopy.subscription}
                formatters={formatters}
                state={
                  subscription.data
                    ? { status: "ready", data: subscription.data }
                    : subscription.isError
                      ? { status: "error" }
                      : { status: "loading" }
                }
                trial={trial}
                checkout={search.checkout}
                onStartTrial={(planCode) => startTrial.mutate(planCode)}
                onRetry={() => void subscription.refetch()}
              />
            }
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
          {state.status === "ready" ? (
            <BillingPaymentMethodsSurface
              copy={billingCopy.paymentMethods}
              state={methodsState}
              busy={busy}
              notice={notice}
              onAdd={() => startSetup.mutate()}
              onSetDefault={(method) => makeDefault.mutate(method)}
              onRemove={(method) => removeMethod.mutate(method)}
              onRetry={() => void methods.refetch()}
            />
          ) : null}
        </>
      )}
    </WorkspaceSetupFrame>
  );
}
