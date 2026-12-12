import { useLocale } from "@notrelix/i18n";
import {
  workspaceAuditCopy,
  type WorkspaceAuditCopy,
} from "./workspace-audit.copy";

/** Audit log copy for the active locale (requires the host `I18nProvider`). */
export function useWorkspaceAuditCopy(): WorkspaceAuditCopy {
  const { locale } = useLocale();
  return workspaceAuditCopy(locale);
}
