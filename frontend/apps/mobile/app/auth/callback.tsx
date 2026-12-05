import { Redirect } from "expo-router";

/**
 * `notrelix://auth/callback` is read by the auth browser session, not by a screen. Where the system also hands the
 * link to the router (Android), this keeps it from landing on "unmatched route".
 */
export default function ProviderCallbackRoute() {
  return <Redirect href="/" />;
}
