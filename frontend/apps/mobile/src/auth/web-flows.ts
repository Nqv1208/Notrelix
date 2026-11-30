import * as WebBrowser from "expo-web-browser";
import type { WebFlow } from "./sign-in-screen";

export interface WebFlowOrigins {
  readonly apiUrl: string;
  readonly appUrl: string;
}

/** Where each flow that is not native yet opens: the provider redirect on the API, the rest on the web app. */
export function webFlowUrl(flow: WebFlow, origins: WebFlowOrigins): string {
  const app = origins.appUrl.replace(/\/$/, "");
  const api = origins.apiUrl.replace(/\/$/, "");
  switch (flow) {
    case "apple":
    case "google":
    case "microsoft":
      return `${api}/auth/oauth/${flow}/start`;
    case "sso":
      return `${app}/sign-in`;
    case "sign-up":
      return `${app}/sign-up`;
    case "terms":
      return `${app}/terms`;
    case "privacy":
      return `${app}/privacy`;
  }
}

/** Opens a web flow in the in-app browser (SFSafariViewController / Custom Tabs). */
export function openWebFlow(flow: WebFlow, origins: WebFlowOrigins): void {
  void WebBrowser.openBrowserAsync(webFlowUrl(flow, origins));
}
