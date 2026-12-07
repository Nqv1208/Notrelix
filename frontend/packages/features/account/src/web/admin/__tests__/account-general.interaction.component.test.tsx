import { describe, expect, it, vi } from "vitest";
import { fireEvent, screen, waitFor, within } from "@notrelix/testing";

import { accountAdminCopy } from "../account-admin.copy";
import { AccountGeneralSurface } from "../account-general-surface";
import { info, mount, refusal, t } from "./administration-test-kit";

const surface = (props: Parameters<typeof AccountGeneralSurface>[0]) => (
  <AccountGeneralSurface {...props} />
);
const field = () =>
  screen.getByLabelText(t.general.nameLabel) as HTMLInputElement;

describe("Account general (rename)", () => {
  it("shows a loading state, then the name with Save", async () => {
    mount(surface, { getAccountInfo: vi.fn(async () => info()) });
    expect(screen.getByRole("status").getAttribute("aria-label")).toBe(
      t.general.loadingLabel,
    );
    await waitFor(() => expect(field().value).toBe("Minh An"));
    expect(screen.getByRole("button", { name: t.general.save })).toBeTruthy();
  });

  it("validates 1 to 160 characters before it sends anything", async () => {
    const renameAccount = vi.fn(async () => undefined);
    mount(surface, {
      getAccountInfo: vi.fn(async () => info()),
      renameAccount,
    });
    await waitFor(() => expect(field().value).toBe("Minh An"));
    fireEvent.change(field(), { target: { value: "   " } });
    fireEvent.click(screen.getByRole("button", { name: t.general.save }));
    expect((await screen.findByRole("alert")).textContent).toBe(
      t.general.nameEmpty,
    );
    fireEvent.change(field(), { target: { value: "x".repeat(161) } });
    fireEvent.click(screen.getByRole("button", { name: t.general.save }));
    expect((await screen.findByRole("alert")).textContent).toBe(
      t.general.nameTooLong,
    );
    expect(renameAccount).not.toHaveBeenCalled();
  });

  it("saves with the version it read, shows the saving state and then the success", async () => {
    let release: () => void = () => undefined;
    const renameAccount = vi.fn(
      () => new Promise<void>((resolve) => (release = resolve)),
    );
    const getAccountInfo = vi
      .fn()
      .mockResolvedValueOnce(info())
      .mockResolvedValue(info({ name: "Minh An Group", version: 4 }));
    mount(surface, { getAccountInfo, renameAccount });
    await waitFor(() => expect(field().value).toBe("Minh An"));
    fireEvent.change(field(), { target: { value: "  Minh An Group " } });
    fireEvent.click(screen.getByRole("button", { name: t.general.save }));
    expect(
      await screen.findByRole("button", { name: t.general.saving }),
    ).toBeTruthy();
    expect(renameAccount).toHaveBeenCalledWith("Minh An Group", 3);
    release();
    expect(
      (await screen.findByText(t.general.saved)).closest("[role=status]"),
    ).toBeTruthy();
    await waitFor(() => expect(field().value).toBe("Minh An Group"));
  });

  it("offers a reload when someone saved first (412) and sends nothing else", async () => {
    const getAccountInfo = vi
      .fn()
      .mockResolvedValueOnce(info())
      .mockResolvedValue(info({ name: "Theirs", version: 4 }));
    const renameAccount = vi.fn(async () => {
      throw refusal(412, "common.precondition-failed");
    });
    mount(surface, { getAccountInfo, renameAccount });
    await waitFor(() => expect(field().value).toBe("Minh An"));
    fireEvent.change(field(), { target: { value: "Mine" } });
    fireEvent.click(screen.getByRole("button", { name: t.general.save }));
    const alert = await screen.findByText(t.common.staleTitle);
    fireEvent.click(
      within(alert.closest("[role=alert]") as HTMLElement).getByRole("button", {
        name: t.common.reload,
      }),
    );
    await waitFor(() => expect(field().value).toBe("Theirs"));
    expect(screen.queryByText(t.common.staleTitle)).toBeNull();
  });

  it("is read-only for a Member: no enabled write control", async () => {
    mount(surface, {
      getAccountInfo: vi.fn(async () => info({ myRole: "Member" })),
    });
    await waitFor(() => expect(field().value).toBe("Minh An"));
    expect(field().disabled).toBe(true);
    expect(screen.queryByRole("button", { name: t.general.save })).toBeNull();
    expect(screen.getByText(t.general.memberReadOnly)).toBeTruthy();
  });

  it("says a Closed account is read-only and disables the name", async () => {
    mount(surface, {
      getAccountInfo: vi.fn(async () => info({ status: "Closed" })),
    });
    await waitFor(() => expect(field().value).toBe("Minh An"));
    expect(field().disabled).toBe(true);
    expect(screen.getByText(t.common.closedTitle)).toBeTruthy();
    expect(screen.queryByRole("button", { name: t.general.save })).toBeNull();
  });

  it("shows a Suspended banner and the load error with a retry", async () => {
    const getAccountInfo = vi
      .fn()
      .mockRejectedValueOnce(new Error("down"))
      .mockResolvedValue(info({ status: "Suspended" }));
    mount(surface, { getAccountInfo });
    expect(await screen.findByText(t.common.errorTitle)).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: t.common.retry }));
    expect(await screen.findByText(t.common.suspendedTitle)).toBeTruthy();
  });

  it("answers a refused write (Closed meanwhile) with the closed message", async () => {
    const renameAccount = vi.fn(async () => {
      throw refusal(403, "account.suspended");
    });
    mount(surface, {
      getAccountInfo: vi.fn(async () => info()),
      renameAccount,
    });
    await waitFor(() => expect(field().value).toBe("Minh An"));
    fireEvent.change(field(), { target: { value: "Mine" } });
    fireEvent.click(screen.getByRole("button", { name: t.general.save }));
    expect((await screen.findByRole("alert")).textContent).toContain(
      t.common.closedBody,
    );
  });

  it("is written in Vietnamese too", () => {
    const vi_ = accountAdminCopy("vi").administration;
    expect(vi_.general.save).not.toBe(t.general.save);
    expect(Object.keys(vi_.general)).toEqual(Object.keys(t.general));
  });

  it("marks the General section as the current page of the nav", async () => {
    mount(surface, { getAccountInfo: vi.fn(async () => info()) });
    await waitFor(() => expect(field().value).toBe("Minh An"));
    const current = document.querySelector("[aria-current=page]");
    expect(current?.textContent).toContain(t.nav.general);
  });
});
