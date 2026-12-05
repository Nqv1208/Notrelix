import { getRandomValues, randomUUID } from "expo-crypto";
import { installCryptoPolyfill } from "./crypto-polyfill";

// Imported first by the root layout: the shared state and contracts packages
// call crypto.randomUUID() for idempotency and correlation ids, and Hermes has none.
installCryptoPolyfill(globalThis as never, { randomUUID, getRandomValues });
