/**
 * @notrelix/work-management-mobile — Work Management screens of the native app:
 * Home, My work, Spaces and the item detail with their pickers. Screens take
 * navigation as callbacks; the data comes from the Work Management hooks
 * through `WorkHostProvider`.
 */

export {
  WorkHostProvider,
  useWorkHost,
  type WorkHost,
  type WorkHostProviderProps,
  type WorkViewer,
} from "./host/work-host";
export { useSpaceTree } from "./data/use-spaces";
export { HomeScreen, type HomeScreenProps } from "./screens/home-screen";
export { MyWorkScreen, type MyWorkScreenProps } from "./screens/my-work-screen";
export { SpacesScreen, type SpacesScreenProps } from "./screens/spaces-screen";
export {
  ItemDetailScreen,
  type ItemDetailScreenProps,
} from "./screens/item-detail-screen";
export { BoardScreen, type BoardScreenProps } from "./screens/board-screen";
export {
  AutomationScreen,
  type AutomationScreenProps,
} from "./automation/automation-screen";
export { AssigneeSheet, DueSheet, StatusSheet } from "./components/sheets";
export { QuickAddSheet } from "./components/quick-add-sheet";

// Placeholders the tab roots replace (the shell lane); removed with them.
export {
  MobileBoardScreen,
  type MobileBoardScreenProps,
} from "./screens/board-screen/mobile-board-screen";
export {
  MobileItemDetailScreen,
  type MobileItemDetailScreenProps,
} from "./screens/item-detail/mobile-item-detail-screen";
export {
  MobileWorkspaceHome,
  type MobileWorkspaceHomeProps,
} from "./screens/workspace-home/mobile-workspace-home";
