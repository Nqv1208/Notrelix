import { Redirect } from "expo-router";

type PreviewModule = typeof import("../../src/dev/chat-preview");

/** Dev-only preview of the Chat screens on fixture data; not shipped in a production bundle. */
export default function ChatPreviewRoute() {
  if (!__DEV__) return <Redirect href="/" />;
  // eslint-disable-next-line @typescript-eslint/no-require-imports
  const preview = require("../../src/dev/chat-preview") as PreviewModule;
  return <preview.ChatPreview />;
}
