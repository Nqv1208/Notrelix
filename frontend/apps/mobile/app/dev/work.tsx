import { Redirect } from "expo-router";

type PreviewModule = typeof import("../../src/dev/work-preview");

/** Dev-only preview of the work screens on fixture data; not shipped in a production bundle. */
export default function WorkPreviewRoute() {
  if (!__DEV__) return <Redirect href="/" />;
  // eslint-disable-next-line @typescript-eslint/no-require-imports
  const preview = require("../../src/dev/work-preview") as PreviewModule;
  return <preview.WorkPreview />;
}
