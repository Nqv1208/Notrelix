import { expect, test, type Browser, type Page } from "@playwright/test";
import {
  confirmEmailsOf,
  freshMember,
  provisionedWorkspace,
  registerPerson,
} from "./support/fresh-person";
import { setAccountLimit } from "./support/operator-console";
import { apiRead, apiWrite } from "./support/real-session";
import {
  createOwnedWorkspace,
  invitationsOf,
  membersOf,
} from "./support/real-workspace";

/**
 * The one real plan limit of release 0.1.0 (UC-BIL-F01): a new account is on the Free plan, which holds ten member
 * seats. The owner and nine invited people take them; the eleventh person who accepts is refused with the seat
 * message in the pending-invitations menu and nothing is added; a person who already holds a seat in the account is
 * admitted to a second workspace (which an operator has to allow) at the limit; a repeated accept takes no second seat. The people are registered
 * through the public API of the stack, the same way each spec makes its own.
 */
test.setTimeout(600_000);
test.use({
  viewport: { width: 1440, height: 900 },
  // A wrong locator fails in half a minute, not at the end of the test budget.
  actionTimeout: 30_000,
});

const MEMBER_SEATS = 10;

async function person(browser: Browser, label: string) {
  const context = await browser.newContext();
  const page = await context.newPage();
  const registered = await registerPerson(page, label);
  return { context, page, ...registered };
}

/** The owner invites `email` to the workspace and returns the pending invitation's id. */
async function invite(owner: Page, workspaceId: string, email: string) {
  const invited = await apiWrite(
    owner,
    "POST",
    `/workspaces/${workspaceId}/members`,
    { email, role: "Member" },
  );
  expect(invited.status, `invite ${email}`).toBe(201);
  const pending = (await invitationsOf(owner, workspaceId)).find(
    (row) =>
      row.email.toLowerCase() === email.toLowerCase() &&
      row.status === "Pending",
  );
  expect(pending, `pending invitation of ${email}`).toBeDefined();
  return pending!.id;
}

test("the Free plan holds ten member seats: the eleventh person is refused with the seat message and nothing is added, a guest cannot be raised past the limit, a person already seated in the account is admitted at the limit, and a repeated accept takes no second seat", async ({
  browser,
  page,
}) => {
  const owner = await freshMember(page, "seatowner");
  const workspaceId = owner.workspaceId;
  const seated: Awaited<ReturnType<typeof person>>[] = [];
  const cleanup: (() => Promise<void>)[] = [];

  try {
    // Register the nine invited people and the eleventh, then confirm all ten addresses from one read of the backend
    // log: an unconfirmed address cannot accept an invitation.
    const crowd: Awaited<ReturnType<typeof person>>[] = [];
    for (let index = 1; index <= MEMBER_SEATS; index += 1) {
      const one = await person(browser, `seat${index}`);
      cleanup.push(() => one.context.close());
      crowd.push(one);
    }
    await confirmEmailsOf(crowd);
    const eleventh = crowd.pop()!;

    // The owner holds one seat; nine invited people take the rest.
    for (const [position, member] of crowd.entries()) {
      const index = position + 1;
      const invitationId = await invite(page, workspaceId, member.email);
      const accepted = await apiWrite(
        member.page,
        "POST",
        `/invitations/${invitationId}/accept`,
      );
      expect(accepted.status, `accept #${index}`).toBeLessThan(300);
      seated.push(member);
    }
    expect(await membersOf(page, workspaceId)).toHaveLength(MEMBER_SEATS);

    // The owner reads in the invitation dialog that no member seat is free and where the plans are; guests have their own.
    await page.goto(`/workspaces/${workspaceId}/members?tab=invitations`);
    await page.getByRole("button", { name: "Invite people" }).click();
    const dialog = page.getByRole("dialog");
    await expect(
      dialog.getByText(`No member seat is free: all ${MEMBER_SEATS} are taken`),
    ).toBeVisible();
    await expect(
      dialog.getByRole("link", { name: "See plans" }),
    ).toHaveAttribute("href", `/workspaces/${workspaceId}/billing`);
    await dialog.getByRole("combobox", { name: "Role" }).click();
    await page.getByRole("option", { name: "Guest" }).click();
    await expect(
      dialog.getByText("5 of 5 guest seats are free."),
    ).toBeVisible();

    // The eleventh person is invited (the invitation is not a seat) and refused when they accept.
    const eleventhPage = eleventh.page;
    const { id: ownWorkspaceId } = await provisionedWorkspace(eleventhPage);
    const refusedInvitation = await invite(page, workspaceId, eleventh.email);

    // The rail and its invitations live in a workspace; "/" opens Home, which has none.
    await eleventhPage.goto(`/workspaces/${ownWorkspaceId}`);
    await eleventhPage
      .getByRole("button", { name: /open the Notrelix system rail/ })
      .click();
    await eleventhPage
      .getByRole("button", { name: "Pending workspace invitations" })
      .click();
    const accept = eleventhPage.getByRole("button", {
      name: /^Accept the invitation to/,
    });
    await accept.click();
    await expect(
      eleventhPage.getByRole("alert").filter({ hasText: /no free place/ }),
    ).toContainText("ask an account owner to upgrade the plan or free a place");
    // The invitation stays, so it can be accepted once a seat is free; no membership was made.
    await expect(accept).toBeVisible();
    expect(await membersOf(page, workspaceId)).toHaveLength(MEMBER_SEATS);
    expect(
      (await invitationsOf(page, workspaceId)).find(
        (row) => row.id === refusedInvitation,
      )?.status,
    ).toBe("Pending");

    // The same refusal on a retry through the API: a 4xx, never a 5xx, and still ten members.
    const retried = await apiWrite<{ ruleCode?: string; planReason?: string }>(
      eleventhPage,
      "POST",
      `/invitations/${refusedInvitation}/accept`,
    );
    expect(retried.status).toBeGreaterThanOrEqual(400);
    expect(retried.status).toBeLessThan(500);
    expect(retried.data).toMatchObject({
      ruleCode: "Workspaces_Member_SeatUnavailable",
      planReason: "limit_reached",
    });
    expect(await membersOf(page, workspaceId)).toHaveLength(MEMBER_SEATS);

    // The same person joins on a free guest seat, and raising them to Member is the same refusal: no way around the limit.
    const settings = await apiRead<Record<string, unknown>>(
      page,
      `/workspaces/${workspaceId}/settings`,
    );
    const { version } = (
      await apiRead<{ id: string; version: number }[]>(page, "/workspaces")
    ).find((row) => row.id === workspaceId)!;
    const opened = await apiWrite(
      page,
      "PUT",
      `/workspaces/${workspaceId}/settings`,
      { ...settings, allowGuestInvites: true, expectedVersion: version },
    );
    expect(opened.status, "allow guests").toBeLessThan(300);
    const waiting = (await invitationsOf(page, workspaceId)).find(
      (row) => row.id === refusedInvitation,
    )!;
    const asGuest = await apiWrite(
      page,
      "PATCH",
      `/workspaces/${workspaceId}/invitations/${refusedInvitation}/role`,
      { newRole: "Guest", expectedVersion: waiting.version },
    );
    expect(asGuest.status, "offer a guest seat").toBeLessThan(300);
    const joined = await apiWrite(
      eleventhPage,
      "POST",
      `/invitations/${refusedInvitation}/accept`,
    );
    expect(joined.status, "a guest seat is free").toBeLessThan(300);
    const guest = (await membersOf(page, workspaceId)).find(
      (row) => row.role === "Guest",
    )!;
    await page.goto(`/workspaces/${workspaceId}/members`);
    await page
      .getByRole("combobox", { name: `Role for ${guest.name}` })
      .click();
    await page.getByRole("option", { name: /^Member/ }).click();
    await expect(
      page.getByText(/No seat of this plan is free for this role/),
    ).toBeVisible();
    expect(
      (await membersOf(page, workspaceId)).find(
        (row) => row.userId === guest.userId,
      )?.role,
    ).toBe("Guest");

    // A person who already holds a seat in the account joins a second workspace of it at the limit.
    const { accountId } = await apiRead<{ accountId: string }>(
      page,
      "/auth/bootstrap",
    );
    // The Free plan holds one workspace: the second is the same kind of refusal until an operator allows it.
    const capped = await apiWrite<{ errorCode?: string; planReason?: string }>(
      page,
      "POST",
      `/accounts/${accountId}/workspaces`,
      { name: "Second", slug: `second-${Date.now()}`, language: "en" },
    );
    expect(capped.status, "a second workspace on Free").toBe(422);
    expect(capped.data).toMatchObject({ planReason: "limit_reached" });
    await setAccountLimit(browser, accountId, "WORKSPACE_COUNT", 2);
    const second = await createOwnedWorkspace(page, "SeatSecond");
    expect(second.accountId).toBe(accountId);
    const veteran = seated[0]!;
    const secondInvitation = await invite(page, second.id, veteran.email);
    const admitted = await apiWrite(
      veteran.page,
      "POST",
      `/invitations/${secondInvitation}/accept`,
    );
    expect(admitted.status, "a seated person is admitted").toBeLessThan(300);
    expect((await membersOf(page, second.id)).map((m) => m.role)).toContain(
      "Member",
    );
    expect(await membersOf(page, second.id)).toHaveLength(2);

    // A repeated accept of an accepted invitation takes no second seat.
    const again = await apiWrite(
      veteran.page,
      "POST",
      `/invitations/${secondInvitation}/accept`,
    );
    expect(again.status).toBeLessThan(500);
    expect(await membersOf(page, second.id)).toHaveLength(2);
    expect(
      (await membersOf(page, workspaceId)).filter((m) => m.role !== "Guest"),
    ).toHaveLength(MEMBER_SEATS);
  } finally {
    for (const close of cleanup) await close();
  }
});
