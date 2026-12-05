/**
 * Font loading. Separate subpath (`@notrelix/ui-mobile/fonts`) because it
 * requires the font binaries, which only Metro can resolve. Family names
 * match `fontFamilyFor` in the theme.
 */
import { useFonts } from "expo-font";
import { BeVietnamPro_400Regular } from "@expo-google-fonts/be-vietnam-pro/400Regular";
import { BeVietnamPro_500Medium } from "@expo-google-fonts/be-vietnam-pro/500Medium";
import { BeVietnamPro_600SemiBold } from "@expo-google-fonts/be-vietnam-pro/600SemiBold";
import { BeVietnamPro_700Bold } from "@expo-google-fonts/be-vietnam-pro/700Bold";
import { IBMPlexMono_400Regular } from "@expo-google-fonts/ibm-plex-mono/400Regular";
import { IBMPlexMono_500Medium } from "@expo-google-fonts/ibm-plex-mono/500Medium";

export const NOTRELIX_FONTS = {
  BeVietnamPro_400Regular,
  BeVietnamPro_500Medium,
  BeVietnamPro_600SemiBold,
  BeVietnamPro_700Bold,
  IBMPlexMono_400Regular,
  IBMPlexMono_500Medium,
};

/** `[loaded, error]`: keep the splash up until `loaded || error`. */
export function useNotrelixFonts(): [boolean, Error | null] {
  return useFonts(NOTRELIX_FONTS);
}
