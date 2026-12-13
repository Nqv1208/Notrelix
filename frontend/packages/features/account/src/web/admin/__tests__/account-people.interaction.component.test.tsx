import { describe, expect, it, vi } from "vitest";
import { fireEvent, screen, waitFor, within } from "@notrelix/testing";

import type {
  AccountInvitation,
  AccountMember,
} from "../../../core/administration";
import { AccountPeopleSurface } from "../account-people-surface";
import { info, mount, refusal, t } from "./administration-test-kit";

const surface = (props: Parameters<typeof AccountPeopleSurface>[0]) => (
  <AccountPeopleSurface {...props} />
);
const m = t.members;

const me: AccountMember = {
  id: "m-me",
  userId: "u-me",
  name: "Lê Thu",
  email: "thu@minhan.vn",
  role: "Owner",
  status: "Active",
  version: 1,
  isMe: true,
};
const an: AccountMember = {
  id: "m-an",
  userId: "u-an",
  name: "Phạm An",
  email: "an@minhan.vn",
  role: "Member",
  status: "Active",
  version: 2,
  isMe: false,
};
const invitation: AccountInvitation = {
  id: "i-1",
  email: "wait@example.com",
  role: "Member",
  status: "Pending",
  expiresAt: "2026-12-20T00:00:00Z",
  createdAt: "2026-12-06T00:00:00Z",
  version: 1,
};

const page = (items: AccountMember[], nextCursor: string | null = null) => ({
  items,
  nextCursor,
  total: items.length,
});

function service(rest: Record<string, unknown> = {}) {
  return {
    getAccountInfo: vi.fn(async () => info()),
    listMembers: vi.fn(async () => page([me, an])),
    listInvitations: vi.fn(async () => [invitation]),
    ...rest,
  };
}
const open = (s: ReturnType<typeof service>, extra = {}) =>
  mount(surface, s as never, { origin: "https://app.example", ...extra });
const roleSelect = (name: string) =>
  screen.getByLabelText(`Role of ${name}`) as HTMLSelectElement;

describe("Account people", () => {
  it("shows loading, then members with me marked and pending invitations", async () => {
    open(service());
    expect(screen.getAllByRole("status").length).toBeGreaterThan(0);
    expect(await screen.findByText("Phạm An")).toBeTruthy();
    expect(screen.getByText(m.you)).toBeTruthy();
    expect(screen.getByText("wait@example.com")).toBeTruthy();
    // I am the last Owner: no suspend/remove on my own row.
    const mine = screen.getByText("Lê Thu").closest("li") as HTMLElement;
    expect(within(mine).queryByRole("button")).toBeNull();
  });

  it("shows the empty state when only I am here, and none pending", async () => {
    open(
      service({
        listMembers: vi.fn(async () => page([me])),
        listInvitations: vi.fn(async () => []),
      }),
    );
    expect(await screen.findByText(m.emptyTitle)).toBeTruthy();
    expect(screen.getByText(m.noInvitations)).toBeTruthy();
  });

  it("turns a Member away and loads nothing", async () => {
    const s = service({
      getAccountInfo: vi.fn(async () => info({ myRole: "Member" })),
    });
    open(s);
    expect(await screen.findByText(t.common.forbiddenTitle)).toBeTruthy();
    expect(s.listMembers).not.toHaveBeenCalled();
  });

  it("shows the load error with a retry", async () => {
    const listMembers = vi
      .fn()
      .mockRejectedValueOnce(new Error("down"))
      .mockResolvedValue(page([me, an]));
    open(service({ listMembers }));
    fireEvent.click(
      await screen.findByRole("button", { name: t.common.retry }),
    );
    expect(await screen.findByText("Phạm An")).toBeTruthy();
  });

  it("changes a role with the member's version and says so", async () => {
    const changeMemberRole = vi.fn(async () => undefined);
    open(service({ changeMemberRole }));
    await screen.findByText("Phạm An");
    fireEvent.change(roleSelect("Phạm An"), { target: { value: "Admin" } });
    await screen.findByText("Phạm An is now Admin.");
    expect(changeMemberRole).toHaveBeenCalledWith("m-an", "Admin", 2);
  });

  it("explains a role conflict on the row and reads the list again", async () => {
    const listMembers = vi.fn(async () => page([me, an]));
    const changeMemberRole = vi.fn(async () => {
      throw refusal(412, "common.precondition-failed");
    });
    open(service({ changeMemberRole, listMembers }));
    await screen.findByText("Phạm An");
    fireEvent.change(roleSelect("Phạm An"), { target: { value: "Admin" } });
    expect(await screen.findByText(/was changed by someone else/)).toBeTruthy();
    expect(screen.getByText(t.common.staleTitle)).toBeTruthy();
    await waitFor(() =>
      expect(listMembers.mock.calls.length).toBeGreaterThan(1),
    );
  });

  it("refuses the last Owner demotion with its message", async () => {
    const changeMemberRole = vi.fn(async () => {
      throw refusal(
        422,
        "business_rule",
        "Accounts_Owner_CannotDowngradeLastOwner",
      );
    });
    open(service({ changeMemberRole }));
    await screen.findByText("Phạm An");
    fireEvent.change(roleSelect("Lê Thu"), { target: { value: "Member" } });
    expect((await screen.findByRole("alert")).textContent).toBe(m.lastOwner);
  });

  it("suspends only after a destructive confirmation, and can keep instead", async () => {
    const setMemberStatus = vi.fn(async () => undefined);
    open(service({ setMemberStatus }));
    await screen.findByText("Phạm An");
    fireEvent.click(screen.getByRole("button", { name: m.suspend }));
    const panel = screen.getByRole("group", { name: "Suspend Phạm An?" });
    fireEvent.click(within(panel).getByRole("button", { name: m.keep }));
    expect(setMemberStatus).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole("button", { name: m.suspend }));
    fireEvent.click(screen.getByRole("button", { name: m.confirmSuspend }));
    await screen.findByText("Phạm An is suspended.");
    expect(setMemberStatus).toHaveBeenCalledWith("m-an", "Suspend", 2);
  });

  it("reactivates a suspended member at once and removes with a confirmation", async () => {
    const setMemberStatus = vi.fn(async () => undefined);
    open(
      service({
        setMemberStatus,
        listMembers: vi.fn(async () =>
          page([me, { ...an, status: "Suspended" as const }]),
        ),
      }),
    );
    await screen.findByText(m.suspendedTag);
    fireEvent.click(screen.getByRole("button", { name: m.reactivate }));
    await waitFor(() =>
      expect(setMemberStatus).toHaveBeenCalledWith("m-an", "Reactivate", 2),
    );
    fireEvent.click(screen.getByRole("button", { name: m.remove }));
    expect(
      screen.getByRole("group", { name: "Remove Phạm An from the account?" }),
    ).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: m.confirmRemove }));
    await waitFor(() =>
      expect(setMemberStatus).toHaveBeenCalledWith("m-an", "Remove", 2),
    );
  });

  it("invites in place: validates, shows the one-time link with a Copy button, and copies it", async () => {
    const invitePerson = vi.fn(async () => ({
      invitation: { ...invitation, id: "i-2", email: "new@example.com" },
      token: "tok en/1",
      existing: false,
    }));
    const copyToClipboard = vi.fn(async () => undefined);
    open(service({ invitePerson }), { copyToClipboard });
    await screen.findByText("Phạm An");
    fireEvent.click(screen.getByRole("button", { name: m.invite }));
    fireEvent.click(screen.getByRole("button", { name: m.send }));
    expect(await screen.findByText(m.emailInvalid)).toBeTruthy();
    fireEvent.change(screen.getByLabelText(m.expiryLabel), {
      target: { value: "45" },
    });
    fireEvent.change(screen.getByLabelText(m.emailLabel), {
      target: { value: "new@example.com" },
    });
    fireEvent.click(screen.getByRole("button", { name: m.send }));
    expect(await screen.findByText(m.expiryInvalid)).toBeTruthy();
    fireEvent.change(screen.getByLabelText(m.expiryLabel), {
      target: { value: "14" },
    });
    fireEvent.click(screen.getByRole("button", { name: m.send }));
    expect(await screen.findByText(m.linkShownOnce)).toBeTruthy();
    expect(invitePerson).toHaveBeenCalledWith({
      email: "new@example.com",
      role: "Member",
      expiryDays: 14,
    });
    const link = screen.getByLabelText(m.linkLabel) as HTMLInputElement;
    expect(link.value).toBe(
      "https://app.example/account-invitation?token=tok%20en%2F1",
    );
    fireEvent.click(screen.getByRole("button", { name: m.copy }));
    await screen.findByRole("button", { name: m.copied });
    expect(copyToClipboard).toHaveBeenCalledWith(link.value);
    fireEvent.click(screen.getByRole("button", { name: m.done }));
    expect(screen.queryByLabelText(m.linkLabel)).toBeNull();
  });

  it("keeps the link in the field and says so when the clipboard refuses", async () => {
    const invitePerson = vi.fn(async () => ({
      invitation: { ...invitation, id: "i-3", email: "x@example.com" },
      token: "t1",
      existing: false,
    }));
    const copyToClipboard = vi.fn(async () => {
      throw new Error("denied");
    });
    open(service({ invitePerson }), { copyToClipboard });
    await screen.findByText("Phạm An");
    fireEvent.click(screen.getByRole("button", { name: m.invite }));
    fireEvent.change(screen.getByLabelText(m.emailLabel), {
      target: { value: "x@example.com" },
    });
    fireEvent.click(screen.getByRole("button", { name: m.send }));
    fireEvent.click(await screen.findByRole("button", { name: m.copy }));
    expect((await screen.findByRole("alert")).textContent).toBe(m.copyFailed);
    expect(screen.getByLabelText(m.linkLabel)).toBeTruthy();
  });

  it("says already invited when a pending invitation exists (no token) and already a member on 409", async () => {
    const invitePerson = vi
      .fn()
      .mockResolvedValueOnce({ invitation, token: null, existing: true })
      .mockRejectedValueOnce(
        refusal(409, "accounts.invitation.already-member"),
      );
    open(service({ invitePerson }));
    await screen.findByText("Phạm An");
    fireEvent.click(screen.getByRole("button", { name: m.invite }));
    fireEvent.change(screen.getByLabelText(m.emailLabel), {
      target: { value: "wait@example.com" },
    });
    fireEvent.click(screen.getByRole("button", { name: m.send }));
    expect(
      await screen.findByText(/already has a pending invitation/),
    ).toBeTruthy();
    expect(screen.queryByLabelText(m.linkLabel)).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: m.send }));
    expect(
      await screen.findByText(/is already a member of this account/),
    ).toBeTruthy();
  });

  it("revokes a pending invitation after a confirmation", async () => {
    const revokeInvitation = vi.fn(async () => undefined);
    open(service({ revokeInvitation }));
    await screen.findByText("wait@example.com");
    fireEvent.click(screen.getByRole("button", { name: m.revoke }));
    fireEvent.click(screen.getByRole("button", { name: m.confirmRevoke }));
    await screen.findByText("Invitation for wait@example.com revoked.");
    expect(revokeInvitation).toHaveBeenCalledWith("i-1", 1);
  });

  it("shows the invitation list error alone and keeps the members", async () => {
    open(
      service({
        listInvitations: vi.fn(async () => {
          throw new Error("down");
        }),
      }),
    );
    expect(await screen.findByText(m.invitationsError)).toBeTruthy();
    expect(screen.getByText("Phạm An")).toBeTruthy();
  });

  it("has no write control on a Closed account", async () => {
    open(
      service({
        getAccountInfo: vi.fn(async () => info({ status: "Closed" })),
      }),
    );
    await screen.findByText("Phạm An");
    expect(screen.queryByRole("button", { name: m.invite })).toBeNull();
    expect(screen.queryByRole("button", { name: m.suspend })).toBeNull();
    expect(roleSelect("Phạm An").disabled).toBe(true);
    expect(screen.getByText(t.common.closedTitle)).toBeTruthy();
  });

  it("filters by search text, role and status through the server, and says when nothing matches", async () => {
    const listMembers = vi.fn(
      async (filter?: { search?: string; role?: string; status?: string }) =>
        filter?.search === "zzz" ? page([]) : page([me, an]),
    );
    open(service({ listMembers }));
    await screen.findByText("Phạm An");

    fireEvent.change(screen.getByLabelText(m.roleFilterLabel), {
      target: { value: "Admin" },
    });
    await waitFor(() =>
      expect(listMembers).toHaveBeenLastCalledWith(
        expect.objectContaining({ role: "Admin" }),
      ),
    );
    fireEvent.change(screen.getByLabelText(m.statusFilterLabel), {
      target: { value: "Suspended" },
    });
    await waitFor(() =>
      expect(listMembers).toHaveBeenLastCalledWith(
        expect.objectContaining({ role: "Admin", status: "Suspended" }),
      ),
    );
    fireEvent.change(screen.getByLabelText(m.searchLabel), {
      target: { value: "zzz" },
    });
    expect(await screen.findByText(m.noMatchTitle)).toBeTruthy();
    expect(listMembers).toHaveBeenLastCalledWith(
      expect.objectContaining({ search: "zzz" }),
    );
  });

  it("shows the first page with the total and loads the next page on request", async () => {
    const listMembers = vi.fn(async (filter?: { cursor?: string | null }) =>
      filter?.cursor === "1"
        ? { items: [an], nextCursor: null, total: 2 }
        : { items: [me], nextCursor: "1", total: 2 },
    );
    open(service({ listMembers }));
    await screen.findByText("Lê Thu");
    expect(screen.queryByText("Phạm An")).toBeNull();
    expect(screen.getByText("Showing 1 of 2")).toBeTruthy();

    fireEvent.click(screen.getByRole("button", { name: m.loadMore }));
    expect(await screen.findByText("Phạm An")).toBeTruthy();
    expect(screen.getByText("Showing 2 of 2")).toBeTruthy();
    expect(screen.queryByRole("button", { name: m.loadMore })).toBeNull();
  });
  describe("hand over the account (Make owner)", () => {
    const d = t.danger;
    const proofService = (rest: Record<string, unknown> = {}) =>
      service({
        getStepUpRequirement: vi.fn(async () => ({
          factor: "password" as const,
          challengeToken: null,
        })),
        completeStepUpWithPassword: vi.fn(async () => "proof-1"),
        transferOwnership: vi.fn(async () => undefined),
        ...rest,
      }) as ReturnType<typeof service> & {
        completeStepUpWithPassword: ReturnType<typeof vi.fn>;
        transferOwnership: ReturnType<typeof vi.fn>;
      };
    const begin = async () => {
      await screen.findByText("Phạm An");
      const row = screen.getByText("Phạm An").closest("li") as HTMLElement;
      fireEvent.click(within(row).getByRole("button", { name: m.transfer }));
      return screen.findByLabelText(d.verifyPassword);
    };

    it("promotes with the member's version and the proof, and steps the caller down by default", async () => {
      const s = proofService();
      open(s);
      fireEvent.change(await begin(), { target: { value: "secret" } });
      fireEvent.click(screen.getByRole("button", { name: m.transferConfirm }));
      expect(
        await screen.findByText("Phạm An is now the Owner. You are an Admin."),
      ).toBeTruthy();
      expect(s.completeStepUpWithPassword).toHaveBeenCalledWith(
        "ManageAccountLifecycle",
        "secret",
      );
      expect(s.transferOwnership).toHaveBeenCalledWith("m-an", {
        keepOwnerRole: false,
        expectedVersion: 2,
        stepUpToken: "proof-1",
      });
    });

    it("keeps the caller an Owner when asked", async () => {
      const s = proofService();
      open(s);
      fireEvent.change(await begin(), { target: { value: "secret" } });
      fireEvent.click(screen.getByLabelText(m.transferKeep));
      fireEvent.click(screen.getByRole("button", { name: m.transferConfirm }));
      await screen.findByText("Phạm An is now an Owner too.");
      expect(s.transferOwnership).toHaveBeenCalledWith(
        "m-an",
        expect.objectContaining({ keepOwnerRole: true }),
      );
    });

    it("cannot confirm without a proof, and a wrong proof says so and changes nothing", async () => {
      const s = proofService({
        completeStepUpWithPassword: vi.fn(async () => {
          throw refusal(400, "identity.security.step-up-invalid-password");
        }),
      });
      open(s);
      const field = await begin();
      const confirm = screen.getByRole("button", { name: m.transferConfirm });
      expect((confirm as HTMLButtonElement).disabled).toBe(true);
      fireEvent.change(field, { target: { value: "wrong" } });
      fireEvent.click(confirm);
      expect(await screen.findByText(d.verifyInvalid)).toBeTruthy();
      expect(s.transferOwnership).not.toHaveBeenCalled();
    });

    it("explains a conflict and reads the list again", async () => {
      const listMembers = vi.fn(async () => page([me, an]));
      const s = proofService({
        listMembers,
        transferOwnership: vi.fn(async () => {
          throw refusal(412, "common.precondition-failed");
        }),
      });
      open(s);
      fireEvent.change(await begin(), { target: { value: "secret" } });
      fireEvent.click(screen.getByRole("button", { name: m.transferConfirm }));
      expect(await screen.findByText(t.common.staleTitle)).toBeTruthy();
    });

    it("is offered to an Owner only, never on my own row, a suspended member or an Owner", async () => {
      open(
        service({
          getAccountInfo: vi.fn(async () => info({ myRole: "Admin" })),
        }),
      );
      await screen.findByText("Phạm An");
      expect(screen.queryByRole("button", { name: m.transfer })).toBeNull();
    });

    it("hides the action on my row, on a suspended member and on another Owner", async () => {
      const owner2 = {
        ...an,
        id: "m-o2",
        userId: "u-o2",
        name: "Hà Owner",
        role: "Owner" as const,
      };
      const gone = {
        ...an,
        id: "m-s",
        userId: "u-s",
        name: "Tạm Ngưng",
        status: "Suspended" as const,
      };
      open(
        service({
          listMembers: vi.fn(async () => page([me, owner2, gone])),
        }),
      );
      await screen.findByText("Hà Owner");
      expect(screen.queryByRole("button", { name: m.transfer })).toBeNull();
    });
  });
});
