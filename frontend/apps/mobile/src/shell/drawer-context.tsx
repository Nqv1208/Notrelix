import React, {
  createContext,
  useCallback,
  useContext,
  useMemo,
  useState,
  type ReactNode,
} from "react";

export type DrawerPanel = "all" | "workspace";

export interface DrawerControls {
  readonly isOpen: boolean;
  /** The panel the drawer opens on; "workspace" unless a caller asks for the all-workspaces summary. */
  readonly panel: DrawerPanel;
  readonly openDrawer: (panel?: DrawerPanel) => void;
  readonly closeDrawer: () => void;
}

const DrawerContext = createContext<DrawerControls>({
  isOpen: false,
  panel: "workspace",
  openDrawer: () => {},
  closeDrawer: () => {},
});

export function DrawerProvider({
  children,
}: {
  children: ReactNode;
}): React.ReactNode {
  const [isOpen, setOpen] = useState(false);
  const [panel, setPanel] = useState<DrawerPanel>("workspace");
  const openDrawer = useCallback((next: DrawerPanel = "workspace") => {
    setPanel(next);
    setOpen(true);
  }, []);
  const closeDrawer = useCallback(() => setOpen(false), []);
  const value = useMemo(
    () => ({ isOpen, panel, openDrawer, closeDrawer }),
    [isOpen, panel, openDrawer, closeDrawer],
  );
  return (
    <DrawerContext.Provider value={value}>{children}</DrawerContext.Provider>
  );
}

export const useDrawer = (): DrawerControls => useContext(DrawerContext);
