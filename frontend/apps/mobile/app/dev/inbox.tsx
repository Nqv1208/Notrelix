import { Redirect } from "expo-router";

type PreviewModule = typeof import("../../src/dev/inbox-preview");

/** Dev-only preview of the Inbox on fixture data; not shipped in a production bundle. */
export default function InboxPreviewRoute() {
  if (!__DEV__) return <Redirect href="/" />;
  // eslint-disable-next-line @typescript-eslint/no-require-imports
  const preview = require("../../src/dev/inbox-preview") as PreviewModule;
  return <preview.InboxPreview />;
}
