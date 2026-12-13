import { useLocale } from "@notrelix/i18n";
import {
  accountAccountsCopy,
  type AccountAccountsCopy,
} from "./account-accounts.copy";

/** Copy of the accounts page for the active locale (needs `I18nProvider`). */
export function useAccountAccountsCopy(): AccountAccountsCopy {
  return accountAccountsCopy(useLocale().locale);
}
