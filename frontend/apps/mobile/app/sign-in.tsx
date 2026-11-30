import { View } from "react-native";
import { useState } from "react";
import { useRouter } from "expo-router";
import { Button, Screen, Text, TextField, useTheme } from "@notrelix/ui-mobile";

export default function SignInScreen() {
  const router = useRouter();
  const theme = useTheme();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");

  return (
    <Screen style={{ justifyContent: "center", padding: theme.spacing[5] }}>
      <Text variant="page-title">Welcome back</Text>
      <Text
        variant="body"
        tone="muted"
        style={{ marginBottom: theme.spacing[8] }}
      >
        Sign in to your Notrelix workspace
      </Text>

      <View style={{ gap: theme.spacing[4], marginBottom: theme.spacing[6] }}>
        <TextField
          label="Email"
          placeholder="you@company.com"
          value={email}
          onChangeText={setEmail}
          autoCapitalize="none"
          keyboardType="email-address"
        />
        <TextField
          label="Password"
          placeholder="Enter your password"
          value={password}
          onChangeText={setPassword}
          secureTextEntry
        />
        <Button title="Sign in" />
      </View>

      <Button
        title="Don't have an account? Create one"
        variant="ghost"
        onPress={() => router.push("/sign-up")}
      />
    </Screen>
  );
}
