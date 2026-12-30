import { useMemo } from "react";
import { useQuery } from "@tanstack/react-query";
import type {
  BillingCapabilityDto,
  InviteSeats,
  SeatCheck,
} from "@notrelix/features-workspace/web";
import { billingKeys, useBillingApi, useBillingLinks } from "./use-billing";

function seatsOf(
  rows: readonly BillingCapabilityDto[] | undefined,
  code: string,
): SeatCheck | null {
  const row = rows?.find((entry) => entry.code === code);
  if (!row) return null;
  return { used: row.used, limit: row.isUnlimited ? null : row.limit };
}

/**
 * The seats the invitation dialog shows. Only who may invite asks (`enabled`), and only a billing reader is answered; for anyone else, and while or
 * when the read gives nothing, the dialog says nothing about seats and the invitation works as before.
 */
export function useInviteSeats(
  workspaceId: string,
  enabled: boolean,
): InviteSeats | null {
  const api = useBillingApi();
  const { overview } = useBillingLinks();
  const capabilities = useQuery({
    queryKey: billingKeys.capabilities(workspaceId),
    queryFn: () => api.capabilities(workspaceId),
    enabled,
    retry: false,
  });
  const subscription = useQuery({
    queryKey: billingKeys.subscription(workspaceId),
    queryFn: () => api.subscription(workspaceId),
    enabled,
    retry: false,
  });
  const rows = capabilities.data;
  const onHold = subscription.data?.overdue?.newMembersRefused === true;
  return useMemo(() => {
    if (!enabled || !rows) return null;
    return {
      member: seatsOf(rows, "MEMBER_SEAT"),
      guest: seatsOf(rows, "GUEST_SEAT"),
      onHold,
      billing: overview,
    };
  }, [enabled, rows, onHold, overview]);
}
