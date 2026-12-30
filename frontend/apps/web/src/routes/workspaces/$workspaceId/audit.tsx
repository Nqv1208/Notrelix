import { useCallback, useMemo, useState } from "react";
import {
  AUDIT_EXPORT_TOO_LARGE,
  type AuditLogFilters,
  type AuditLogRow,
} from "@notrelix/features-governance/core";
import {
  createUseAuditLog,
  createUseAuditLogExport,
} from "@notrelix/features-governance/web";
import {
  isWorkspaceAdmin,
  type WorkspaceRole,
} from "@notrelix/features-workspace/core";
import {
  humanizeAuditAction,
  NO_AUDIT_FILTER,
  periodDays,
  useWorkspaceAuditCopy,
  useWorkspaceTeamsCopy,
  WorkspaceAuditSurface,
  type AuditExportState,
  type AuditFilterState,
  type AuditState,
  type AuditViewRow,
} from "@notrelix/features-workspace/web";
import { useLocale } from "@notrelix/i18n";
import { useAppRuntime } from "@notrelix/runtime-web";
import { useWorkspaceContext } from "@/providers/workspace-provider";
import { useSetupFrame } from "@/shell/workspace/use-setup-frame";
import { useWorkspaceViewer } from "@/shell/workspace/use-workspace-viewer";

/** The names of the audit resource kinds a person reads, by their last word ("workspaces.member" = "Member"). */
function targetOf(kind: string | null): string | null {
  if (!kind) return null;
  return humanizeAuditAction(kind.slice(kind.lastIndexOf(".") + 1));
}

/** The line under a rule change: the rule's name (and its old name after a rename), then the reason the platform stopped it. */
function ruleDetail(
  rule: NonNullable<AuditLogRow["rule"]>,
  renamed: string,
): string | null {
  const name =
    rule.name !== null && rule.previousName !== null
      ? renamed
          .replace("{{previous}}", rule.previousName)
          .replace("{{name}}", rule.name)
      : rule.name;
  return [name, rule.reason].filter(Boolean).join(" · ") || null;
}

function statusOf(error: unknown): number | undefined {
  return (error as { status?: number } | null)?.status;
}

/**
 * Audit log of the workspace (UC-GOV-H02, H03). Owner and Admin read it; only the Owner exports. The role shapes
 * what the page offers, the producer authorizes every request: a refusal is drawn as the forbidden state.
 */
export function AuditLogPage() {
  const { workspaceId, workspace } = useWorkspaceContext();
  const teamsCopy = useWorkspaceTeamsCopy();
  const copy = useWorkspaceAuditCopy();
  const frame = useSetupFrame("audit");
  const { locale } = useLocale();
  const viewer = useWorkspaceViewer(workspaceId);
  const { api: runtimeClient } = useAppRuntime();
  const hooks = useMemo(() => {
    const deps = {
      api: runtimeClient.api,
      endpoints: {
        list: runtimeClient.endpoints.workspaces.auditLogs,
        exportCsv: runtimeClient.endpoints.workspaces.auditLogExport,
      },
    };
    return {
      useAudit: createUseAuditLog(deps),
      useExport: createUseAuditLogExport(deps),
    };
  }, [runtimeClient]);

  const [filter, setFilter] = useState<AuditFilterState>(NO_AUDIT_FILTER);
  const [exportState, setExportState] = useState<AuditExportState>("idle");
  const readable = viewer.role === null || isWorkspaceAdmin(viewer.role);
  const owner: WorkspaceRole = "owner";
  const canExport = viewer.role === owner;

  // The period is turned into a date when the filter changes, so a query key is stable while the page is open.
  const [anchor, setAnchor] = useState(() => Date.now());
  const filters = useMemo<AuditLogFilters>(() => {
    const days = periodDays(filter.period);
    return {
      actorUserId: filter.actor || null,
      outcome: filter.outcome === "all" ? null : filter.outcome,
      occurredFrom:
        days === null
          ? null
          : new Date(anchor - days * 86_400_000).toISOString(),
    };
  }, [anchor, filter]);
  const audit = hooks.useAudit(
    workspaceId,
    filters,
    viewer.role !== null && isWorkspaceAdmin(viewer.role),
  );
  const exporter = hooks.useExport(workspaceId);

  const names = useMemo(
    () => new Map((viewer.members.data ?? []).map((m) => [m.userId, m.name])),
    [viewer.members.data],
  );
  const actors = useMemo(
    () =>
      (viewer.members.data ?? [])
        .map((m) => ({ userId: m.userId, name: m.name }))
        .sort((a, b) => a.name.localeCompare(b.name)),
    [viewer.members.data],
  );

  const parts = useMemo(
    () =>
      new Intl.DateTimeFormat(locale === "vi" ? "vi-VN" : "en-GB", {
        day: "2-digit",
        month: "2-digit",
        hour: "2-digit",
        minute: "2-digit",
        hourCycle: "h23",
      }),
    [locale],
  );
  // Built from parts: vi-VN alone formats the day as "28-11".
  const timeOf = useCallback(
    (iso: string) => {
      const at = Object.fromEntries(
        parts.formatToParts(new Date(iso)).map((p) => [p.type, p.value]),
      );
      return `${at.day ?? ""}/${at.month ?? ""} · ${at.hour ?? ""}:${at.minute ?? ""}`;
    },
    [parts],
  );

  const state = useMemo<AuditState>(() => {
    if (viewer.role !== null && !readable)
      return { status: "error", reason: "forbidden" };
    if (audit.isError)
      return statusOf(audit.error) === 403
        ? { status: "error", reason: "forbidden" }
        : { status: "error" };
    if (!audit.rows) return { status: "loading" };
    const rows = audit.rows.map((row): AuditViewRow => {
      const actor =
        row.actorUserId === null
          ? copy.table.system
          : (names.get(row.actorUserId) ?? copy.table.unknownActor);
      return {
        id: row.id,
        time: timeOf(row.occurredAt),
        actor,
        action: row.action,
        target: row.rule ? copy.rule.target : targetOf(row.resourceType),
        detail: row.rule ? ruleDetail(row.rule, copy.rule.renamed) : null,
        outcome:
          row.outcome === "Succeeded"
            ? "succeeded"
            : row.outcome === "Denied"
              ? "denied"
              : "other",
        outcomeText: row.outcome,
      };
    });
    return {
      status: "ready",
      data: {
        rows,
        hasMore: audit.hasMore,
        isFetchingMore: audit.isFetchingMore,
        isMoreError: audit.isMoreError,
      },
    };
  }, [audit, copy, names, readable, timeOf, viewer.role]);

  const onExport = () => {
    setExportState("pending");
    exporter.mutate(filters, {
      onSuccess: (blob) => {
        setExportState("idle");
        const url = URL.createObjectURL(blob);
        const link = document.createElement("a");
        link.href = url;
        link.download = `audit-log-${new Date().toISOString().slice(0, 10)}.csv`;
        link.click();
        setTimeout(() => URL.revokeObjectURL(url), 1000);
      },
      onError: (error) => {
        const code = (error as { ruleCode?: string } | null)?.ruleCode;
        setExportState(
          code === AUDIT_EXPORT_TOO_LARGE
            ? "too-large"
            : statusOf(error) === 403
              ? "forbidden"
              : "failed",
        );
      },
    });
  };

  return (
    <WorkspaceAuditSurface
      copy={copy}
      teamsCopy={teamsCopy}
      frame={{ ...frame, workspaceName: workspace?.name ?? "" }}
      state={state}
      filter={filter}
      actors={actors}
      canExport={canExport}
      exportState={exportState}
      onFilter={(next) => {
        setExportState("idle");
        setAnchor(Date.now());
        setFilter(next);
      }}
      onMore={audit.fetchMore}
      onRetry={audit.refetch}
      onExport={onExport}
    />
  );
}
