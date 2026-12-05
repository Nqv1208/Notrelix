import { useLocale } from "@notrelix/i18n";
import { useNetworkOnline } from "@/providers/offline-bridge";
import { en, vi } from "@/providers/offline.copy";

/**
 * Says the browser is offline: reads stay on what is loaded and a change is not saved until the connection
 * returns (the web offline policy). Gone as soon as the network is back, when the query layer refetches.
 */
export function OfflineBannerHost() {
  const online = useNetworkOnline();
  const { locale } = useLocale();
  if (online) return null;
  const text = (locale === "vi" ? vi : en).banner;
  return (
    <div
      role="status"
      data-f="offline-banner"
      className="mx-4 mt-3 rounded-lg bg-warning-subtle px-3.5 py-2.5 text-compact text-warning-subtle-foreground"
    >
      <b className="font-semibold">{text.title}</b> {text.text}
    </div>
  );
}
