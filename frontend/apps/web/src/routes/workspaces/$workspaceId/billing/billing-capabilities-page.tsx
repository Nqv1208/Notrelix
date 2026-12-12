import { useRef, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import {
  BillingCapabilitiesSurface,
  BillingSubscriptionSurface,
  WorkspaceSetupFrame,
  useBillingCopy,
  useFeatureAvailabilityCopy,
  useWorkspaceTeamsCopy,
  type BillingCapabilitiesState,
  type BillingTrialState,
} from "@notrelix/features-workspace/web";
import { useFormatters } from "@notrelix/i18n";
import { useWorkspaceContext } from "@/providers/workspace-provider";
import { useSetupFrame } from "@/shell/workspace/use-setup-frame";
import { billingKeys, useBillingApi } from "./use-billing";

function isForbidden(error: unknown): boolean {
  return (
    typeof error === "object" &&
    error !== null &&
    "kind" in error &&
    error.kind === "forbidden"
  );
}

/**
 * Plans and billing on a backend that only serves what the workspace's billing
 * grants: the capabilities with their limit and use. Everything else on the
 * page is said to be not available yet.
 */
export function BillingCapabilitiesPage() {
  const { workspaceId } = useWorkspaceContext();
  const copy = useFeatureAvailabilityCopy();
  const billingCopy = useBillingCopy();
  const formatters = useFormatters();
  const queryClient = useQueryClient();
  const teamsCopy = useWorkspaceTeamsCopy();
  const frame = useSetupFrame("billing");
  const api = useBillingApi();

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
  const subscription = useQuery({
    queryKey: billingKeys.subscription(workspaceId),
    queryFn: () => api.subscription(workspaceId),
    retry: false,
  });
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
  const state: BillingCapabilitiesState = capabilities.data
    ? { status: "ready", data: capabilities.data }
    : capabilities.isError
      ? isForbidden(capabilities.error)
        ? { status: "forbidden" }
        : { status: "error" }
      : { status: "loading" };

  return (
    <WorkspaceSetupFrame
      copy={teamsCopy}
      frame={frame}
      hideNav={state.status === "forbidden"}
    >
      <BillingCapabilitiesSurface
        copy={copy}
        state={state}
        onRetry={() => void capabilities.refetch()}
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
            onStartTrial={(planCode) => startTrial.mutate(planCode)}
            onRetry={() => void subscription.refetch()}
          />
        }
        plan={
          plan.data
            ? {
                currentCode: plan.data.currentCode,
                currentName: plan.data.currentName,
              }
            : undefined
        }
      />
    </WorkspaceSetupFrame>
  );
}
