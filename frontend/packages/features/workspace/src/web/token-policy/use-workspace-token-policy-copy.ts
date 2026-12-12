import { useLocale } from "@notrelix/i18n";
import {
  workspaceTokenPolicyCopy,
  type WorkspaceTokenPolicyCopy,
} from "./workspace-token-policy.copy";

/** Token policy copy for the active locale (requires the host `I18nProvider`). */
export function useWorkspaceTokenPolicyCopy(): WorkspaceTokenPolicyCopy {
  const { locale } = useLocale();
  return workspaceTokenPolicyCopy(locale);
}
