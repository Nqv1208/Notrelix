import { Redirect } from "expo-router";

type GalleryModule = typeof import("../../src/dev/gallery");

/**
 * Dev-only component gallery. The `__DEV__` branch is constant-folded in a
 * production bundle, so the gallery module is not shipped.
 */
export default function GalleryRoute() {
  if (!__DEV__) return <Redirect href="/" />;
  // eslint-disable-next-line @typescript-eslint/no-require-imports
  const { Gallery } = require("../../src/dev/gallery") as GalleryModule;
  return <Gallery />;
}
