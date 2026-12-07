import { StrictMode } from "react";
import { describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen } from "@notrelix/testing";

import type { AccountService } from "../../../core/api/account.service";
import { AccountInvitationAcceptSurface } from "../account-invitation-accept-surface";
import { copy, refusal, t } from "./administration-test-kit";

const a = t.accept;
function show(service: Partial<AccountService>, token = "tok-1") {
  const onOpen = vi.fn();
  const onHome = vi.fn();
  render(
    <StrictMode>
      <AccountInvitationAcceptSurface
        copy={copy}
        service={service as unknown as AccountService}
        token={token}
        onOpen={onOpen}
        onHome={onHome}
      />
    </StrictMode>,
  );
  return { onOpen, onHome };
}

describe("Account invitation accept page", () => {
  it("shows loading, accepts once even under StrictMode, then opens the account", async () => {
    let release: (value: {
      accountId: string;
      alreadyMember: boolean;
    }) => void = () => undefined;
    const acceptInvitation = vi.fn(
      () =>
        new Promise<{ accountId: string; alreadyMember: boolean }>(
          (resolve) => (release = resolve),
        ),
    );
    const { onOpen } = show({ acceptInvitation });
    expect(screen.getByRole("status").textContent).toBe(a.loading);
    release({ accountId: "acc-9", alreadyMember: false });
    expect(await screen.findByText(a.successTitle)).toBeTruthy();
    expect(acceptInvitation).toHaveBeenCalledTimes(1);
    expect(acceptInvitation).toHaveBeenCalledWith("tok-1");
    fireEvent.click(screen.getByRole("button", { name: a.open }));
    expect(onOpen).toHaveBeenCalledWith("acc-9");
  });

  it("says already a member", async () => {
    show({
      acceptInvitation: vi.fn(async () => ({
        accountId: "a",
        alreadyMember: true,
      })),
    });
    expect(await screen.findByText(a.alreadyMemberTitle)).toBeTruthy();
  });

  it("gives one generic message for a used, expired or revoked invitation", async () => {
    const { onHome } = show({
      acceptInvitation: vi.fn(async () => {
        throw refusal(404, "accounts.invitation.invalid");
      }),
    });
    expect(await screen.findByText(a.invalidTitle)).toBeTruthy();
    expect(screen.getByRole("alert").textContent).toBe(a.invalidBody);
    fireEvent.click(screen.getByRole("button", { name: a.home }));
    expect(onHome).toHaveBeenCalled();
  });

  it("says so when the link has no token, without calling the server", () => {
    const acceptInvitation = vi.fn();
    show({ acceptInvitation }, "");
    expect(screen.getByRole("alert").textContent).toBe(a.missingToken);
    expect(acceptInvitation).not.toHaveBeenCalled();
  });

  it("offers a retry after a connection failure and spends the token again only then", async () => {
    const acceptInvitation = vi
      .fn()
      .mockRejectedValueOnce(new Error("down"))
      .mockResolvedValue({ accountId: "a", alreadyMember: false });
    show({ acceptInvitation });
    fireEvent.click(await screen.findByRole("button", { name: a.retry }));
    expect(await screen.findByText(a.successTitle)).toBeTruthy();
    expect(acceptInvitation).toHaveBeenCalledTimes(2);
  });
});
