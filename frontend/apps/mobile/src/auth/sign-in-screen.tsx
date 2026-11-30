import React from "react";
import {
  KeyboardAvoidingView,
  Platform,
  Pressable,
  ScrollView,
  View,
} from "react-native";
import Animated, {
  FadeIn,
  FadeInDown,
  FadeOut,
  LinearTransition,
} from "react-native-reanimated";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import {
  Avatar,
  BrandGlow,
  Button,
  CodeField,
  Icon,
  ListRow,
  Text,
  TextField,
  useTheme,
} from "@notrelix/ui-mobile";
import { AuthHero } from "./auth-hero";
import { SIGN_IN_COPY as copy } from "./sign-in-copy";
import { useSignInFlow } from "./sign-in-flow";
import {
  createFakeSignInGateway,
  type SignInGateway,
  type Workspace,
} from "./sign-in-gateway";
import { GoogleMark, MicrosoftMark } from "./provider-marks";
import { useKeyboardVisible } from "./use-keyboard-visible";

export type WebFlow = "google" | "microsoft" | "sso" | "terms" | "privacy";

export interface SignInScreenProps {
  /** Backend seam. Defaults to the local fake. */
  readonly gateway?: SignInGateway;
  readonly onDone: (workspace: Workspace) => void;
  readonly onSignUp: () => void;
  readonly onForgotPassword: () => void;
  /** Flows that open on the web in an in-app browser. */
  readonly onOpenWeb: (flow: WebFlow) => void;
}

const defaultGateway = createFakeSignInGateway();
const enter = FadeInDown.duration(220);

export function SignInScreen({
  gateway = defaultGateway,
  onDone,
  onSignUp,
  onForgotPassword,
  onOpenWeb,
}: SignInScreenProps): React.ReactNode {
  const theme = useTheme();
  const insets = useSafeAreaInsets();
  const keyboard = useKeyboardVisible();
  const flow = useSignInFlow(gateway);
  const { state } = flow;
  const error = state.error ? copy.errors[state.error] : undefined;
  const emailError = state.step === "email" ? error : undefined;
  const passwordError = state.step === "password" ? error : undefined;
  const codeError = state.step === "code" ? error : undefined;

  const primary = {
    email: copy.continue,
    password: copy.signIn,
    code: copy.verify,
    workspaces: copy.continue,
  }[state.step];

  const choose = (workspace: Workspace) => onDone(workspace);

  return (
    <View style={{ flex: 1, backgroundColor: theme.colors.canvas }}>
      <BrandGlow />
      <KeyboardAvoidingView
        style={{ flex: 1 }}
        behavior={Platform.OS === "ios" ? "padding" : undefined}
      >
        <ScrollView
          bounces={false}
          keyboardShouldPersistTaps="handled"
          showsVerticalScrollIndicator={false}
          contentContainerStyle={{ flexGrow: 1 }}
        >
          <View
            style={{
              flex: 1,
              justifyContent: "center",
              paddingTop: insets.top + theme.spacing[4],
            }}
          >
            <AuthHero compact={keyboard} />
          </View>

          <View
            style={{
              gap: theme.spacing[4],
              paddingHorizontal: theme.spacing[6],
              paddingTop: theme.spacing[6],
              paddingBottom: insets.bottom + theme.spacing[4],
              borderTopLeftRadius: theme.radius.xl + 10,
              borderTopRightRadius: theme.radius.xl + 10,
              backgroundColor: theme.colors.panel,
              borderWidth: theme.borderWidth.control,
              borderBottomWidth: 0,
              borderColor: theme.colors.line,
              shadowColor: theme.colors.text,
              shadowOpacity: theme.dark ? 0 : 0.08,
              shadowRadius: 16,
              shadowOffset: { width: 0, height: -4 },
              elevation: 8,
            }}
          >
            <Text variant="page-title" accessibilityRole="header">
              {copy.titles[state.step]}
            </Text>

            {state.step === "workspaces" ? (
              <Animated.View entering={enter} style={{ gap: theme.spacing[2] }}>
                <Text variant="body" tone="muted">
                  {copy.workspaceHelp}
                </Text>
                <View
                  style={{
                    borderRadius: theme.radius.lg,
                    borderWidth: theme.borderWidth.control,
                    borderColor: theme.colors.line,
                    overflow: "hidden",
                  }}
                >
                  {state.workspaces.map((workspace) => (
                    <ListRow
                      key={workspace.id}
                      title={workspace.name}
                      leading={<Avatar name={workspace.name} size={32} />}
                      chevron
                      onPress={() => choose(workspace)}
                    />
                  ))}
                </View>
              </Animated.View>
            ) : (
              <Animated.View
                layout={LinearTransition}
                style={{ gap: theme.spacing[4] }}
              >
                {state.step === "email" ? (
                  <TextField
                    label={copy.email}
                    placeholder={copy.emailPlaceholder}
                    value={state.email}
                    onChangeText={flow.setEmail}
                    error={emailError}
                    disabled={state.loading}
                    autoCapitalize="none"
                    autoComplete="email"
                    autoCorrect={false}
                    keyboardType="email-address"
                    textContentType="emailAddress"
                    returnKeyType="go"
                    onSubmitEditing={() => flow.submit()}
                  />
                ) : (
                  <Animated.View
                    entering={FadeIn.duration(180)}
                    layout={LinearTransition}
                    style={{
                      minHeight: theme.sizes.touchTarget + 4,
                      flexDirection: "row",
                      alignItems: "center",
                      gap: theme.spacing[2],
                      paddingLeft: theme.spacing[3],
                      borderRadius: theme.radius.md,
                      borderWidth: theme.borderWidth.control,
                      borderColor: theme.colors.line,
                      backgroundColor: theme.colors.subtle,
                    }}
                  >
                    <Icon name="Mail" size={18} tone="muted" />
                    <View style={{ flex: 1 }}>
                      <Text variant="subheading" numberOfLines={1}>
                        {state.email}
                      </Text>
                    </View>
                    <Pressable
                      accessibilityRole="button"
                      accessibilityLabel={copy.changeEmail}
                      onPress={flow.changeEmail}
                      disabled={state.loading}
                      style={{
                        minHeight: theme.sizes.touchTarget,
                        minWidth: theme.sizes.touchTarget,
                        alignItems: "center",
                        justifyContent: "center",
                        paddingHorizontal: theme.spacing[3],
                      }}
                    >
                      <Text variant="label" tone="accent">
                        {copy.change}
                      </Text>
                    </Pressable>
                  </Animated.View>
                )}

                {state.step === "password" ? (
                  <Animated.View
                    entering={enter}
                    style={{ gap: theme.spacing[1] }}
                  >
                    <TextField
                      label={copy.password}
                      value={state.password}
                      onChangeText={flow.setPassword}
                      error={passwordError}
                      disabled={state.loading}
                      autoFocus
                      secureTextEntry
                      autoComplete="current-password"
                      textContentType="password"
                      returnKeyType="go"
                      onSubmitEditing={() => flow.submit()}
                    />
                    <Pressable
                      accessibilityRole="button"
                      accessibilityLabel={copy.forgot}
                      onPress={onForgotPassword}
                      style={{
                        alignSelf: "flex-end",
                        minHeight: theme.sizes.touchTarget,
                        justifyContent: "center",
                      }}
                    >
                      <Text variant="label" tone="accent">
                        {copy.forgot}
                      </Text>
                    </Pressable>
                  </Animated.View>
                ) : null}

                {state.step === "code" ? (
                  <Animated.View
                    entering={enter}
                    style={{ gap: theme.spacing[2] }}
                  >
                    <Text variant="body" tone="muted">
                      {state.recovery ? copy.recoveryHelp : copy.codeHelp}
                    </Text>
                    {state.recovery ? (
                      <TextField
                        label={copy.recoveryLabel}
                        value={state.code}
                        onChangeText={flow.setCode}
                        error={codeError}
                        disabled={state.loading}
                        autoFocus
                        autoCapitalize="characters"
                        autoCorrect={false}
                        returnKeyType="go"
                        onSubmitEditing={() => flow.submit()}
                      />
                    ) : (
                      <CodeField
                        label={copy.codeLabel}
                        value={state.code}
                        onChange={flow.setCode}
                        onComplete={(code) => flow.submit(code)}
                        error={codeError}
                        disabled={state.loading}
                        autoFocus
                      />
                    )}
                    <Pressable
                      accessibilityRole="button"
                      accessibilityLabel={
                        state.recovery ? copy.useCode : copy.useRecovery
                      }
                      onPress={flow.toggleRecovery}
                      style={{
                        alignSelf: "flex-start",
                        minHeight: theme.sizes.touchTarget,
                        justifyContent: "center",
                      }}
                    >
                      <Text variant="label" tone="accent">
                        {state.recovery ? copy.useCode : copy.useRecovery}
                      </Text>
                    </Pressable>
                  </Animated.View>
                ) : null}

                <Button
                  title={primary}
                  size="lg"
                  loading={state.loading}
                  onPress={() => flow.submit()}
                />
              </Animated.View>
            )}

            {state.step === "email" ? (
              <Animated.View
                entering={FadeIn.duration(180)}
                exiting={FadeOut.duration(120)}
                style={{ gap: theme.spacing[3] }}
              >
                <View
                  style={{
                    flexDirection: "row",
                    alignItems: "center",
                    gap: theme.spacing[3],
                  }}
                >
                  <View
                    style={{
                      flex: 1,
                      height: 1,
                      backgroundColor: theme.colors.line,
                    }}
                  />
                  <Text variant="metadata" tone="meta">
                    {copy.or}
                  </Text>
                  <View
                    style={{
                      flex: 1,
                      height: 1,
                      backgroundColor: theme.colors.line,
                    }}
                  />
                </View>
                <Button
                  title={copy.google}
                  variant="secondary"
                  size="lg"
                  leading={<GoogleMark />}
                  onPress={() => onOpenWeb("google")}
                />
                <Button
                  title={copy.microsoft}
                  variant="secondary"
                  size="lg"
                  leading={<MicrosoftMark />}
                  onPress={() => onOpenWeb("microsoft")}
                />
                <Button
                  title={copy.sso}
                  variant="secondary"
                  size="lg"
                  icon="Key"
                  onPress={() => onOpenWeb("sso")}
                />
                <View style={{ alignItems: "center" }}>
                  <View
                    style={{
                      flexDirection: "row",
                      alignItems: "center",
                      flexWrap: "wrap",
                      justifyContent: "center",
                    }}
                  >
                    <Text variant="body" tone="muted">
                      {copy.noAccount}
                    </Text>
                    <Pressable
                      accessibilityRole="button"
                      accessibilityLabel={copy.signUp}
                      onPress={onSignUp}
                      style={{
                        minHeight: theme.sizes.touchTarget,
                        justifyContent: "center",
                        paddingHorizontal: theme.spacing[2],
                      }}
                    >
                      <Text variant="label" tone="accent">
                        {copy.signUp}
                      </Text>
                    </Pressable>
                  </View>
                  <View style={{ flexDirection: "row" }}>
                    {(["terms", "privacy"] as const).map((flowName) => (
                      <Pressable
                        key={flowName}
                        accessibilityRole="link"
                        accessibilityLabel={copy[flowName]}
                        onPress={() => onOpenWeb(flowName)}
                        style={{
                          minHeight: theme.sizes.touchTarget,
                          justifyContent: "center",
                          paddingHorizontal: theme.spacing[3],
                        }}
                      >
                        <Text
                          variant="metadata"
                          tone="meta"
                          style={{ textDecorationLine: "underline" }}
                        >
                          {copy[flowName]}
                        </Text>
                      </Pressable>
                    ))}
                  </View>
                </View>
              </Animated.View>
            ) : null}
          </View>
        </ScrollView>
      </KeyboardAvoidingView>
    </View>
  );
}
