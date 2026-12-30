import { expect, test, type Page } from "@playwright/test";
import {
  confirmEmailInDatabase,
  freshMember,
  registerPerson,
} from "./support/fresh-person";
import { moveAccountToPlan } from "./support/operator-console";
import { apiRead, apiWrite } from "./support/real-session";
import { invitationsOf, membersOf } from "./support/real-workspace";

test.use({ viewport: { width: 1440, height: 900 } });
test.setTimeout(240_000);

/** A custom role of the account that adds `action`; the account is named by the header the roles page sends. */
async function createRole(
  owner: Page,
  accountId: string,
  name: string,
  action: string,
) {
  const apiUrl = process.env.VITE_API_URL ?? "http://127.0.0.1:28000/api/v1";
  const { token } = (await (
    await owner.request.get(`${apiUrl}/auth/csrf`)
  ).json()) as { token: string };
  const response = await owner.request.post(`${apiUrl}/accounts/roles`, {
    headers: {
      "X-CSRF-Token": token,
      "Idempotency-Key": crypto.randomUUID(),
      "X-Account-Id": accountId,
    },
    data: {
      name,
      description: null,
      baseRole: "Member",
      addedActions: [action],
      removedActions: [],
    },
  });
  expect(response.status(), `create the role ${name}`).toBe(201);
  const made = (await response.json()) as { id: string } | string;
  return typeof made === "string" ? made : made.id;
}

test("an account owner delegates billing through a custom role: the delegate who may only see it changes nothing, the one who may manage it can, and loses it with the role", async ({
  browser,
  page,
}) => {
  const owner = await freshMember(page, "delegator");
  const { accountId } = await apiRead<{ accountId: string }>(
    page,
    "/auth/bootstrap",
  );
  await moveAccountToPlan(browser, accountId, "Enterprise r1");

  const context = await browser.newContext();
  try {
    const delegate = await context.newPage();
    const person = await registerPerson(delegate, "delegate");
    confirmEmailInDatabase(person.email);
    expect(
      (
        await apiWrite(
          page,
          "POST",
          `/workspaces/${owner.workspaceId}/members`,
          { email: person.email, role: "Member" },
        )
      ).status,
    ).toBe(201);
    const invitation = (await invitationsOf(page, owner.workspaceId)).find(
      (row) => row.email.toLowerCase() === person.email.toLowerCase(),
    )!;
    expect(
      (await apiWrite(delegate, "POST", `/invitations/${invitation.id}/accept`))
        .status,
    ).toBeLessThan(300);
    const member = (await membersOf(page, owner.workspaceId)).find(
      (row) => row.role === "Member",
    )!;
    const customRole = `/workspaces/${owner.workspaceId}/members/${member.userId}/custom-role`;
    const give = async (roleId: string) =>
      expect(
        (await apiWrite(page, "PUT", customRole, { roleId })).status,
      ).toBeLessThan(300);

    const billing = `/workspaces/${owner.workspaceId}/billing`;
    const forbidden = delegate.getByRole("heading", {
      name: "You cannot see billing",
    });
    const manage = delegate.getByRole("button", { name: "Manage billing" });
    const viewOnly = delegate.getByText(
      "You can see billing but not change it.",
    );
    await delegate.goto(billing);
    await expect(forbidden).toBeVisible();

    await give(
      await createRole(page, accountId, "Billing reader", "ViewBilling"),
    );
    await delegate.goto(billing);
    await expect(viewOnly).toBeVisible();
    await expect(manage).toHaveCount(0);

    await give(
      await createRole(page, accountId, "Billing manager", "ManageBilling"),
    );
    await delegate.goto(billing);
    await expect(manage).toBeVisible();
    await expect(viewOnly).toHaveCount(0);
    await expect(delegate.getByText(/^Through a role/)).toBeVisible();

    expect((await apiWrite(page, "DELETE", customRole)).status).toBeLessThan(
      300,
    );
    await delegate.goto(billing);
    await expect(forbidden).toBeVisible();
  } finally {
    await context.close();
  }
});
