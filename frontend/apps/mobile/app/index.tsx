import { View } from "react-native";
import { useRouter } from "expo-router";
import { Button, Screen, Text, useTheme } from "@notrelix/ui-mobile";

export default function IndexScreen() {
  const router = useRouter();
  const theme = useTheme();

  return (
    <Screen
      style={{
        justifyContent: "center",
        alignItems: "center",
        padding: theme.spacing[5],
      }}
    >
      <Text variant="display">Notrelix</Text>
      <Text
        variant="subheading"
        tone="muted"
        style={{ textAlign: "center", marginVertical: theme.spacing[6] }}
      >
        Write like Notion. Plan like Trello. Ship like a pro.
      </Text>
      <View style={{ alignSelf: "stretch", gap: theme.spacing[3] }}>
        <Button title="Sign In" onPress={() => router.push("/sign-in")} />
        <Button
          title="Create Account"
          variant="secondary"
          onPress={() => router.push("/sign-up")}
        />
        {__DEV__ ? (
          <Button
            title="Gallery"
            variant="ghost"
            onPress={() => router.push("/dev/gallery")}
          />
        ) : null}
      </View>
    </Screen>
  );
}
