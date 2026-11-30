import { useLocalSearchParams } from "expo-router";
import { SignInScenario } from "../../src/dev/sign-in-scenarios";

/** Dev only: one sign-in state per `?scenario=` (see SIGN_IN_SCENARIOS). */
export default function SignInScenarioRoute() {
  const { scenario } = useLocalSearchParams<{ scenario?: string }>();
  return <SignInScenario name={scenario ?? "email"} />;
}
