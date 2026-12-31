import { useCallback, useEffect, useRef, useState } from "react";
import { useNavigate, useSearch } from "@tanstack/react-router";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import {
  BillingCapabilitiesSurface,
  BillingCatalogSurface,
  BillingDowngradeSurface,
  BillingOverdueBanner,
  BillingInvoiceProfileSurface,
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
} from "@notrelix/features-workspace/web";
import { useFormatters } from "@notrelix/i18n";
import { useWorkspaceContext } from "@/providers/workspace-provider";
import { useSetupFrame } from "@/shell/workspace/use-setup-frame";
import type { BillingSearch } from "../../../../router/schemas/billing-search-schema";
import { BillingInvoicesPage } from "./billing-invoices-page";
import {
  billingKeys,
  capabilitiesQuery,
  useBillingApi,
  useBillingLinks,
  useBillingManagers,
} from "./use-billing";
import { useBillingOperation } from "./use-billing-operation";
import { useInvoicePayment } from "./use-invoice-actions";
import { useInvoiceProfile } from "./use-invoice-profile";
import { usePaymentMethods } from "./use-payment-methods";
import { useSubscriptionChange } from "./use-subscription-change";

const ROUTE = "/workspaces/$workspaceId/billing";
const CHECKOUT_POLL_MS = 3000;
const CHECKOUT_WAIT_MS = 120_000;
/** After two minutes of waiting for the provider's report the page asks less often; the wait may take an hour. */
const REPORT_FAST_READS = 40;
const REPORT_SLOW_POLL_MS = 20_000;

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
 * use), the plan the account is on and the plan catalog. `?view=compare` shows the plans side by side, with a checkout of a
 * paid plan for an account on Free; the plan card opens the provider's billing portal. Both run as operations the page waits
 * for, then sends the browser to the provider's page. An overdue payment is named above everything with its way out, and the
 * subscription can be canceled for its period end or kept; both wait for the provider's report. `?view=invoices` lists the
 * account's invoices. Everything else on the page is said to be not available yet.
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
    ...capabilitiesQuery(api, workspaceId),
    refetchInterval: waitingForPlan ? CHECKOUT_POLL_MS : false,
  });
  const usage = useQuery({
    queryKey: billingKeys.usage(workspaceId),
    queryFn: () => api.usage(workspaceId),
    retry: false,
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
    refetchInterval: (query) => {
      if (waitingForPlan) return CHECKOUT_POLL_MS;
      const current = query.state.data;
      const waits =
        current?.cancellation.pendingChange ||
        current?.downgrade.pendingChange ||
        current?.overdue?.invoice?.paymentPending;
      if (!waits) return false;
      return query.state.dataUpdateCount < REPORT_FAST_READS
        ? CHECKOUT_POLL_MS
        : REPORT_SLOW_POLL_MS;
    },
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
  const refresh = useCallback(
    () =>
      queryClient.invalidateQueries({ queryKey: billingKeys.all(workspaceId) }),
    [queryClient, workspaceId],
  );
  const change = useSubscriptionChange(api, workspaceId, refresh);
  // Read afresh each time the person opens the cancellation: the use of the account moves on its own.
  const endPreview = useQuery({
    queryKey: billingKeys.endPreview(workspaceId),
    queryFn: () => api.endPreview(workspaceId),
    enabled: false,
    retry: false,
  });
  const lowerPlan = search.view === "downgrade" ? (search.plan ?? "") : "";
  const lowerOption = subscription.data?.downgrade.options.find(
    (option) => option.planCode === lowerPlan,
  );
  const lowerPreview = useQuery({
    queryKey: billingKeys.endPreview(workspaceId, lowerPlan),
    queryFn: () => api.endPreview(workspaceId, lowerPlan),
    enabled: lowerOption !== undefined,
    retry: false,
  });
  const payment = useInvoicePayment(
    api,
    workspaceId,
    useCallback(() => void refresh(), [refresh]),
  );
  // An overdue payment that settles, or a cancellation the provider reports, moves the plan, the limits and the invoices too.
  const standing = subscription.data
    ? `${subscription.data.status}:${subscription.data.cancelAtPeriodEnd}:${subscription.data.planCode}:${subscription.data.downgrade.scheduled?.planCode ?? ""}`
    : null;
  const lastStanding = useRef(standing);
  const { reset: resetPayment } = payment;
  useEffect(() => {
    if (standing === null || lastStanding.current === standing) return;
    if (lastStanding.current !== null) {
      resetPayment();
      void refresh();
    }
    lastStanding.current = standing;
  }, [standing, refresh, resetPayment]);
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
  const invoiceProfile = useInvoiceProfile(api, workspaceId);
  const paymentMethods = usePaymentMethods(
    api,
    workspaceId,
    { outcome: search["payment-method"], setupId: search.setup },
    () =>
      void navigate({
        to: ROUTE,
        params: { workspaceId },
        search: {},
        replace: true,
      } as never),
  );
  const contact = useMutation({
    mutationFn: () => api.contactSales(workspaceId),
    onSuccess: () =>
      queryClient.invalidateQueries({
        queryKey: billingKeys.plan(workspaceId),
      }),
  });
  // A change is offered only once the server said this reader manages billing.
  const canManage = subscription.data?.cancellation.canManage === true;
  const state: BillingCapabilitiesState = capabilities.data
    ? { status: "ready", data: capabilities.data }
    : capabilities.isError
      ? isForbidden(capabilities.error)
        ? { status: "forbidden" }
        : { status: "error" }
      : { status: "loading" };
  const forbidden = state.status === "forbidden" || isForbidden(plan.error);
  const managers = useBillingManagers(workspaceId, forbidden);

  const catalogState: SectionState<BillingCatalogDto> = plan.data
    ? { status: "ready", data: plan.data.catalog }
    : plan.isError
      ? { status: "error" }
      : { status: "loading" };

  return (
    <WorkspaceSetupFrame copy={teamsCopy} frame={frame} hideNav={forbidden}>
      {search.view === "invoices" && !forbidden ? (
        <BillingInvoicesPage />
      ) : search.view === "downgrade" && !forbidden ? (
        <BillingDowngradeSurface
          copy={billingCopy}
          formatters={formatters}
          back={links.overview}
          state={
            subscription.data
              ? {
                  status: "ready",
                  data: {
                    currentName: subscription.data.planName,
                    periodEnd: subscription.data.periodEnd ?? "",
                    option: lowerOption ?? null,
                  },
                }
              : subscription.isError
                ? { status: "error" }
                : { status: "loading" }
          }
          preview={
            lowerPreview.data
              ? { status: "ready", data: lowerPreview.data }
              : lowerPreview.isError
                ? { status: "error" }
                : { status: "loading" }
          }
          change={change.state}
          onConfirm={() =>
            change.ask("downgrade", subscription.data?.version ?? 0, lowerPlan)
          }
          onRetry={() => void subscription.refetch()}
          onRetryPreview={() => void lowerPreview.refetch()}
        />
      ) : search.view === "compare" && !forbidden ? (
        <BillingCatalogSurface
          copy={copy}
          formatters={formatters}
          back={links.overview}
          state={catalogState}
          contact={
            contact.isPending ? "sending" : contact.isError ? "failed" : "idle"
          }
          onContactSales={() => contact.mutate()}
          readOnly={!canManage}
          checkout={checkout.state}
          onSubscribe={
            canManage ? (planCode) => checkout.start(planCode) : undefined
          }
          memberCount={
            capabilities.data?.find((c) => c.code === "MEMBER_SEAT")?.used
          }
          onRetry={() => void plan.refetch()}
        />
      ) : (
        <>
          <BillingCapabilitiesSurface
            copy={copy}
            state={state}
            askNames={managers.map((manager) => manager.name)}
            onRetry={() => void capabilities.refetch()}
            usage={
              usage.data
                ? { status: "ready", data: usage.data }
                : usage.isError
                  ? { status: "error" }
                  : { status: "loading" }
            }
            onRetryUsage={() => void usage.refetch()}
            formatters={formatters}
            compare={links.compare}
            invoices={links.invoices}
            portal={
              canManage
                ? { state: portal.state, onOpen: () => portal.start() }
                : undefined
            }
            notice={
              subscription.data?.overdue ? (
                <BillingOverdueBanner
                  copy={billingCopy}
                  formatters={formatters}
                  overdue={subscription.data.overdue}
                  canManage={subscription.data.cancellation.canManage}
                  payment={{
                    state: payment.state,
                    actionUrl: payment.actionUrl,
                    onPay: payment.pay,
                  }}
                  card={{
                    opening: paymentMethods.busy?.kind === "adding",
                    onChange: paymentMethods.onAdd,
                  }}
                />
              ) : undefined
            }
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
                change={change.state}
                endPreview={
                  endPreview.isFetching || endPreview.isPending
                    ? { status: "loading" }
                    : endPreview.isError
                      ? { status: "error" }
                      : { status: "ready", data: endPreview.data }
                }
                onAskEnd={() => void endPreview.refetch()}
                onCancel={() =>
                  change.ask("cancel", subscription.data?.version ?? 0)
                }
                onKeep={() =>
                  change.ask("resume", subscription.data?.version ?? 0)
                }
                onRetry={() => void subscription.refetch()}
                lowerPlanLink={links.downgrade}
                onKeepPlan={() =>
                  change.ask(
                    "downgrade/cancel",
                    subscription.data?.version ?? 0,
                  )
                }
                money={billingCopy.money}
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
            <>
              <BillingPaymentMethodsSurface
                copy={billingCopy.paymentMethods}
                {...paymentMethods}
                declineShown={Boolean(subscription.data?.overdue)}
              />
              <BillingInvoiceProfileSurface
                copy={billingCopy.invoiceProfile}
                {...invoiceProfile}
              />
            </>
          ) : null}
        </>
      )}
    </WorkspaceSetupFrame>
  );
}
