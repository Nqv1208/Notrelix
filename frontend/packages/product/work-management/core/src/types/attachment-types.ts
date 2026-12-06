/** Why a web link did not attach, so the panel can say which. */
export type LinkAttachFailure =
  /** Not an absolute http(s) address (found before sending). */
  | "invalid"
  /** The server answered 400. */
  | "rejected"
  /** The server answered 409: the item holds the most attachments it can. */
  | "limitReached"
  | "forbidden"
  | "notFound"
  /** No answer: the network is down. */
  | "offline"
  | "failed";

export type LinkAttachResult =
  | { readonly ok: true }
  | { readonly ok: false; readonly reason: LinkAttachFailure };
