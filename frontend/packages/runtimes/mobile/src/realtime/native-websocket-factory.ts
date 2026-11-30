import type { WebSocketFactory, WebSocketLike } from "@notrelix/realtime";

/**
 * The native socket. React Native's `WebSocket` takes headers as a third argument, so the bearer token travels in
 * `Authorization`, read at each connect so a rotated token is what the next socket sends.
 */
export function createNativeWebSocketFactory(
  headers: () => Record<string, string> = () => ({}),
): WebSocketFactory {
  const NativeSocket = WebSocket as unknown as new (
    url: string,
    protocols?: string[],
    options?: { headers: Record<string, string> },
  ) => WebSocketLike;
  return (descriptor) =>
    new NativeSocket(descriptor.url, descriptor.protocols as string[], {
      headers: headers(),
    });
}
