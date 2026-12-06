import { useMemo, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { workspaceQueryKey } from "@notrelix/query";
import { useAppRuntime } from "@notrelix/runtime-web";
import {
  DEFAULT_REPORT_WEEKS,
  WorkReportSurface,
  useFeatureAvailabilityCopy,
  type WorkReportState,
} from "@notrelix/features-workspace/web";
import { useWorkspaceContext } from "@/providers/workspace-provider";
import { useWorkspaceViewer } from "@/shell/workspace/use-workspace-viewer";
import {
  createWorkReportApi,
  type WorkReportApiClient,
} from "./work-report-api";

function isForbidden(error: unknown): boolean {
  return (
    typeof error === "object" &&
    error !== null &&
    "kind" in error &&
    error.kind === "forbidden"
  );
}

/**
 * The read-only work report: across the boards the person can read, or one board. People who manage
 * spaces can narrow it to a department; the server decides, a refusal is shown as such.
 */
export function WorkReportPage() {
  const { workspaceId } = useWorkspaceContext();
  const { api: runtimeClient } = useAppRuntime();
  const copy = useFeatureAvailabilityCopy();
  const api = useMemo(
    () =>
      createWorkReportApi(runtimeClient.api as unknown as WorkReportApiClient),
    [runtimeClient],
  );
  const [boardId, setBoardId] = useState<string | null>(null);
  const [spaceId, setSpaceId] = useState<string | null>(null);
  const [personId, setPersonId] = useState<string | null>(null);
  const [weeks, setWeeks] = useState<number>(DEFAULT_REPORT_WEEKS);
  // A person who may not list members has no person filter.
  const members = useWorkspaceViewer(workspaceId).members.data;
  const people = useMemo(
    () =>
      members?.map((member) => ({ id: member.userId, name: member.name })) ??
      undefined,
    [members],
  );

  const boards = useQuery({
    queryKey: workspaceQueryKey(workspaceId, "work-report", "boards"),
    queryFn: () => api.boards(workspaceId),
    retry: false,
  });
  const departments = useQuery({
    queryKey: workspaceQueryKey(workspaceId, "work-report", "departments"),
    queryFn: () => api.departments(workspaceId),
    retry: false,
  });
  const report = useQuery({
    queryKey: workspaceQueryKey(workspaceId, "work-report", "report", {
      boardId,
      spaceId,
      weeks,
      personId,
    }),
    queryFn: () =>
      boardId
        ? api.board(boardId, weeks, personId)
        : api.workspace(workspaceId, spaceId, weeks, personId),
    retry: false,
  });

  const state: WorkReportState = report.data
    ? { status: "ready", data: report.data }
    : report.isError
      ? isForbidden(report.error)
        ? { status: "forbidden" }
        : { status: "error" }
      : { status: "loading" };

  return (
    <div className="p-7">
      <WorkReportSurface
        copy={copy}
        state={state}
        scope={{
          boards: boards.data ?? [],
          boardId,
          spaces: departments.data?.length ? departments.data : undefined,
          spaceId,
          people,
          personId,
          weeks,
        }}
        onBoard={setBoardId}
        onSpace={setSpaceId}
        onPerson={setPersonId}
        onWeeks={setWeeks}
        onRetry={() => void report.refetch()}
      />
    </div>
  );
}
