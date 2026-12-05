import * as Crypto from "expo-crypto";
import * as WebBrowser from "expo-web-browser";
import type { NativeSignInPlatform } from "./sign-in-gateway";

/** PKCE from expo-crypto, the authorize page in the system's auth browser (ASWebAuthenticationSession / Custom Tabs). */
export const expoNativeSignInPlatform: NativeSignInPlatform = {
  crypto: {
    randomBytes: (count) => Crypto.getRandomBytes(count),
    sha256Base64: (text) =>
      Crypto.digestStringAsync(Crypto.CryptoDigestAlgorithm.SHA256, text, {
        encoding: Crypto.CryptoEncoding.BASE64,
      }),
  },
  async openAuthSession(url, returnUri) {
    const result = await WebBrowser.openAuthSessionAsync(url, returnUri);
    return result.type === "success" ? result.url : null;
  },
  dismissAuthSession: () => WebBrowser.dismissAuthSession(),
};
