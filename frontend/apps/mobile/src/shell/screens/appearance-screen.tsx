import React from "react";
import { Pressable, View } from "react-native";
import {
  THEME_IDS,
  buildTheme,
  Text,
  useTheme,
  type ThemeId,
} from "@notrelix/ui-mobile";
import {
  effectivePreference,
  type AppearanceState,
} from "../preferences-storage";
import { SettingsGroup, SettingsPage, ToggleRow } from "./settings-ui";

export const THEME_COPY: Record<ThemeId, { tag: string; description: string }> =
  {
    lam: {
      tag: "Mặc định",
      description: "Trung tính, một màu lam cho hành động.",
    },
    "san-ho": {
      tag: "Ấm",
      description: "Hành động màu san hô đậm cho đội sáng tạo.",
    },
    "xo-thom": {
      tag: "Dịu mắt",
      description: "Xanh xám dịu cho phiên làm việc dài.",
    },
    dem: { tag: "Tối", description: "Nền tối trung tính, chữ sáng đạt chuẩn." },
    "tuong-phan-cao": {
      tag: "Trợ năng",
      description: "Viền đậm, chữ đen tuyền, lam sâu.",
    },
  };

export type AppearanceChange =
  | { kind: "follow-system"; on: boolean }
  | { kind: "company-default"; on: boolean }
  | { kind: "pick"; theme: ThemeId };

export function reduceAppearance(
  state: AppearanceState,
  change: AppearanceChange,
): AppearanceState {
  switch (change.kind) {
    case "follow-system":
      return {
        ...state,
        useCompanyDefault: false,
        theme: change.on ? "system" : "lam",
      };
    case "company-default":
      return { ...state, useCompanyDefault: change.on };
    case "pick":
      return { theme: change.theme, useCompanyDefault: false };
  }
}

function Swatch({ id }: { id: ThemeId }) {
  const swatch = buildTheme(id);
  const c = swatch.colors;
  return (
    <View
      accessibilityElementsHidden
      importantForAccessibility="no-hide-descendants"
      style={{
        width: 48,
        height: 48,
        borderRadius: 12,
        backgroundColor: c.canvas,
        borderWidth: 1,
        borderColor: c.lineStrong,
        padding: 8,
        gap: 4,
        justifyContent: "center",
      }}
    >
      <View
        style={{
          width: 22,
          height: 6,
          borderRadius: 3,
          backgroundColor: c.accent,
        }}
      />
      <View
        style={{
          width: 30,
          height: 4,
          borderRadius: 2,
          backgroundColor: c.line,
        }}
      />
      <View
        style={{
          width: 24,
          height: 4,
          borderRadius: 2,
          backgroundColor: c.text,
        }}
      />
    </View>
  );
}

export interface AppearanceViewProps {
  readonly state: AppearanceState;
  readonly onChange: (change: AppearanceChange) => void;
  readonly onBack: () => void;
}

/** Appearance (Appearance board): follow the system, pick one of five colour sets, or use the company default. */
export function AppearanceView({
  state,
  onChange,
  onBack,
}: AppearanceViewProps): React.ReactNode {
  const theme = useTheme();
  // The company default is Lam; it shows as the set in use until the person picks another.
  const inUse: ThemeId | null = state.useCompanyDefault
    ? "lam"
    : state.theme === "system"
      ? null
      : state.theme;
  return (
    <SettingsPage
      title="Giao diện"
      large
      back={{ label: "Tài khoản", onPress: onBack }}
    >
      <SettingsGroup>
        <ToggleRow
          title="Theo hệ thống"
          description="Tự đổi Sáng hoặc Tối theo thiết bị"
          value={effectivePreference(state) === "system"}
          onChange={(on) => onChange({ kind: "follow-system", on })}
        />
      </SettingsGroup>
      <SettingsGroup title="Bộ màu">
        {THEME_IDS.map((id) => {
          const selected = inUse === id;
          const copy = THEME_COPY[id];
          return (
            <Pressable
              key={id}
              accessibilityRole="radio"
              accessibilityLabel={`${buildTheme(id).name}, ${copy.tag}. ${copy.description}`}
              accessibilityState={{
                selected,
                disabled: state.useCompanyDefault,
              }}
              disabled={state.useCompanyDefault}
              onPress={() => onChange({ kind: "pick", theme: id })}
              style={{
                minHeight: 76,
                flexDirection: "row",
                alignItems: "center",
                gap: theme.spacing[3],
                paddingHorizontal: theme.spacing[4],
                paddingVertical: theme.spacing[2],
              }}
            >
              <Swatch id={id} />
              <View style={{ flex: 1, gap: 2 }}>
                <View
                  style={{
                    flexDirection: "row",
                    alignItems: "center",
                    gap: theme.spacing[2],
                  }}
                >
                  <Text variant="subheading">{buildTheme(id).name}</Text>
                  <View
                    style={{
                      paddingHorizontal: theme.spacing[2],
                      borderRadius: theme.radius.md,
                      backgroundColor: theme.colors.subtle,
                    }}
                  >
                    <Text variant="metadata" tone="muted">
                      {copy.tag}
                    </Text>
                  </View>
                </View>
                <Text variant="metadata" tone="muted">
                  {copy.description}
                </Text>
              </View>
              <View
                style={{
                  width: 24,
                  height: 24,
                  borderRadius: 12,
                  borderWidth: selected ? 0 : 2,
                  borderColor: theme.colors.lineStrong,
                  backgroundColor: selected
                    ? theme.colors.accent
                    : "transparent",
                  alignItems: "center",
                  justifyContent: "center",
                }}
              >
                {selected ? (
                  <View
                    style={{
                      width: 10,
                      height: 10,
                      borderRadius: 5,
                      backgroundColor: theme.colors.onAccent,
                    }}
                  />
                ) : null}
              </View>
            </Pressable>
          );
        })}
      </SettingsGroup>
      <SettingsGroup>
        <ToggleRow
          title="Theo bộ mặc định của công ty"
          description="Tắt để dùng bộ màu bạn chọn."
          value={state.useCompanyDefault}
          onChange={(on) => onChange({ kind: "company-default", on })}
        />
      </SettingsGroup>
    </SettingsPage>
  );
}
