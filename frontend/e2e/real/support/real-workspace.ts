import {
  expect,
  request,
  type APIRequestContext,
  type Browser,
  type Page,
} from "@playwright/test";
import { devMails } from "./dev-mail";
import { apiRead, apiWrite, realUsers, signIn } from "./real-session";

export type RealUser = (typeof realUsers)[keyof typeof realUsers];

export interface InvitationRow {
  readonly id: string;
  readonly email: string;
  readonly role: string;
  readonly status: string;
  readonly version: number;
}
export interface MemberRow {
  readonly userId: string;
  readonly name: string;
  readonly role: string;
  readonly status: string;
  readonly version: number;
}
interface Paged<T> {
  readonly items: readonly T[];
  readonly nextCursor: string | null;
}

/** A workspace the signed-in person owns, created through the API under a name no other spec uses. */
export async function createOwnedWorkspace(page: Page, label: string) {
  const { accountId } = await apiRead<{ accountId: string }>(
    page,
    "/auth/bootstrap",
  );
  const stamp = `${Date.now()}${Math.floor(Math.random() * 1000)}`;
  const name = `${label} ${stamp}`;
  const created = await apiWrite<string>(
    page,
    "POST",
    `/accounts/${accountId}/workspaces`,
    {
      name,
      slug: `${label.toLowerCase().replace(/\W+/g, "-")}-${stamp}`,
      size: "1-10",
      language: "en",
    },
  );
  expect(created.status, "create workspace").toBe(201);
  return { id: created.data as string, name, accountId };
}

export async function membersOf(page: Page, workspaceId: string) {
  return (
    await apiRead<Paged<MemberRow>>(page, `/workspaces/${workspaceId}/members`)
  ).items;
}

export async function invitationsOf(page: Page, workspaceId: string) {
  return (
    await apiRead<Paged<InvitationRow>>(
      page,
      `/workspaces/${workspaceId}/invitations`,
    )
  ).items;
}

/** Turns the workspace's guest invitations on, as its settings page does. */
export async function allowGuestInvites(ownerPage: Page, workspaceId: string) {
  const path = `/workspaces/${workspaceId}/settings`;
  const settings = await apiRead<Record<string, unknown>>(ownerPage, path);
  if (settings.allowGuestInvites === true) return;
  const { version } = (
    await apiRead<{ id: string; version: number }[]>(ownerPage, "/workspaces")
  ).find((row) => row.id === workspaceId)!;
  const opened = await apiWrite(ownerPage, "PUT", path, {
    ...settings,
    allowGuestInvites: true,
    expectedVersion: version,
  });
  expect(opened.status, "allow guest invitations").toBeLessThan(300);
}

/**
 * The owner invites `user`, who answers from their own session: the
 * invitation is the only way into a workspace, so this is the scene every
 * member spec starts from. Returns the invitee's open page. A workspace starts
 * without guest invitations, so inviting a Guest turns them on first.
 */
export async function joinAs(
  browser: Browser,
  ownerPage: Page,
  workspaceId: string,
  user: RealUser,
  role: "Member" | "Guest",
) {
  if (role === "Guest") await allowGuestInvites(ownerPage, workspaceId);
  const invited = await apiWrite(
    ownerPage,
    "POST",
    `/workspaces/${workspaceId}/members`,
    { email: user.email, role },
  );
  expect(invited.status, `invite ${user.email}`).toBe(201);
  const context = await browser.newContext();
  const page = await context.newPage();
  await signIn(page, user);
  const invitation = (await invitationsOf(ownerPage, workspaceId)).find(
    (row) => row.email === user.email && row.status === "Pending",
  );
  expect(invitation, `pending invitation of ${user.email}`).toBeDefined();
  const accepted = await apiWrite(
    page,
    "POST",
    `/invitations/${invitation!.id}/accept`,
  );
  expect(accepted.status, `accept as ${user.email}`).toBeLessThan(300);
  return { context, page, invitationId: invitation!.id };
}

/**
 * The raw token of the newest invitation e-mail to `email`: no provider runs on
 * a developer machine, so the real-run stack sends mail to its Mailpit sink.
 * `after` skips messages already read (a resend writes a second one).
 */
export async function invitationTokenFor(
  email: string,
  after = 0,
): Promise<{ token: string; count: number }> {
  const tokens = await devMails(email, '/invite#token=([^\\s"<>]+)', after);
  return {
    token: decodeURIComponent(tokens[tokens.length - 1]!),
    count: tokens.length,
  };
}

// The development mail log writes only the first and last character of the local part, so each address
// gets its own pair: a message for another invitation is never taken for this one (260 per run).
let mailCounter = Math.floor(Math.random() * 260);
export function uniqueEmail(label: string) {
  const n = mailCounter++ % 260;
  const first = String.fromCharCode(97 + (n % 26));
  const last = String(Math.floor(n / 26));
  return `${first}-${label}-${Date.now()}${last}@example.com`;
}

const apiUrl = process.env.VITE_API_URL ?? "http://127.0.0.1:58000/api/v1";

/**
 * A client with no session and no page behind it, for the calls a person with
 * only a link makes. It does not share cookies with a page, whose own CSRF
 * bootstrap would otherwise replace the token between the read and the write.
 */
export async function anonymousApi() {
  const context: APIRequestContext = await request.newContext();
  return {
    async post<T>(path: string, body: unknown) {
      const csrf = (await (
        await context.get(`${apiUrl}/auth/csrf`)
      ).json()) as {
        token: string;
      };
      const response = await context.post(`${apiUrl}${path}`, {
        headers: {
          "X-CSRF-Token": csrf.token,
          "Idempotency-Key": crypto.randomUUID(),
          "Content-Type": "application/json",
        },
        data: JSON.stringify(body),
      });
      const text = await response.text();
      return {
        status: response.status(),
        data: text ? (JSON.parse(text) as T) : null,
      };
    },
    dispose: () => context.dispose(),
  };
}
