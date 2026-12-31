import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import type {
  BillingInvoiceProfileDto,
  BillingInvoiceProfileFields,
  BillingInvoiceProfileNotice,
  SectionState,
} from "@notrelix/features-workspace/web";
import { billingKeys } from "./use-billing";

interface InvoiceProfileApi {
  invoiceProfile(workspaceId: string): Promise<BillingInvoiceProfileDto>;
  saveInvoiceProfile(
    workspaceId: string,
    fields: BillingInvoiceProfileFields,
    expectedVersion: number,
  ): Promise<void>;
}

function noticeOf(failure: unknown): BillingInvoiceProfileNotice {
  const refusal = failure as { ruleCode?: unknown; kind?: unknown } | null;
  if (refusal?.ruleCode === "billing.invoice-profile.conflict")
    return "conflict";
  if (refusal?.kind === "validation") return "invalid";
  return refusal?.kind === "forbidden" ? "forbidden" : "failed";
}

export function useInvoiceProfile(api: InvoiceProfileApi, workspaceId: string) {
  const queryClient = useQueryClient();
  const key = billingKeys.invoiceProfile(workspaceId);
  const query = useQuery({
    queryKey: key,
    queryFn: () => api.invoiceProfile(workspaceId),
    retry: false,
  });
  const [notice, setNotice] = useState<BillingInvoiceProfileNotice | null>(
    null,
  );
  const save = useMutation({
    mutationFn: (fields: BillingInvoiceProfileFields) =>
      api.saveInvoiceProfile(workspaceId, fields, query.data?.version ?? 0),
    onMutate: () => setNotice(null),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: key });
      setNotice("saved");
    },
    onError: async (failure) => {
      const refused = noticeOf(failure);
      setNotice(refused);
      // Only a conflict reloads: any other refusal keeps what was typed.
      if (refused === "conflict")
        await queryClient.invalidateQueries({ queryKey: key });
    },
  });

  const state: SectionState<BillingInvoiceProfileDto> = query.data
    ? { status: "ready", data: query.data }
    : query.isError
      ? { status: "error" }
      : { status: "loading" };
  return {
    state,
    saving: save.isPending,
    notice,
    onSave: (fields: BillingInvoiceProfileFields) => save.mutate(fields),
    onRetry: () => void query.refetch(),
  };
}
