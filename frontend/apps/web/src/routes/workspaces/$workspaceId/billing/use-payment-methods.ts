import { useEffect, useRef, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import type {
  BillingPaymentMethodBusy,
  BillingPaymentMethodDto,
  BillingPaymentMethodNotice,
  BillingPaymentMethodsDto,
  SectionState,
} from "@notrelix/features-workspace/web";
import { billingKeys } from "./use-billing";

interface PaymentMethodsApi {
  paymentMethods(workspaceId: string): Promise<BillingPaymentMethodsDto>;
  startPaymentMethodSetup(workspaceId: string): Promise<{ url: string }>;
  confirmPaymentMethodSetup(
    workspaceId: string,
    setupId: string,
  ): Promise<BillingPaymentMethodsDto>;
  setDefaultPaymentMethod(
    workspaceId: string,
    methodId: string,
    expectedVersion: number,
  ): Promise<void>;
  removePaymentMethod(workspaceId: string, methodId: string): Promise<void>;
}

/** What a refused call is called to the person; anything unnamed is "failed". */
function noticeOf(failure: unknown): BillingPaymentMethodNotice {
  const refusal = failure as { ruleCode?: unknown; kind?: unknown } | null;
  switch (refusal?.ruleCode) {
    case "billing.payments.not-configured":
      return "notConfigured";
    case "billing.payments.unavailable":
      return "unavailable";
    case "billing.payment-methods.last-paid":
      return "lastPaid";
    case "billing.payment-methods.conflict":
      return "conflict";
    case "billing.payment-methods.setup-incomplete":
      return "incomplete";
    default:
      return refusal?.kind === "forbidden" ? "forbidden" : "failed";
  }
}

/** A lost or temporary answer can be asked for again with the same setup; a refusal is final. */
function canSaveAgain(failure: unknown): boolean {
  const kind = (failure as { kind?: unknown } | null)?.kind;
  const notice = noticeOf(failure);
  return (
    notice === "unavailable" || (notice === "failed" && kind !== "not_found")
  );
}

/**
 * The cards on file and what a person does with them. Adding a card leaves for the provider's hosted page, which returns with
 * how it ended (`returned`) and the setup to confirm: the setup is confirmed once, then `onReturnHandled` cleans the address. A
 * card that was entered but could not be saved keeps its setup, so `saveAgain` can repeat the same confirmation.
 */
export function usePaymentMethods(
  api: PaymentMethodsApi,
  workspaceId: string,
  returned: {
    readonly outcome: "success" | "canceled" | undefined;
    readonly setupId: string | undefined;
  },
  onReturnHandled: () => void,
  redirect: (url: string) => void = (url) => window.location.assign(url),
) {
  const queryClient = useQueryClient();
  const key = billingKeys.paymentMethods(workspaceId);
  const methods = useQuery({
    queryKey: key,
    queryFn: () => api.paymentMethods(workspaceId),
    retry: false,
  });
  const [busy, setBusy] = useState<BillingPaymentMethodBusy | null>(null);
  const [notice, setNotice] = useState<BillingPaymentMethodNotice | null>(null);
  const [unsavedSetup, setUnsavedSetup] = useState<string | null>(null);

  const begin = (next: BillingPaymentMethodBusy) => {
    setNotice(null);
    setBusy(next);
  };
  const reload = async () => {
    await queryClient.invalidateQueries({ queryKey: key });
    setBusy(null);
  };

  const add = useMutation({
    mutationFn: () => api.startPaymentMethodSetup(workspaceId),
    onMutate: () => begin({ kind: "adding" }),
    // The person leaves for the provider's page; the busy state stays until the browser has gone.
    onSuccess: ({ url }) => redirect(url),
    onError: (failure) => {
      setBusy(null);
      setNotice(noticeOf(failure));
    },
  });
  const save = useMutation({
    mutationFn: (setupId: string) =>
      api.confirmPaymentMethodSetup(workspaceId, setupId),
    onMutate: () => begin({ kind: "confirming" }),
    onSuccess: (saved) => {
      setBusy(null);
      setUnsavedSetup(null);
      setNotice("added");
      queryClient.setQueryData(key, saved);
    },
    onError: (failure, setupId) => {
      const again = canSaveAgain(failure);
      setBusy(null);
      setUnsavedSetup(again ? setupId : null);
      setNotice(again ? "notSaved" : noticeOf(failure));
    },
  });
  const makeDefault = useMutation({
    mutationFn: (method: BillingPaymentMethodDto) =>
      api.setDefaultPaymentMethod(workspaceId, method.id, method.version),
    onMutate: (method) => begin({ kind: "default", id: method.id }),
    onError: (failure) => setNotice(noticeOf(failure)),
    onSettled: reload,
  });
  const remove = useMutation({
    mutationFn: (method: BillingPaymentMethodDto) =>
      api.removePaymentMethod(workspaceId, method.id),
    onMutate: (method) => begin({ kind: "remove", id: method.id }),
    onError: (failure) => setNotice(noticeOf(failure)),
    onSettled: reload,
  });

  const handled = useRef(false);
  const { outcome, setupId } = returned;
  useEffect(() => {
    if (!outcome || handled.current) return;
    handled.current = true;
    if (outcome === "success" && setupId) save.mutate(setupId);
    else setNotice("canceled");
    onReturnHandled();
  }, [outcome, setupId]);

  const state: SectionState<BillingPaymentMethodsDto> = methods.data
    ? { status: "ready", data: methods.data }
    : methods.isError
      ? { status: "error" }
      : { status: "loading" };
  return {
    state,
    busy,
    notice,
    onAdd: () => add.mutate(),
    onSetDefault: (method: BillingPaymentMethodDto) =>
      makeDefault.mutate(method),
    onRemove: (method: BillingPaymentMethodDto) => remove.mutate(method),
    onRetry: () => void methods.refetch(),
    onRetrySave: unsavedSetup ? () => save.mutate(unsavedSetup) : undefined,
  };
}
