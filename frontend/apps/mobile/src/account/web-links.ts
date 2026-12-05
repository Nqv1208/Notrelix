import * as WebBrowser from "expo-web-browser";

/** A web-app path (`/account/security`) as a full URL under the app origin. */
export function appWebUrl(appUrl: string, path: string): string {
  return `${appUrl.replace(/\/$/, "")}${path}`;
}

/** Opens a page of the web app in the in-app browser (SFSafariViewController / Custom Tabs). */
export function openAppWebPage(appUrl: string, path: string): void {
  void WebBrowser.openBrowserAsync(appWebUrl(appUrl, path));
}
