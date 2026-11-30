import React, { useId } from "react";
import Svg, { Defs, LinearGradient, Path, Stop } from "react-native-svg";
import { logoHex } from "@notrelix/ui-tokens";

/** The three strokes of the mark, drawn in a 408 x 318 box. */
export const LOGO_STROKE_PATHS = {
  main: "M336.1 186.99L156.821 29.9495C116.321 -7.55052 51.8207 9.44948 40.3233 67.2522L27.6001 137.5C34.6001 122.5 53.1001 117 68.6001 128C116.439 169.786 240.005 278.449 240.005 278.449C298.505 329.949 354.505 299.949 367.823 247.752C367.823 247.752 373.206 218.026 380 179.949C371.1 198.49 349.1 199.49 336.1 186.99Z",
  right:
    "M380.005 179.96C371.1 198.5 349.1 199.5 336.005 186.96L276.505 134.762C281.972 103.325 284.537 86.1995 290.005 54.7624C291.982 40.763 296.401 36.6727 305.505 30.7624L377.505 3.26241C392.005 -4.23777 409.141 1.07168 407.504 20.4597C406.485 32.5378 391.23 117.047 380.005 179.96Z",
  left: "M27.6 137.5C36.5045 118.96 58.5133 118.039 71.6088 130.579L131.109 182.777C125.641 214.214 123.076 231.34 117.609 262.777C115.631 276.776 111.212 280.866 102.109 286.777L30.1087 314.277C15.6087 321.777 -1.52779 316.467 0.10881 297.079C1.12836 285.001 16.3745 200.412 27.6 137.5Z",
} as const;

/** The gradients the strokes are filled with; `uid` keeps two marks on one screen from painting each other. */
export function LogoGradients({ uid }: { uid: string }): React.ReactNode {
  return (
    <Defs>
      <LinearGradient
        id={`${uid}a`}
        x1="52.1001"
        y1="46.9897"
        x2="350.6"
        y2="274.49"
        gradientUnits="userSpaceOnUse"
      >
        <Stop offset="0" stopColor={logoHex.red} />
        <Stop offset="0.25" stopColor={logoHex.coral} />
        <Stop offset="0.5" stopColor={logoHex.gold} />
        <Stop offset="0.75" stopColor={logoHex.sage} />
        <Stop offset="1" stopColor={logoHex.blue} />
      </LinearGradient>
      <LinearGradient
        id={`${uid}b`}
        x1="353.6"
        y1="13.5"
        x2="323.6"
        y2="176"
        gradientUnits="userSpaceOnUse"
      >
        <Stop offset="0" stopColor={logoHex.blue} />
        <Stop offset="1" stopColor={logoHex.blue} stopOpacity="0.9" />
      </LinearGradient>
      <LinearGradient
        id={`${uid}c`}
        x1="54.0133"
        y1="304.039"
        x2="84.0133"
        y2="141.539"
        gradientUnits="userSpaceOnUse"
      >
        <Stop offset="0" stopColor={logoHex.red} />
        <Stop offset="1" stopColor={logoHex.ember} stopOpacity="0.9" />
      </LinearGradient>
    </Defs>
  );
}

export interface NotrelixLogoProps {
  /** Width in points; the mark keeps its 408:318 proportions. `"100%"` fills its parent. */
  readonly width?: number | "100%";
  /** Spoken name; the mark is decorative when omitted. */
  readonly accessibilityLabel?: string;
}

const ASPECT = 318 / 408;

/** The Notrelix mark: same paths and gradients as the web `NotrelixLogoMark`. */
export function NotrelixLogo({
  width = 72,
  accessibilityLabel,
}: NotrelixLogoProps): React.ReactNode {
  // Unique per mark: two marks sharing a gradient id would paint each other.
  const uid = useId().replace(/[^a-zA-Z0-9]/g, "");
  const size =
    width === "100%"
      ? { width: "100%" as const, height: "100%" as const }
      : { width, height: Math.round(width * ASPECT) };
  return (
    <Svg
      {...size}
      viewBox="0 0 408 318"
      fill="none"
      accessible={Boolean(accessibilityLabel)}
      accessibilityRole={accessibilityLabel ? "image" : undefined}
      accessibilityLabel={accessibilityLabel}
      importantForAccessibility={
        accessibilityLabel ? "yes" : "no-hide-descendants"
      }
    >
      <Path d={LOGO_STROKE_PATHS.main} fill={`url(#${uid}a)`} />
      <Path d={LOGO_STROKE_PATHS.right} fill={`url(#${uid}b)`} />
      <Path d={LOGO_STROKE_PATHS.left} fill={`url(#${uid}c)`} />
      <LogoGradients uid={uid} />
    </Svg>
  );
}
