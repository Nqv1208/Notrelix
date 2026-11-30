import { useRouter } from "expo-router";
import { SignInScreen } from "../src/auth/sign-in-screen";

export default function SignInRoute() {
  const router = useRouter();
  return (
    <SignInScreen
      onDone={() => router.replace("/")}
      onSignUp={() => router.push("/sign-up")}
      // Web flows (SSO, forgot password, terms) open in an in-app browser once the session work lands.
      onForgotPassword={() => {}}
      onOpenWeb={() => {}}
    />
  );
}
