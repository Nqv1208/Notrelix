import React, { useState } from "react";
import {
  KeyboardAvoidingView,
  Platform,
  ScrollView,
  View,
  useWindowDimensions,
} from "react-native";
import Animated, {
  FadeIn,
  FadeInDown,
  FadeOut,
  LinearTransition,
} from "react-native-reanimated";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import {
  Banner,
  Button,
  CodeField,
  Icon,
  IconButton,
  NotrelixLogo,
  PressableScale,
  Text,
  TextField,
  fontFamilyFor,
  useTheme,
} from "@notrelix/ui-mobile";
import {
  SIGN_IN_COPY as copy,
  failureText,
  redirectingText,
} from "./sign-in-copy";
import {
  useSignInFlow,
  type SignInState,
  type SignInStep,
} from "./sign-in-flow";
import type { SignInGateway, Workspace } from "./sign-in-gateway";
import { GitHubMark, GoogleMark, MicrosoftMark } from "./provider-marks";
import { useKeyboardVisible } from "./use-keyboard-visible";
import { WorkspaceList } from "./workspace-list";

export type WebFlow = "sign-up" | "terms" | "privacy";

export interface SignInScreenProps {
  readonly gateway: SignInGateway;
  /** The person is in: the workspace they chose, or the only one (null when they belong to none). */
  readonly onDone: (workspace: Workspace | null) => void;
  /** Pages that open on the web in an in-app browser. */
  readonly onOpenWeb: (flow: WebFlow) => void;
  /** The last session ended on the server: say so above the form. */
  readonly expired?: boolean;
  /** Opens the screen mid-flow (the dev scenarios that screenshot each state). */
  readonly initialState?: Partial<SignInState>;
}

/** Board metrics: iPhone 15 Pro, iPhone SE, and either one with the keyboard up. */
function useMetrics(keyboard: boolean) {
  const insets = useSafeAreaInsets();
  const { height } = useWindowDimensions();
  const short = height < 700;
  return {
    short,
    side: keyboard ? 20 : 24,
    top: insets.top + (keyboard ? 16 : short ? 20 : 32),
    bottom: insets.bottom + (short ? 16 : 0),
    logo: short ? 40 : 52,
    titleTop: keyboard ? 16 : short ? 18 : 24,
    title: keyboard
      ? { fontSize: 24, lineHeight: 30 }
      : short
        ? { fontSize: 26, lineHeight: 34 }
        : { fontSize: 30, lineHeight: 38 },
    fieldTop: keyboard || short ? 20 : 28,
    actionTop: keyboard ? 12 : 16,
    dividerGap: short
      ? ({ marginTop: 18, marginBottom: 14 } as const)
      : ({ marginTop: 24, marginBottom: 20 } as const),
  };
}

const enter = FadeInDown.duration(220);

export function SignInScreen({
  gateway,
  onDone,
  onOpenWeb,
  expired = false,
  initialState,
}: SignInScreenProps): React.ReactNode {
  const theme = useTheme();
  const keyboard = useKeyboardVisible();
  const m = useMetrics(keyboard);
  const flow = useSignInFlow(gateway, initialState);
  const { state } = flow;
  const [showPassword, setShowPassword] = useState(false);
  const failure = state.error ? failureText(state.error) : undefined;
  // A provider sign-in that ended is not about the email field: it is a strip above the form.
  const providerFailure = state.error?.startsWith("provider:")
    ? failure
    : undefined;
  const error = providerFailure ? undefined : failure;
  const step = state.step;

  const bold = fontFamilyFor("sans", "700");
  const semibold = fontFamilyFor("sans", "600");

  // One workspace (or none) needs no picker.
  React.useEffect(() => {
    if (step === "workspaces" && state.workspaces.length <= 1)
      onDone(state.workspaces[0] ?? null);
  }, [step, state.workspaces, onDone]);

  const primary: Record<SignInStep, string> = {
    email: copy.continue,
    password: copy.signIn,
    code: copy.verify,
    forgot: state.forgotSent ? copy.backToSignIn : copy.sendReset,
    workspaces: copy.continue,
  };

  const subtitle =
    step === "password"
      ? state.email
      : step === "code"
        ? state.recovery
          ? copy.recoverySubtitle
          : copy.subtitles.code
        : step === "workspaces"
          ? copy.workspacesOf(state.email, state.workspaces.length)
          : step === "forgot"
            ? copy.subtitles.forgot
            : copy.subtitles.email;

  const backLabel =
    step === "password" || step === "code" || step === "forgot"
      ? copy.back[step]
      : null;
  const inlineBrand = keyboard && step === "email";

  return (
    <View style={{ flex: 1, backgroundColor: theme.colors.panel }}>
      <KeyboardAvoidingView
        style={{ flex: 1 }}
        behavior={Platform.OS === "ios" ? "padding" : undefined}
      >
        <ScrollView
          bounces={false}
          keyboardShouldPersistTaps="handled"
          showsVerticalScrollIndicator={false}
          contentContainerStyle={{
            flexGrow: 1,
            paddingTop: m.top,
            paddingBottom: m.bottom,
            paddingHorizontal: m.side,
          }}
        >
          {providerFailure && step === "email" ? (
            <View style={{ marginBottom: theme.spacing[4] }}>
              <Banner tone="danger" message={providerFailure} />
            </View>
          ) : null}
          {expired && step === "email" && !providerFailure ? (
            <View style={{ marginBottom: theme.spacing[4] }}>
              <Banner tone="warning" message={copy.sessionExpired} />
            </View>
          ) : null}

          {/* Header: the mark on the first step, a back link on the others. */}
          {backLabel ? (
            <Animated.View entering={FadeIn.duration(180)}>
              <PressableScale
                accessibilityRole="button"
                accessibilityLabel={backLabel}
                scaleTo={0.96}
                onPress={flow.back}
                disabled={state.loading}
                style={{
                  alignSelf: "flex-start",
                  flexDirection: "row",
                  alignItems: "center",
                  height: theme.sizes.touchTarget,
                  marginLeft: -10,
                  paddingRight: theme.spacing[3],
                }}
              >
                <Icon name="ChevronLeft" size={26} tone="accent" />
                <Text
                  variant="subheading"
                  tone="accent"
                  style={{ fontSize: 17 }}
                >
                  {backLabel}
                </Text>
              </PressableScale>
            </Animated.View>
          ) : inlineBrand ? (
            <View
              style={{ flexDirection: "row", alignItems: "center", gap: 10 }}
            >
              <NotrelixLogo width={28} />
              <Text
                variant="subheading"
                style={{ fontSize: 17, fontFamily: bold }}
              >
                {copy.wordmark}
              </Text>
            </View>
          ) : step !== "workspaces" ? (
            <NotrelixLogo width={m.logo} accessibilityLabel={copy.wordmark} />
          ) : null}

          <Animated.View
            key={`head-${step}-${state.forgotSent}`}
            entering={enter}
            layout={LinearTransition}
          >
            <Text
              variant="display"
              accessibilityRole="header"
              style={{
                marginTop: backLabel ? 20 : m.titleTop,
                ...m.title,
                fontFamily: bold,
                letterSpacing: -0.02 * m.title.fontSize,
              }}
            >
              {copy.titles[step]}
            </Text>
            {inlineBrand ? null : (
              <Text
                variant="subheading"
                tone="muted"
                style={{
                  marginTop: 6,
                  fontSize:
                    step === "password" || step === "workspaces" ? 16 : 16,
                  lineHeight: 24,
                  fontFamily: fontFamilyFor("sans", "400"),
                }}
              >
                {subtitle}
              </Text>
            )}
          </Animated.View>

          {step === "workspaces" ? (
            <Animated.View entering={enter} style={{ marginTop: 24 }}>
              <WorkspaceList workspaces={state.workspaces} onPick={onDone} />
            </Animated.View>
          ) : (
            <Animated.View layout={LinearTransition}>
              {step === "email" || step === "forgot" ? (
                <Animated.View
                  key={step}
                  entering={enter}
                  style={{ marginTop: m.fieldTop }}
                >
                  <TextField
                    size="lg"
                    label={step === "forgot" ? copy.forgotEmail : copy.email}
                    placeholder={copy.emailPlaceholder}
                    value={state.email}
                    onChangeText={flow.setEmail}
                    error={error}
                    disabled={state.loading}
                    autoCapitalize="none"
                    autoComplete="email"
                    autoCorrect={false}
                    keyboardType="email-address"
                    textContentType="emailAddress"
                    returnKeyType="go"
                    onSubmitEditing={() => flow.submit()}
                  />
                  {step === "forgot" ? (
                    <Text
                      variant="body"
                      tone={state.forgotSent ? "success" : "muted"}
                      accessibilityLiveRegion="polite"
                      style={{ marginTop: 12, fontSize: 14, lineHeight: 20 }}
                    >
                      {state.forgotSent ? copy.forgotSent : copy.forgotNote}
                    </Text>
                  ) : null}
                </Animated.View>
              ) : null}

              {step === "password" ? (
                <Animated.View
                  entering={enter}
                  style={{ marginTop: m.fieldTop }}
                >
                  <TextField
                    size="lg"
                    label={copy.password}
                    value={state.password}
                    onChangeText={flow.setPassword}
                    error={error}
                    disabled={state.loading}
                    autoFocus
                    secureTextEntry={!showPassword}
                    autoCapitalize="none"
                    autoCorrect={false}
                    autoComplete="current-password"
                    textContentType="password"
                    returnKeyType="go"
                    onSubmitEditing={() => flow.submit()}
                    trailing={
                      <IconButton
                        icon={showPassword ? "EyeOff" : "Eye"}
                        accessibilityLabel={
                          showPassword ? copy.hidePassword : copy.showPassword
                        }
                        tone="muted"
                        disabled={state.loading}
                        onPress={() => setShowPassword((shown) => !shown)}
                      />
                    }
                  />
                  <PressableScale
                    accessibilityRole="button"
                    accessibilityLabel={copy.forgot}
                    scaleTo={0.96}
                    onPress={flow.forgot}
                    disabled={state.loading}
                    style={{
                      alignSelf: "flex-start",
                      minHeight: theme.sizes.touchTarget,
                      justifyContent: "center",
                    }}
                  >
                    <Text
                      variant="label"
                      tone="accent"
                      style={{ fontSize: 15, fontFamily: semibold }}
                    >
                      {copy.forgot}
                    </Text>
                  </PressableScale>
                </Animated.View>
              ) : null}

              {step === "code" ? (
                <Animated.View
                  entering={enter}
                  style={{ marginTop: m.fieldTop + 4 }}
                >
                  {state.recovery ? (
                    <TextField
                      size="lg"
                      label={copy.recoveryLabel}
                      value={state.code}
                      onChangeText={flow.setCode}
                      error={error}
                      disabled={state.loading}
                      autoFocus
                      autoCapitalize="characters"
                      autoCorrect={false}
                      returnKeyType="go"
                      onSubmitEditing={() => flow.submit()}
                    />
                  ) : (
                    <>
                      <CodeField
                        label={copy.codeLabel}
                        showLabel={false}
                        value={state.code}
                        onChange={flow.setCode}
                        onComplete={(code) => flow.submit(code)}
                        error={error}
                        disabled={state.loading}
                        autoFocus
                      />
                      <Text
                        variant="body"
                        tone="muted"
                        style={{ marginTop: 12, fontSize: 14, lineHeight: 20 }}
                      >
                        {copy.codeAuto}
                      </Text>
                    </>
                  )}
                  <PressableScale
                    accessibilityRole="button"
                    accessibilityLabel={
                      state.recovery ? copy.useCode : copy.useRecovery
                    }
                    scaleTo={0.96}
                    onPress={flow.toggleRecovery}
                    disabled={state.loading}
                    style={{
                      alignSelf: "flex-start",
                      minHeight: theme.sizes.touchTarget,
                      justifyContent: "center",
                    }}
                  >
                    <Text
                      variant="label"
                      tone="accent"
                      style={{ fontSize: 15, fontFamily: semibold }}
                    >
                      {state.recovery ? copy.useCode : copy.useRecovery}
                    </Text>
                  </PressableScale>
                </Animated.View>
              ) : null}

              <View style={{ marginTop: m.actionTop }}>
                <Button
                  title={primary[step]}
                  loadingTitle={
                    step === "password" ? copy.signingIn : undefined
                  }
                  size="lg"
                  loading={state.loading && !state.provider}
                  disabled={state.loading}
                  onPress={() => flow.submit()}
                />
              </View>
            </Animated.View>
          )}

          <View style={{ flex: 1 }} />

          {step === "email" && !keyboard ? (
            <Animated.View
              entering={FadeIn.duration(180)}
              exiting={FadeOut.duration(120)}
            >
              <View
                style={{
                  flexDirection: "row",
                  alignItems: "center",
                  gap: 12,
                  ...m.dividerGap,
                }}
              >
                <View
                  style={{
                    flex: 1,
                    height: 1,
                    backgroundColor: theme.colors.line,
                  }}
                />
                <Text variant="metadata" tone="muted" style={{ fontSize: 13 }}>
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
              <View style={{ gap: 10 }}>
                {(
                  [
                    [
                      {
                        flow: "github",
                        title: copy.github,
                        variant: "secondary",
                        leading: <GitHubMark />,
                      },
                      {
                        flow: "google",
                        title: copy.google,
                        variant: "secondary",
                        leading: <GoogleMark />,
                      },
                    ],
                    [
                      {
                        flow: "microsoft",
                        title: copy.microsoft,
                        variant: "secondary",
                        leading: <MicrosoftMark />,
                      },
                      {
                        flow: "sso",
                        title: copy.sso,
                        variant: "secondary",
                        icon: "Building2",
                      },
                    ],
                  ] as const
                ).map((row, index) => (
                  <View key={index} style={{ flexDirection: "row", gap: 10 }}>
                    {row.map((item) => (
                      <View key={item.flow} style={{ flex: 1 }}>
                        <Button
                          title={item.title}
                          variant={item.variant}
                          size="social"
                          {...("icon" in item
                            ? { icon: item.icon }
                            : { leading: item.leading })}
                          loading={state.provider === item.flow}
                          disabled={
                            state.loading && state.provider !== item.flow
                          }
                          onPress={() => flow.signInWithProvider(item.flow)}
                        />
                      </View>
                    ))}
                  </View>
                ))}
              </View>
              {state.provider ? (
                <Text
                  variant="metadata"
                  tone="muted"
                  accessibilityLiveRegion="polite"
                  style={{ marginTop: 12, fontSize: 14, textAlign: "center" }}
                >
                  {redirectingText(copy[state.provider])}
                </Text>
              ) : null}
            </Animated.View>
          ) : null}

          {step === "email" && !keyboard ? (
            <View style={{ marginTop: theme.spacing[4], alignItems: "center" }}>
              <View
                style={{
                  flexDirection: "row",
                  alignItems: "center",
                  justifyContent: "center",
                }}
              >
                <Text
                  variant="body"
                  tone="muted"
                  style={{ fontSize: 15, lineHeight: 22 }}
                >
                  {copy.noAccount}
                </Text>
                <PressableScale
                  accessibilityRole="button"
                  accessibilityLabel={copy.signUp}
                  scaleTo={0.96}
                  onPress={() => onOpenWeb("sign-up")}
                  style={{
                    minHeight: theme.sizes.touchTarget,
                    justifyContent: "center",
                    paddingHorizontal: 6,
                  }}
                >
                  <Text
                    variant="label"
                    tone="accent"
                    style={{ fontSize: 15, fontFamily: semibold }}
                  >
                    {copy.signUp}
                  </Text>
                </PressableScale>
              </View>
              <Text
                variant="metadata"
                tone="muted"
                style={{ fontSize: 13, lineHeight: 18, textAlign: "center" }}
              >
                {copy.agree}{" "}
                {(["terms", "privacy"] as const).map((name, index) => (
                  <React.Fragment key={name}>
                    {index === 1 ? ` ${copy.and} ` : null}
                    <Text
                      accessibilityRole="link"
                      accessibilityLabel={copy[name]}
                      onPress={() => onOpenWeb(name)}
                      style={{
                        color: theme.colors.accentInk,
                        fontFamily: fontFamilyFor("sans", "500"),
                      }}
                    >
                      {copy[name]}
                    </Text>
                  </React.Fragment>
                ))}
                .
              </Text>
            </View>
          ) : null}

          {step === "workspaces" ? (
            <View style={{ alignItems: "center" }}>
              <PressableScale
                accessibilityRole="button"
                accessibilityLabel={copy.anotherAccount}
                scaleTo={0.96}
                onPress={flow.useAnotherAccount}
                style={{
                  minHeight: theme.sizes.touchTarget,
                  justifyContent: "center",
                  paddingHorizontal: theme.spacing[3],
                }}
              >
                <Text
                  variant="label"
                  tone="accent"
                  style={{ fontSize: 15, fontFamily: semibold }}
                >
                  {copy.anotherAccount}
                </Text>
              </PressableScale>
            </View>
          ) : null}
        </ScrollView>
      </KeyboardAvoidingView>
    </View>
  );
}
