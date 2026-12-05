import React from "react";
import Svg, { Path, Rect } from "react-native-svg";
import { providerHex } from "@notrelix/ui-tokens";
import { useTheme } from "@notrelix/ui-mobile";

const hidden = {
  accessibilityElementsHidden: true,
  importantForAccessibility: "no-hide-descendants",
} as const;

/** GitHub's mark, drawn in the button's own text colour so it flips with the theme. */
export function GitHubMark(): React.ReactNode {
  const theme = useTheme();
  return (
    <Svg width={18} height={18} viewBox="0 0 24 24" {...hidden}>
      <Path
        fill={theme.colors.text}
        d="M12 2a10 10 0 0 0-3.16 19.49c.5.09.68-.22.68-.48v-1.7c-2.78.6-3.37-1.34-3.37-1.34-.45-1.16-1.11-1.47-1.11-1.47-.91-.62.07-.6.07-.6 1 .07 1.53 1.03 1.53 1.03.89 1.53 2.34 1.09 2.91.83.09-.65.35-1.09.63-1.34-2.22-.25-4.56-1.11-4.56-4.94 0-1.09.39-1.98 1.03-2.68-.1-.25-.45-1.27.1-2.65 0 0 .84-.27 2.75 1.02a9.6 9.6 0 0 1 5 0c1.91-1.29 2.75-1.02 2.75-1.02.55 1.38.2 2.4.1 2.65.64.7 1.03 1.59 1.03 2.68 0 3.84-2.34 4.68-4.57 4.93.36.31.68.92.68 1.85v2.74c0 .27.18.58.69.48A10 10 0 0 0 12 2z"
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
