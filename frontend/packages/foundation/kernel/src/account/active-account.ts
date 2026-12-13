let activeAccountId: string | null = null;

/**
 * The Account the person acts in, for plain functions (the services that name it in `X-Account-Id`) that
 * cannot read a React context. The host sets it while it renders, before any child can start a request.
 */
export function getActiveAccountId(): string | null {
  return activeAccountId;
}

export function setActiveAccountId(accountId: string | null): void {
  activeAccountId = accountId;
}
