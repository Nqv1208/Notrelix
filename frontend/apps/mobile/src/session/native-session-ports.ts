import * as SecureStore from "expo-secure-store";
import { File, Paths } from "expo-file-system";
import type {
  FirstLaunchMarker,
  RefreshTokenVault,
} from "@notrelix/runtime-mobile";

const KEY = "notrelix.refresh-token";

/**
 * The refresh token in the Keychain / Keystore. `WHEN_UNLOCKED_THIS_DEVICE_ONLY` keeps it out of backups and off
 * other devices, and unreadable while the phone is locked.
 */
export const secureVault: RefreshTokenVault = {
  read: () => SecureStore.getItemAsync(KEY),
  write: (token) =>
    SecureStore.setItemAsync(KEY, token, {
      keychainAccessible: SecureStore.WHEN_UNLOCKED_THIS_DEVICE_ONLY,
    }),
  clear: () => SecureStore.deleteItemAsync(KEY),
};

/** A file in app storage: an uninstall deletes it, the Keychain survives one, so its absence means a fresh install. */
const marker = new File(Paths.document, "notrelix-launched");

export const fileFirstLaunch: FirstLaunchMarker = {
  isFirstLaunch: async () => !marker.exists,
  markLaunched: async () => {
    marker.create({ intermediates: true, overwrite: true });
  },
};
