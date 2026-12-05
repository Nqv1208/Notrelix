import { useLocale } from "@notrelix/i18n";
import { accountAdminCopy, type AccountAdminCopy } from "./account-admin.copy";

/** Account administration copy for the active locale (requires `I18nProvider`). */
export function useAccountAdminCopy(): AccountAdminCopy {
  return accountAdminCopy(useLocale().locale);
}
