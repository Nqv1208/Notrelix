import { View } from "react-native";
import { useState } from "react";
import { useRouter } from "expo-router";
import { Button, Screen, Text, TextField, useTheme } from "@notrelix/ui-mobile";

export default function SignUpScreen() {
  const router = useRouter();
  const theme = useTheme();
  const [name, setName] = useState("");
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");

  return (
    <Screen style={{ justifyContent: "center", padding: theme.spacing[5] }}>
      <Text variant="page-title">Create account</Text>
      <Text
        variant="body"
        tone="muted"
        style={{ marginBottom: theme.spacing[8] }}
      >
        Start your free trial today
      </Text>

      <View style={{ gap: theme.spacing[4], marginBottom: theme.spacing[6] }}>
        <TextField
          label="Name"
          placeholder="Your name"
          value={name}
          onChangeText={setName}
        />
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
          placeholder="Create a password"
          value={password}
          onChangeText={setPassword}
          secureTextEntry
        />
        <Button title="Create account" />
      </View>

      <Button
        title="Already have an account? Sign in"
        variant="ghost"
        onPress={() => router.push("/sign-in")}
      />
    </Screen>
  );
}
