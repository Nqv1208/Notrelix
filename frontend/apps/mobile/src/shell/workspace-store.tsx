import React, {
  createContext,
  useCallback,
  useContext,
  useMemo,
  useState,
  type ReactNode,
} from "react";
import { useWorkspacesQuery } from "./shell-queries";
import type { PreferencesStore } from "./preferences-storage";
import { hrefForTab, type TabName, type TabSpec } from "./tabs-model";
import type { ShellWorkspace } from "./workspace-model";

export interface WorkspaceContextValue {
  readonly status: "loading" | "error" | "ready";
  readonly workspaces: readonly ShellWorkspace[];
  /** The workspace every tab reads; null while loading or when the person belongs to none. */
  readonly active: ShellWorkspace | null;
  /** Sets the active workspace and answers where to go: that workspace's last tab. */
  readonly switchTo: (workspaceId: string) => TabSpec["href"];
  readonly rememberTab: (tab: TabName) => void;
  readonly refetch: () => void;
}

const WorkspaceContext = createContext<WorkspaceContextValue | null>(null);

/** The workspace a launch opens: the remembered one while the person still belongs to it, else the first. */
export function pickActiveWorkspace(
  workspaces: readonly ShellWorkspace[],
  remembered: string | null,
): ShellWorkspace | null {
  return workspaces.find((w) => w.id === remembered) ?? workspaces[0] ?? null;
}

export function WorkspaceProvider({
  preferences,
  children,
}: {
  preferences: PreferencesStore;
  children: ReactNode;
}): React.ReactNode {
  const query = useWorkspacesQuery();
  const [chosenId, setChosenId] = useState<string | null>(
    () => preferences.read().activeWorkspaceId,
  );
  const workspaces = useMemo(() => query.data ?? [], [query.data]);
  const active = pickActiveWorkspace(workspaces, chosenId);
  const activeId = active?.id ?? null;

  const switchTo = useCallback(
    (workspaceId: string) => {
      setChosenId(workspaceId);
      preferences.write({ activeWorkspaceId: workspaceId });
      return hrefForTab(preferences.read().lastTab[workspaceId] ?? "index");
    },
    [preferences],
  );
  const rememberTab = useCallback(
    (tab: TabName) => {
      if (!activeId) return;
      const prefs = preferences.read();
      if (prefs.lastTab[activeId] === tab) return;
      preferences.write({ lastTab: { ...prefs.lastTab, [activeId]: tab } });
    },
    [activeId, preferences],
  );
  const refetch = useCallback(() => void query.refetch(), [query]);

  const value = useMemo<WorkspaceContextValue>(
    () => ({
      status: query.isPending ? "loading" : query.isError ? "error" : "ready",
      workspaces,
      active,
      switchTo,
      rememberTab,
      refetch,
    }),
    [
      query.isPending,
      query.isError,
      workspaces,
      active,
      switchTo,
      rememberTab,
      refetch,
    ],
  );
  return (
    <WorkspaceContext.Provider value={value}>
      {children}
    </WorkspaceContext.Provider>
  );
}

export function useWorkspaces(): WorkspaceContextValue {
  const value = useContext(WorkspaceContext);
  if (!value) throw new Error("useWorkspaces needs a WorkspaceProvider");
  return value;
}
