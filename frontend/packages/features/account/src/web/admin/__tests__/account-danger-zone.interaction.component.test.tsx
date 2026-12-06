import { describe, expect, it, vi } from "vitest";
import { fireEvent, screen, waitFor, within } from "@notrelix/testing";

import { AccountDangerSurface } from "../account-danger-surface";
import { copy, info, mount, refusal, t } from "./administration-test-kit";

const d = t.danger;
const lifecycle = {
  name: "Minh An",
  status: "Active" as const,
  version: 7,
  members: 12,
  pendingInvitations: 3,
  workspaces: 4,
  routes: 2,
  reopenWindowDays: 30,
  closedAt: null,
};
const NOW = Date.parse("2026-12-10T00:00:00Z");
const surface = (props: Parameters<typeof AccountDangerSurface>[0]) => (
  <AccountDangerSurface {...props} now={() => NOW} />
);
const base = (rest: Record<string, unknown> = {}) => ({
  getAccountInfo: vi.fn(async () => info()),
  getLifecycle: vi.fn(async () => lifecycle),
  getStepUpRequirement: vi.fn(async () => ({
    factor: "password" as const,
    challengeToken: null,
  })),
  completeStepUpWithPassword: vi.fn(async () => "proof-1"),
  completeStepUpWithCode: vi.fn(async () => "proof-2"),
  ...rest,
});
const openClose = async () => {
  fireEvent.click(await screen.findByRole("button", { name: d.close }));
  await screen.findByLabelText(d.verifyPassword);
};

describe("Account danger zone", () => {
  it("shows the impact preview and the reopen window", async () => {
    mount(surface, base());
    expect(
      await screen.findByText("12 members lose write access"),
    ).toBeTruthy();
    expect(screen.getByText("4 workspaces become read-only")).toBeTruthy();
    expect(screen.getByText("3 pending invitations stop working")).toBeTruthy();
    expect(screen.getByText("2 routes stay but cannot change")).toBeTruthy();
    expect(screen.getByText("You can reopen it within 30 days.")).toBeTruthy();
  });

  it("is for the Owner only: an Admin is turned away and nothing loads", async () => {
    const s = base({
      getAccountInfo: vi.fn(async () => info({ myRole: "Admin" })),
    });
    mount(surface, s);
    expect(await screen.findByText(t.common.forbiddenTitle)).toBeTruthy();
    expect(s.getLifecycle).not.toHaveBeenCalled();
    const nav = screen.getByRole("navigation", { name: copy.navLabel });
    expect(within(nav).queryByText(t.nav.danger)).toBeNull();
  });

  it("shows loading, then the load error with a retry", async () => {
    const getLifecycle = vi
      .fn()
      .mockRejectedValueOnce(new Error("down"))
      .mockResolvedValue(lifecycle);
    mount(surface, base({ getLifecycle }));
    expect(screen.getAllByRole("status").length).toBeGreaterThan(0);
    fireEvent.click(
      await screen.findByRole("button", { name: t.common.retry }),
    );
    expect(await screen.findByText(d.closeHeading)).toBeTruthy();
  });

  it("keeps Close disabled until the name and the proof are typed, and refuses a wrong name", async () => {
    const closeAccount = vi.fn(async () => undefined);
    mount(surface, base({ closeAccount }));
    await openClose();
    const confirm = () =>
      screen.getByRole("button", { name: d.confirmClose }) as HTMLButtonElement;
    expect(confirm().disabled).toBe(true);
    fireEvent.change(screen.getByLabelText(d.nameLabel), {
      target: { value: "Wrong" },
    });
    fireEvent.change(screen.getByLabelText(d.verifyPassword), {
      target: { value: "pw" },
    });
    fireEvent.click(confirm());
    expect(await screen.findByText(d.nameMismatch)).toBeTruthy();
    expect(closeAccount).not.toHaveBeenCalled();
  });

  it("closes with the name and a password proof, then reads the Closed state", async () => {
    const closeAccount = vi.fn(async () => undefined);
    const getLifecycle = vi
      .fn()
      .mockResolvedValueOnce(lifecycle)
      .mockResolvedValue({
        ...lifecycle,
        status: "Closed",
        version: 8,
        closedAt: "2026-12-09T00:00:00Z",
      });
    const getAccountInfo = vi
      .fn()
      .mockResolvedValueOnce(info())
      .mockResolvedValue(info({ status: "Closed" }));
    mount(surface, base({ closeAccount, getLifecycle, getAccountInfo }));
    await openClose();
    fireEvent.change(screen.getByLabelText(d.nameLabel), {
      target: { value: "Minh An" },
    });
    fireEvent.change(screen.getByLabelText(d.verifyPassword), {
      target: { value: "secret" },
    });
    fireEvent.click(screen.getByRole("button", { name: d.confirmClose }));
    await waitFor(() =>
      expect(closeAccount).toHaveBeenCalledWith({
        confirmName: "Minh An",
        expectedVersion: 7,
        stepUpToken: "proof-1",
      }),
    );
    expect(
      (await screen.findAllByText(d.closedBannerTitle)).length,
    ).toBeGreaterThan(0);
    expect(screen.getByText(/You can reopen it until 2027-01-08/)).toBeTruthy();
  });

  it("asks for an authenticator code when the account has two-factor", async () => {
    const completeStepUpWithCode = vi.fn(async () => "proof-2");
    const closeAccount = vi.fn(async () => undefined);
    mount(
      surface,
      base({
        getStepUpRequirement: vi.fn(async () => ({
          factor: "mfa" as const,
          challengeToken: "ch-1",
        })),
        completeStepUpWithCode,
        closeAccount,
      }),
    );
    fireEvent.click(await screen.findByRole("button", { name: d.close }));
    fireEvent.change(await screen.findByLabelText(d.verifyCode), {
      target: { value: "123456" },
    });
    fireEvent.change(screen.getByLabelText(d.nameLabel), {
      target: { value: "Minh An" },
    });
    fireEvent.click(screen.getByRole("button", { name: d.confirmClose }));
    await waitFor(() => expect(closeAccount).toHaveBeenCalled());
    expect(completeStepUpWithCode).toHaveBeenCalledWith(
      "ManageAccountLifecycle",
      "ch-1",
      "123456",
    );
  });

  it("says a wrong proof did not match, and clears it", async () => {
    mount(
      surface,
      base({
        completeStepUpWithPassword: vi.fn(async () => {
          throw refusal(400, "identity.security.step-up-invalid-password");
        }),
      }),
    );
    await openClose();
    fireEvent.change(screen.getByLabelText(d.nameLabel), {
      target: { value: "Minh An" },
    });
    fireEvent.change(screen.getByLabelText(d.verifyPassword), {
      target: { value: "bad" },
    });
    fireEvent.click(screen.getByRole("button", { name: d.confirmClose }));
    expect(await screen.findByText(d.verifyInvalid)).toBeTruthy();
    expect(
      (screen.getByLabelText(d.verifyPassword) as HTMLInputElement).value,
    ).toBe("");
  });

  it("says confirmation is required when the server wants a proof (412)", async () => {
    mount(
      surface,
      base({
        closeAccount: vi.fn(async () => {
          throw refusal(412, "identity.security.step-up-required");
        }),
      }),
    );
    await openClose();
    fireEvent.change(screen.getByLabelText(d.nameLabel), {
      target: { value: "Minh An" },
    });
    fireEvent.change(screen.getByLabelText(d.verifyPassword), {
      target: { value: "pw" },
    });
    fireEvent.click(screen.getByRole("button", { name: d.confirmClose }));
    expect(await screen.findByText(d.verifyRequired)).toBeTruthy();
  });

  it("offers a reload on a version conflict and a closed message on a refused write", async () => {
    const closeAccount = vi
      .fn()
      .mockRejectedValueOnce(refusal(412, "common.precondition-failed"))
      .mockRejectedValueOnce(refusal(403, "forbidden"));
    mount(surface, base({ closeAccount }));
    await openClose();
    fireEvent.change(screen.getByLabelText(d.nameLabel), {
      target: { value: "Minh An" },
    });
    fireEvent.change(screen.getByLabelText(d.verifyPassword), {
      target: { value: "pw" },
    });
    fireEvent.click(screen.getByRole("button", { name: d.confirmClose }));
    expect(await screen.findByText(t.common.staleTitle)).toBeTruthy();
    await openClose();
    fireEvent.change(screen.getByLabelText(d.nameLabel), {
      target: { value: "Minh An" },
    });
    fireEvent.change(screen.getByLabelText(d.verifyPassword), {
      target: { value: "pw" },
    });
    fireEvent.click(screen.getByRole("button", { name: d.confirmClose }));
    expect(await screen.findByText(t.common.forbiddenBody)).toBeTruthy();
  });

  it("tells a provider-only account to set a password, and retries a failed requirement", async () => {
    const getStepUpRequirement = vi
      .fn()
      .mockRejectedValueOnce(new Error("down"))
      .mockResolvedValue({ factor: "oauth" as const, challengeToken: null });
    mount(surface, base({ getStepUpRequirement }));
    fireEvent.click(await screen.findByRole("button", { name: d.close }));
    fireEvent.click(
      (await screen.findAllByRole("button", { name: t.common.retry }))[0]!,
    );
    expect(await screen.findByText(d.verifyProvider)).toBeTruthy();
  });

  describe("closed", () => {
    const closedLifecycle = {
      ...lifecycle,
      status: "Closed" as const,
      version: 9,
      closedAt: "2026-12-01T00:00:00Z",
    };
    const closed = (rest: Record<string, unknown> = {}) =>
      base({
        getLifecycle: vi.fn(async () => closedLifecycle),
        getAccountInfo: vi.fn(async () => info({ status: "Closed" })),
        ...rest,
      });

    it("shows the read-only banner, the window end and Reopen", async () => {
      mount(surface, closed());
      expect(
        (await screen.findAllByText(d.closedBannerTitle)).length,
      ).toBeGreaterThan(0);
      expect(await screen.findByText(t.common.closedBody)).toBeTruthy();
      expect(
        screen.getByText(/You can reopen it until 2026-12-31/),
      ).toBeTruthy();
      expect(screen.getByRole("button", { name: d.reopen })).toBeTruthy();
    });

    it("reopens with an optional reason and a proof", async () => {
      const reopenAccount = vi.fn(async () => undefined);
      mount(surface, closed({ reopenAccount }));
      fireEvent.click(await screen.findByRole("button", { name: d.reopen }));
      fireEvent.change(await screen.findByLabelText(d.reasonLabel), {
        target: { value: "mistake" },
      });
      fireEvent.change(await screen.findByLabelText(d.verifyPassword), {
        target: { value: "pw" },
      });
      fireEvent.click(screen.getByRole("button", { name: d.confirmReopen }));
      await waitFor(() =>
        expect(reopenAccount).toHaveBeenCalledWith({
          expectedVersion: 9,
          stepUpToken: "proof-1",
          reason: "mistake",
        }),
      );
    });

    it("offers no Reopen after the window", async () => {
      mount(
        surface,
        closed({
          getLifecycle: vi.fn(async () => ({
            ...closedLifecycle,
            closedAt: "2026-10-01T00:00:00Z",
          })),
        }),
      );
      expect(await screen.findByText(d.reopenWindowOver)).toBeTruthy();
      expect(screen.queryByRole("button", { name: d.reopen })).toBeNull();
    });

    it("answers a reopen refused by the server (403) and a conflict (412)", async () => {
      const reopenAccount = vi
        .fn()
        .mockRejectedValueOnce(refusal(412, "common.precondition-failed"))
        .mockRejectedValueOnce(refusal(403, "forbidden"));
      mount(surface, closed({ reopenAccount }));
      const go = async () => {
        fireEvent.click(await screen.findByRole("button", { name: d.reopen }));
        fireEvent.change(await screen.findByLabelText(d.verifyPassword), {
          target: { value: "pw" },
        });
        fireEvent.click(screen.getByRole("button", { name: d.confirmReopen }));
      };
      await go();
      expect(await screen.findByText(t.common.staleTitle)).toBeTruthy();
      await go();
      expect(await screen.findByText(t.common.forbiddenBody)).toBeTruthy();
    });
  });
});
