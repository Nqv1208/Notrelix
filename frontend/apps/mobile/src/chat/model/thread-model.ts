/** The reply on its way (or failed) as a line under the thread: the mutation's own state, no cache entry. */
export function pendingReply(
  status: "idle" | "pending" | "success" | "error",
  content: string | undefined,
): { readonly content: string; readonly failed: boolean } | null {
  if (content === undefined) return null;
  if (status === "pending") return { content, failed: false };
  if (status === "error") return { content, failed: true };
  return null;
}
