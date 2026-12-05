import { Stack } from "expo-router";

/**
 * The signed-out screens. A person who is already signed in is not bounced out of here: the sign-in flow owns the
 * moment after the password, where it asks which workspace to open.
 */
export default function AuthLayout() {
  return <Stack screenOptions={{ headerShown: false }} />;
}
