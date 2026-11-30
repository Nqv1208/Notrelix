import React from "react";
import Svg, { Path, Rect } from "react-native-svg";
import { providerHex } from "@notrelix/ui-tokens";
import { useTheme } from "@notrelix/ui-mobile";

const hidden = {
  accessibilityElementsHidden: true,
  importantForAccessibility: "no-hide-descendants",
} as const;

/** Apple's glyph, drawn in the button's own foreground so it flips with the theme. */
export function AppleMark(): React.ReactNode {
  const theme = useTheme();
  return (
    <Svg width={18} height={20} viewBox="0 0 24 24" {...hidden}>
      <Path
        fill={theme.colors.onInverse}
        d="M16.37 12.6c-.02-2.2 1.8-3.26 1.88-3.31-1.03-1.5-2.62-1.7-3.18-1.73-1.35-.14-2.64.8-3.33.8-.69 0-1.75-.78-2.88-.76-1.48.02-2.85.86-3.61 2.19-1.54 2.67-.39 6.62 1.1 8.79.73 1.06 1.6 2.25 2.74 2.2 1.1-.04 1.52-.71 2.85-.71 1.33 0 1.7.71 2.87.69 1.18-.02 1.93-1.08 2.65-2.14.84-1.23 1.18-2.42 1.2-2.48-.03-.01-2.3-.88-2.33-3.5zM14.2 6.12c.6-.73 1-1.74.9-2.75-.86.03-1.91.58-2.53 1.3-.55.64-1.04 1.67-.91 2.66.96.07 1.94-.49 2.54-1.21z"
      />
    </Svg>
  );
}

/** Google's four-colour G. */
export function GoogleMark(): React.ReactNode {
  const c = providerHex.google;
  return (
    <Svg width={20} height={20} viewBox="0 0 24 24" {...hidden}>
      <Path
        fill={c.blue}
        d="M21.6 12.2c0-.7-.1-1.3-.2-1.9H12v3.7h5.4a4.6 4.6 0 0 1-2 3v2.5h3.2c1.9-1.7 3-4.3 3-7.3z"
      />
      <Path
        fill={c.green}
        d="M12 22c2.7 0 5-.9 6.6-2.5l-3.2-2.5c-.9.6-2 1-3.4 1-2.6 0-4.8-1.8-5.6-4.1H3.1v2.6A10 10 0 0 0 12 22z"
      />
      <Path
        fill={c.yellow}
        d="M6.4 14c-.2-.6-.3-1.3-.3-2s.1-1.4.3-2V7.4H3.1a10 10 0 0 0 0 9.2z"
      />
      <Path
        fill={c.red}
        d="M12 5.9c1.5 0 2.8.5 3.8 1.5l2.9-2.9A10 10 0 0 0 3.1 7.4L6.4 10c.8-2.3 3-4.1 5.6-4.1z"
      />
    </Svg>
  );
}

/** Microsoft's four squares. */
export function MicrosoftMark(): React.ReactNode {
  const c = providerHex.microsoft;
  return (
    <Svg width={18} height={18} viewBox="0 0 24 24" {...hidden}>
      <Rect x={2} y={2} width={9.5} height={9.5} fill={c.red} />
      <Rect x={12.5} y={2} width={9.5} height={9.5} fill={c.green} />
      <Rect x={2} y={12.5} width={9.5} height={9.5} fill={c.blue} />
      <Rect x={12.5} y={12.5} width={9.5} height={9.5} fill={c.yellow} />
    </Svg>
  );
}
