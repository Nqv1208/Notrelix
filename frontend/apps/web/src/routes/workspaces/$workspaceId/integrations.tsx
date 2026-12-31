import { useCallback, useEffect, useMemo, useState } from "react";
import { useNavigate, useSearch } from "@tanstack/react-router";
import {
  useInfiniteQuery,
  useMutation,
  useQuery,
  useQueryClient,
} from "@tanstack/react-query";
import { toast } from "sonner";
import {
  CalendarLinkSection,
  CalendarUnlinkButton,
  CalendarUnlinkDialog,
  IntegrationAccountChangeDialog,
  IntegrationConnectDialog,
  IntegrationDetailSurface,
  IntegrationDisconnectDialog,
  IntegrationRegenerateDialog,
  IntegrationSecretDialog,
  RepositorySection,
  FeatureUnavailableSurface,
  IntegrationsListSurface,
  WorkspaceSetupFrame,
  formatCopy,
  useFeatureAvailabilityCopy,
  useIntegrationsCopy,
  useWorkspaceTeamsCopy,
  type SectionState,
} from "@notrelix/features-workspace/web";
import { useWorkspaceBoards } from "@notrelix/work-management-state";
import { backendCapabilities } from "@/config/backend-capabilities";
import { useWorkspaceContext } from "@/providers/workspace-provider";
import { useSetupFrame } from "@/shell/workspace/use-setup-frame";
import { useWorkspaceViewer } from "@/shell/workspace/use-workspace-viewer";
import { billingKeys, useBillingApi } from "./billing/use-billing";
import type { IntegrationsSearch } from "../../../router/schemas/integrations-search-schema";
import type { LiveState } from "@notrelix/features-workspace/web";
import {
  accountChangeOf,
  calendarBindingOf,
  detailOf,
  listOf,
  authErrorMessage,
  memberListOf,
  providerNameOf,
  settledResultOf,
  type DetailReads,
} from "./integrations/integrations-view";
import {
  integrationsKeys,
  useIntegrationsApi,
  useIntegrationsLinks,
} from "./integrations/use-integrations";

const ROUTE = "/workspaces/$workspaceId/integrations";

function stateOf<T>(query: {
  data: T | undefined;
  isError: boolean;
}): SectionState<T> {
  return query.data !== undefined
    ? { status: "ready", data: query.data }
    : query.isError
      ? { status: "error" }
      : { status: "loading" };
}

function isKind(error: unknown, kind: string): boolean {
  return (
    typeof error === "object" &&
    error !== null &&
    "kind" in error &&
    error.kind === kind
  );
}

const isForbidden = (error: unknown) => isKind(error, "forbidden");

/** A live read's state: denied when the backend refused it, failed on any other error, loading until it answers. */
const liveStateOf = (read: {
  readonly data: unknown;
  readonly isError: boolean;
  readonly error: unknown;
}): LiveState => {
  if (read.data !== undefined) return "ready";
  if (read.isError) return isForbidden(read.error) ? "denied" : "error";
  return "loading";
};

/**
 * Integrations: the connections in use and the catalog, or one connection when
 * `item` names it; `connect` opens the connect dialog and `disconnect` the
 * confirmation. `connected` and `error` are where the provider's redirect
 * lands the member back.
 */
export function IntegrationsPage() {
  return backendCapabilities.integrations ? (
    <AvailableIntegrationsPage />
  ) : (
    <UnavailableIntegrationsPage />
  );
}

/** Integrations on a backend that has no producer for them yet. */
function UnavailableIntegrationsPage() {
  const copy = useFeatureAvailabilityCopy();
  const teamsCopy = useWorkspaceTeamsCopy();
  const frame = useSetupFrame("integrations");
  return (
    <WorkspaceSetupFrame copy={teamsCopy} frame={frame}>
      <FeatureUnavailableSurface copy={copy} feature="integrations" />
    </WorkspaceSetupFrame>
  );
}

function AvailableIntegrationsPage() {
  const { workspaceId, workspace } = useWorkspaceContext();
  const copy = useIntegrationsCopy();
  const teamsCopy = useWorkspaceTeamsCopy();
  const frame = useSetupFrame("integrations");
  const api = useIntegrationsApi();
  const links = useIntegrationsLinks();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const search: IntegrationsSearch = useSearch({ from: ROUTE });
  const viewer = useWorkspaceViewer(workspaceId);
  const [pollUntil, setPollUntil] = useState(0);
  const [url, setUrl] = useState("");
  const [urlError, setUrlError] = useState<string | null>(null);
  const [secret, setSecret] = useState<string | null>(null);
  const [confirmRegenerate, setConfirmRegenerate] = useState(false);
  const [testDelivery, setTestDelivery] = useState<string | null>(null);
  const locale = document.documentElement.lang || "vi";

  const list = useQuery({
    queryKey: integrationsKeys.list(workspaceId),
    queryFn: () => api.list(workspaceId),
    retry: false,
    // After a test delivery the result lands a moment later: look for it.
    refetchInterval: () => (Date.now() < pollUntil ? 1000 : false),
  });
  const forbidden = isForbidden(list.error);
  const members = useMemo(
    () =>
      new Map(
        (viewer.members.data ?? []).map((member) => [
          member.userId,
          member.name,
        ]),
      ),
    [viewer.members.data],
  );
  const workspaceName = workspace?.name ?? copy.real.workspaceName;
  const now = new Date(list.dataUpdatedAt || Date.now());
  const billingApi = useBillingApi();
  // Only asked when the plan is full: whoever may read billing gets the way to the plans, anyone else is told whom to ask.
  const billingRead = useQuery({
    queryKey: billingKeys.subscription(workspaceId),
    queryFn: () => billingApi.subscription(workspaceId),
    enabled: list.data?.hasRoom === false,
    retry: false,
  });
  const seesBilling = billingRead.isSuccess;
  const listDto = useMemo(
    () =>
      list.data
        ? listOf(list.data, copy, {
            workspaceName,
            now,
            locale,
            members,
            seesBilling,
          })
        : forbidden
          ? memberListOf(workspaceName, now, locale)
          : undefined,
    // `now` follows the data it describes.
    [list.data, forbidden, copy, workspaceName, locale, members, seesBilling],
  );
  const canManage = listDto?.canManage ?? true;
  const itemKey = canManage ? search.item : undefined;
  const connection = list.data?.connections?.find(
    (entry) => entry.id === itemKey,
  );
  // The detail endpoint adds the granted scopes; the page keeps working from the list while it answers or if it fails.
  const detail = useQuery({
    queryKey: integrationsKeys.detail(workspaceId, itemKey ?? ""),
    queryFn: () => api.get(workspaceId, itemKey ?? ""),
    enabled: connection !== undefined,
    retry: false,
  });
  const isWebhookConnection = connection?.provider === "webhook";
  const log = useInfiniteQuery({
    queryKey: [
      ...integrationsKeys.detail(workspaceId, itemKey ?? ""),
      "deliveries",
    ],
    queryFn: ({ pageParam }) =>
      api.deliveries(workspaceId, itemKey ?? "", pageParam),
    initialPageParam: undefined as string | undefined,
    getNextPageParam: (last) => last.nextCursor ?? undefined,
    enabled: isWebhookConnection,
    retry: false,
    refetchInterval: () => (Date.now() < pollUntil ? 1000 : false),
  });
  const logRows = useMemo(
    () => (log.data?.pages ?? []).flatMap((page) => page.items ?? []),
    [log.data],
  );
  // The live panels of the detail: the activity, the rules that use the connection, and the disconnect impact.
  // A denied read is a state of its own; the page keeps working from the list while any of them is loading or failed.
  const activity = useQuery({
    queryKey: [
      ...integrationsKeys.detail(workspaceId, itemKey ?? ""),
      "activity",
    ],
    queryFn: () => api.activity(workspaceId, itemKey ?? ""),
    enabled: connection !== undefined,
    retry: false,
  });
  const usedBy = useQuery({
    queryKey: [
      ...integrationsKeys.detail(workspaceId, itemKey ?? ""),
      "used-by",
    ],
    queryFn: () => api.usedBy(workspaceId, itemKey ?? ""),
    enabled: connection !== undefined,
    retry: false,
  });
  const impact = useQuery({
    queryKey: [
      ...integrationsKeys.detail(workspaceId, itemKey ?? ""),
      "impact",
    ],
    queryFn: () => api.disconnectImpact(workspaceId, itemKey ?? ""),
    enabled: connection !== undefined && search.disconnect === true,
    retry: false,
  });
  // The calendar link of a Google connection: the binding with its sync health, and the provider's calendars for the picker.
  const isCalendar =
    connection?.provider === "google-calendar" &&
    connection.status === "active";
  const bindings = useQuery({
    queryKey: integrationsKeys.calendarBindings(workspaceId),
    queryFn: () => api.calendarBindings(workspaceId),
    enabled: isCalendar,
    retry: false,
    // While a run is in progress the page looks for its end.
    refetchInterval: (query) =>
      query.state.data?.some((b) => b.syncStatus === "syncing") ? 1500 : false,
  });
  const needsPermission = (detail.data?.missingPermissions ?? []).length > 0;
  const providerCalendars = useQuery({
    queryKey: integrationsKeys.providerCalendars(workspaceId, itemKey ?? ""),
    queryFn: () => api.providerCalendars(workspaceId, itemKey ?? ""),
    // Without the permission the provider would refuse: the page asks for it first (UC-INT-C05).
    enabled: isCalendar && !detail.isPending && !needsPermission,
    retry: false,
  });
  const bound = useMemo(
    () => bindings.data?.find((b) => b.connectionId === itemKey) ?? null,
    [bindings.data, itemKey],
  );
  const reads = useMemo<DetailReads>(
    () => ({
      activity: {
        state: liveStateOf(activity),
        rows: activity.data?.items ?? [],
      },
      usedBy: {
        state: liveStateOf(usedBy),
        rows: usedBy.data?.rules ?? [],
      },
      impact: { state: liveStateOf(impact), impact: impact.data ?? null },
    }),
    [activity, usedBy, impact],
  );
  const detailDto = useMemo(
    () =>
      connection
        ? detailOf(connection, copy, {
            now,
            locale,
            members,
            scopes: detail.data?.scopes ?? [],
            missingPermissions: detail.data?.missingPermissions ?? [],
            reads,
            ...(isWebhookConnection
              ? {
                  deliveries: {
                    rows: logRows,
                    state: log.isError
                      ? ("error" as const)
                      : log.data
                        ? ("ready" as const)
                        : ("loading" as const),
                    more: log.hasNextPage,
                    moreBusy: log.isFetchingNextPage,
                  },
                }
              : {}),
          })
        : undefined,
    [
      connection,
      copy,
      locale,
      members,
      reads,
      detail.data,
      isWebhookConnection,
      logRows,
      log.isError,
      log.data,
      log.hasNextPage,
      log.isFetchingNextPage,
    ],
  );

  // The test delivery settles a moment after it was queued: say how it ended.
  useEffect(() => {
    if (testDelivery === null) return;
    const entry = logRows.find((row) => row.id === testDelivery);
    if (!entry || entry.status === "Pending" || entry.status === "Retrying") {
      return;
    }
    setTestDelivery(null);
    setPollUntil(0);
    if (entry.status === "Sent") {
      toast.success(
        formatCopy(copy.testSent, { result: String(entry.responseStatusCode) }),
      );
    } else {
      toast.error(
        formatCopy(copy.real.testFailed, {
          result: settledResultOf(entry, copy).text,
        }),
      );
    }
  }, [testDelivery, logRows, copy]);

  const refresh = useCallback(
    () =>
      queryClient.invalidateQueries({
        queryKey: integrationsKeys.all(workspaceId),
      }),
    [queryClient, workspaceId],
  );
  const setSearch = useCallback(
    (next: IntegrationsSearch, replace = true) =>
      void navigate({
        to: ROUTE,
        params: { workspaceId },
        search: next,
        replace,
      } as never),
    [navigate, workspaceId],
  );
  const failed = () => toast.error(copy.unavailable);
  const accountChange = accountChangeOf(search, copy);

  // The provider's redirect lands here with `connected` or `error`; another provider account is asked about in a dialog, not a toast.
  useEffect(() => {
    if (accountChange) return;
    if (search.connected === undefined && search.error === undefined) return;
    if (search.connected !== undefined) {
      toast.success(
        formatCopy(copy.connected, {
          name: providerNameOf(search.connected, copy),
        }),
      );
      void refresh();
    } else if (search.error !== undefined) {
      toast.error(authErrorMessage(search.error, copy));
    }
    setSearch({});
    // Once per arrival.
  }, [search.connected, search.error]);

  const goAuthorize = useMutation({
    mutationFn: async (input: { provider: string; accept?: boolean }) => {
      const result = await api.authorize(
        workspaceId,
        input.provider,
        input.accept === true,
      );
      window.location.assign(result.authorizeUrl);
    },
    onError: (error) => {
      const refused = (error as { details?: { errorCode?: string } }).details
        ?.errorCode;
      if (refused === "plan.limit_reached") toast.error(copy.planLimit);
      else failed();
    },
  });
  const pause = useMutation({
    mutationFn: (paused: boolean) =>
      paused
        ? api.pause(workspaceId, itemKey ?? "")
        : api.resume(workspaceId, itemKey ?? ""),
    onSuccess: async (_data, paused) => {
      await refresh();
      toast.success(paused ? copy.paused : copy.resumed);
    },
    onError: failed,
  });
  const test = useMutation({
    mutationFn: () => api.test(workspaceId, itemKey ?? ""),
    onSuccess: (result) => {
      setTestDelivery(result.deliveryId);
      setPollUntil(Date.now() + 15_000);
      toast.message(copy.testQueued);
    },
    onError: failed,
  });
  const refreshCalendar = () =>
    queryClient.invalidateQueries({
      queryKey: integrationsKeys.calendarBindings(workspaceId),
    });
  const linkCalendar = useMutation({
    mutationFn: (input: { calendarId: string; direction: string }) =>
      api.linkCalendar(workspaceId, {
        connectionId: itemKey ?? "",
        calendarId: input.calendarId,
        syncDirection: input.direction,
      }),
    onSuccess: async () => {
      await refreshCalendar();
      await refresh();
      toast.success(copy.calendar.saved);
    },
    onError: (error) =>
      toast.error(
        (error as { message?: string }).message?.includes("already")
          ? copy.calendar.alreadyBound
          : copy.calendar.saveFailed,
      ),
  });
  const syncCalendar = useMutation({
    mutationFn: () => api.syncCalendar(bound?.id ?? ""),
    onSuccess: async () => {
      await refreshCalendar();
      toast.message(copy.calendar.syncStarted);
    },
    onError: () => toast.error(copy.calendar.syncFailed),
  });
  const unlinkCalendar = useMutation({
    mutationFn: () => api.unlinkCalendar(bound?.id ?? ""),
    onSuccess: async () => {
      toast.success(copy.calendar.unlinkDialog.done);
      await refreshCalendar();
      await refresh();
      setSearch({}, false);
    },
    onError: () => toast.error(copy.calendar.unlinkDialog.failed),
  });
  const disconnect = useMutation({
    mutationFn: () => api.disconnect(workspaceId, itemKey ?? ""),
    onSuccess: async () => {
      toast.success(
        formatCopy(copy.disconnected, { name: detailDto?.name ?? "" }),
      );
      await refresh();
      setSearch({}, false);
    },
    onError: failed,
  });
  const regenerate = useMutation({
    mutationFn: () =>
      api.regenerateSecret(
        workspaceId,
        itemKey ?? "",
        connection?.version ?? 0,
      ),
    onSuccess: async (result) => {
      setConfirmRegenerate(false);
      setSecret(result.signingSecret);
      await refresh();
    },
    onError: async (error) => {
      setConfirmRegenerate(false);
      // 412: the connection moved on since it was read; read it again so the next try carries the new version.
      const stale = isKind(error, "conflict");
      await refresh();
      toast.error(stale ? copy.regenerateStale : copy.unavailable);
    },
  });
  const changeAddress = useMutation({
    mutationFn: (next: string) =>
      api.changeWebhookAddress(
        workspaceId,
        itemKey ?? "",
        next,
        connection?.version ?? 0,
      ),
    onSuccess: async () => {
      await refresh();
      toast.success(copy.changeAddress.saved);
    },
  });
  /** The refusal to show under the address input, or null once it is saved. */
  const saveAddress = async (next: string): Promise<string | null> => {
    try {
      await changeAddress.mutateAsync(next);
      return null;
    } catch (error) {
      // 412: the connection moved on since it was read; read it again so the next try carries the new version.
      if (isKind(error, "conflict")) await refresh();
      return (
        (error as { message?: string }).message?.trim() ||
        copy.changeAddress.stale
      );
    }
  };
  const connectItem =
    listDto?.catalog.find((entry) => entry.key === search.connect) ?? null;
  const isWebhook = connectItem?.key === "webhook";
  const connectWebhook = useMutation({
    mutationFn: () => api.connectWebhook(workspaceId, url.trim()),
    onSuccess: async (created) => {
      setSecret(created.signingSecret);
      setUrl("");
      setUrlError(null);
      await refresh();
      setSearch({});
    },
    onError: (error) => {
      const refusal = error as {
        message?: string;
        details?: { errorCode?: string };
      };
      setUrlError(
        refusal.details?.errorCode === "plan.limit_reached"
          ? copy.planLimit
          : refusal.message?.trim() || copy.unavailable,
      );
    },
  });

  const isGitHub = connection?.provider === "github";
  const repositories = useQuery({
    queryKey: integrationsKeys.repositories(workspaceId),
    queryFn: () => api.listRepositories(workspaceId),
    enabled: isGitHub && canManage,
    retry: false,
    refetchInterval: (query) =>
      query.state.data?.some((row) => row.importing) ? 3000 : false,
  });
  const reloadRepositories = () =>
    queryClient.invalidateQueries({
      queryKey: integrationsKeys.repositories(workspaceId),
    });
  const linkRepository = useMutation({
    mutationFn: (repository: string) =>
      api.linkRepository(workspaceId, {
        connectionId: itemKey ?? "",
        repository,
      }),
    onSuccess: reloadRepositories,
  });
  const boards = useWorkspaceBoards(workspaceId);
  const syncRepository = useMutation({
    mutationFn: (input: { id: string; boardId: string | null }) =>
      api.setRepositorySync(workspaceId, input.id, input.boardId),
    onSuccess: reloadRepositories,
  });
  const importIssues = useMutation({
    mutationFn: (id: string) => api.importRepositoryIssues(workspaceId, id),
    onSuccess: reloadRepositories,
  });
  const unlinkRepository = useMutation({
    mutationFn: (id: string) => api.unlinkRepository(workspaceId, id),
    onSuccess: reloadRepositories,
    onError: () => toast.error(copy.repositories.failed),
  });

  const body = itemKey ? (
    <IntegrationDetailSurface
      copy={copy}
      links={links}
      state={
        detailDto
          ? { status: "ready", data: detailDto }
          : list.isError
            ? { status: "error" }
            : { status: "loading" }
      }
      busy={false}
      onReload={() => void list.refetch()}
      onReauthorize={() =>
        connection?.provider &&
        goAuthorize.mutate({ provider: connection.provider })
      }
      onDisconnect={() => setSearch({ item: itemKey, disconnect: true })}
      onTest={() => test.mutate()}
      onPause={(paused) => pause.mutate(paused)}
      onRegenerate={() => setConfirmRegenerate(true)}
      {...(canManage &&
      connection?.provider === "webhook" &&
      (connection.status === "active" || connection.status === "paused")
        ? { onChangeAddress: saveAddress }
        : {})}
      onReloadDeliveries={() => void log.refetch()}
      onMoreDeliveries={() => void log.fetchNextPage()}
      {...(isGitHub && canManage
        ? {
            calendar: (
              <RepositorySection
                copy={copy}
                state={
                  repositories.data
                    ? {
                        status: "ready",
                        rows: repositories.data
                          .filter((row) => row.connectionId === itemKey)
                          .map((row) => ({
                            ...row,
                            syncStopped: Boolean(row.syncStoppedReason),
                          })),
                      }
                    : {
                        status: repositories.isError ? "error" : "loading",
                      }
                }
                busy={
                  linkRepository.isPending ||
                  unlinkRepository.isPending ||
                  syncRepository.isPending
                }
                boards={(boards.data ?? []).map((board) => ({
                  id: board.id,
                  name: board.title,
                }))}
                onSync={(id, boardId) =>
                  syncRepository.mutateAsync({ id, boardId }).then(
                    () => true,
                    () => false,
                  )
                }
                onLink={(repository) =>
                  linkRepository.mutateAsync(repository).then(
                    () => true,
                    () => false,
                  )
                }
                onImport={(id) =>
                  importIssues.mutateAsync(id).then(
                    () => true,
                    () => false,
                  )
                }
                onUnlink={(id) => unlinkRepository.mutate(id)}
                onReload={() => void repositories.refetch()}
              />
            ),
          }
        : {})}
      {...(isCalendar && canManage && (!needsPermission || bound)
        ? {
            calendar: (
              <CalendarLinkSection
                copy={copy}
                calendars={
                  providerCalendars.data
                    ? {
                        state: "ready",
                        options: providerCalendars.data.map((entry) => ({
                          id: entry.id ?? "",
                          name: entry.name ?? entry.id ?? "",
                        })),
                      }
                    : {
                        state:
                          providerCalendars.isError || needsPermission
                            ? "error"
                            : "loading",
                      }
                }
                binding={bound ? calendarBindingOf(bound, locale) : null}
                saving={linkCalendar.isPending}
                syncBusy={syncCalendar.isPending}
                onSave={(calendarId, direction) =>
                  linkCalendar.mutate({ calendarId, direction })
                }
                onSync={() => syncCalendar.mutate()}
                onReloadCalendars={() => void providerCalendars.refetch()}
              />
            ),
            ...(bound
              ? {
                  headerExtra: (
                    <CalendarUnlinkButton
                      copy={copy}
                      onClick={() => setSearch({ item: itemKey, unlink: true })}
                    />
                  ),
                }
              : {}),
          }
        : {})}
    />
  ) : (
    <IntegrationsListSurface
      copy={copy}
      links={links}
      locale={locale}
      state={stateOf({
        data: listDto,
        isError: list.isError && !forbidden,
      })}
      onReload={() => void list.refetch()}
      onConnect={(key) => {
        setUrl("");
        setUrlError(null);
        setSearch({ connect: key }, false);
      }}
    />
  );

  return (
    <WorkspaceSetupFrame
      copy={teamsCopy}
      frame={frame}
      only={listDto && !listDto.canManage ? "integrations" : undefined}
      title={listDto && !listDto.canManage ? copy.memberTitle : undefined}
    >
      {body}
      <IntegrationConnectDialog
        copy={copy}
        links={links}
        open={canManage && connectItem !== null}
        item={connectItem}
        workspaceName={workspaceName}
        scope="workspace"
        hideScope
        submitting={connectWebhook.isPending || goAuthorize.isPending}
        onScope={() => undefined}
        onNext={() =>
          isWebhook
            ? connectWebhook.mutate()
            : connectItem && goAuthorize.mutate({ provider: connectItem.key })
        }
        onClose={() => setSearch({})}
        {...(isWebhook
          ? { url: { value: url, error: urlError, onChange: setUrl } }
          : {})}
      />
      <IntegrationAccountChangeDialog
        copy={copy}
        links={links}
        open={canManage && accountChange !== null}
        change={accountChange}
        submitting={goAuthorize.isPending}
        onConfirm={() =>
          search.provider &&
          goAuthorize.mutate({ provider: search.provider, accept: true })
        }
        onClose={() => setSearch({})}
      />
      <IntegrationSecretDialog
        copy={copy}
        links={links}
        open={secret !== null}
        secret={secret}
        onCopy={(value) =>
          navigator.clipboard?.writeText(value) ??
          Promise.reject(new Error("no clipboard"))
        }
        onClose={() => setSecret(null)}
      />
      <IntegrationRegenerateDialog
        copy={copy}
        links={links}
        open={canManage && confirmRegenerate && itemKey !== undefined}
        submitting={regenerate.isPending}
        onConfirm={() => regenerate.mutate()}
        onClose={() => setConfirmRegenerate(false)}
      />
      <CalendarUnlinkDialog
        copy={copy}
        open={canManage && search.unlink === true && bound !== null}
        name={bound?.calendarId ?? ""}
        linkedCount={bound?.linkedEventCount ?? 0}
        submitting={unlinkCalendar.isPending}
        onConfirm={() => unlinkCalendar.mutate()}
        onClose={() => setSearch({ item: itemKey })}
      />
      <IntegrationDisconnectDialog
        copy={copy}
        links={links}
        open={canManage && search.disconnect === true && itemKey !== undefined}
        detail={detailDto ?? null}
        submitting={disconnect.isPending}
        onConfirm={() => disconnect.mutate()}
        onClose={() => setSearch({ item: itemKey })}
      />
    </WorkspaceSetupFrame>
  );
}
