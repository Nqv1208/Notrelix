import * as WebBrowser from "expo-web-browser";
import type { WebFlow } from "./sign-in-screen";

export interface WebFlowOrigins {
  readonly appUrl: string;
}

/** Where each flow that has no native screen opens: the web app. */
export function webFlowUrl(flow: WebFlow, origins: WebFlowOrigins): string {
  const app = origins.appUrl.replace(/\/$/, "");
  switch (flow) {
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
