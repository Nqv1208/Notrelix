import {
  useMobileRuntime,
  useSessionSnapshot,
  type SessionSnapshot,
} from "@notrelix/runtime-mobile";

/** The signed-in state of the app; every screen that guards itself reads it here. */
export function useSession(): SessionSnapshot {
  return useSessionSnapshot(useMobileRuntime().session);
}
