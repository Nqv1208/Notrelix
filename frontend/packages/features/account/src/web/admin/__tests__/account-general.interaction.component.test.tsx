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

  it("saves the legal name with the version it read, clears it with an empty value, and shows the fixed identifier", async () => {
    const setLegalName = vi.fn(async () => undefined);
    const renameAccount = vi.fn(async () => undefined);
    mount(surface, {
      getAccountInfo: vi.fn(async () => info({ legalName: "Old Inc." })),
      setLegalName,
      renameAccount,
    });
    const legal = () =>
      screen.getByLabelText(t.general.legalLabel) as HTMLInputElement;
    await waitFor(() => expect(legal().value).toBe("Old Inc."));
    const slug = screen.getByLabelText(t.general.slugLabel) as HTMLInputElement;
    expect(slug.value).toBe("minh-an");
    expect(slug.readOnly).toBe(true);
    fireEvent.change(legal(), { target: { value: "  Acme Inc. " } });
    fireEvent.click(screen.getByRole("button", { name: t.general.save }));
    await screen.findByText(t.general.saved);
    expect(setLegalName).toHaveBeenCalledWith("Acme Inc.", 3);
    expect(renameAccount).not.toHaveBeenCalled();

    fireEvent.change(legal(), { target: { value: "" } });
    fireEvent.click(screen.getByRole("button", { name: t.general.save }));
    await waitFor(() => expect(setLegalName).toHaveBeenLastCalledWith("", 3));
  });

  it("sends the name first and the legal name with the next version when both changed", async () => {
    const calls: string[] = [];
    const renameAccount = vi.fn(async () => void calls.push("name"));
    const setLegalName = vi.fn(async () => void calls.push("legal"));
    mount(surface, {
      getAccountInfo: vi.fn(async () => info()),
      renameAccount,
      setLegalName,
    });
    await waitFor(() => expect(field().value).toBe("Minh An"));
    fireEvent.change(field(), { target: { value: "Minh An Group" } });
    fireEvent.change(screen.getByLabelText(t.general.legalLabel), {
      target: { value: "Minh An JSC" },
    });
    fireEvent.click(screen.getByRole("button", { name: t.general.save }));
    await screen.findByText(t.general.saved);
    expect(calls).toEqual(["name", "legal"]);
    expect(renameAccount).toHaveBeenCalledWith("Minh An Group", 3);
    expect(setLegalName).toHaveBeenCalledWith("Minh An JSC", 4);
  });

  it("refuses a legal name over 200 characters before it sends, and Cancel drops the draft", async () => {
    const setLegalName = vi.fn(async () => undefined);
    mount(surface, {
      getAccountInfo: vi.fn(async () => info()),
      setLegalName,
    });
    await waitFor(() => expect(field().value).toBe("Minh An"));
    const legal = screen.getByLabelText(
      t.general.legalLabel,
    ) as HTMLInputElement;
    fireEvent.change(legal, { target: { value: "x".repeat(201) } });
    fireEvent.click(screen.getByRole("button", { name: t.general.save }));
    expect((await screen.findByRole("alert")).textContent).toBe(
      t.general.legalTooLong,
    );
    expect(setLegalName).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole("button", { name: t.common.cancel }));
    expect(legal.value).toBe("");
    expect(screen.queryByRole("button", { name: t.common.cancel })).toBeNull();
  });

  it("offers a reload when the legal name write is stale (412)", async () => {
    const setLegalName = vi.fn(async () => {
      throw refusal(412, "common.precondition-failed");
    });
    mount(surface, {
      getAccountInfo: vi.fn(async () => info()),
      setLegalName,
    });
    await waitFor(() => expect(field().value).toBe("Minh An"));
    fireEvent.change(screen.getByLabelText(t.general.legalLabel), {
      target: { value: "Mine" },
    });
    fireEvent.click(screen.getByRole("button", { name: t.general.save }));
    expect(await screen.findByText(t.common.staleTitle)).toBeTruthy();
  });

  it("keeps the legal name read-only for a Member", async () => {
    mount(surface, {
      getAccountInfo: vi.fn(async () =>
        info({ myRole: "Member", legalName: "Acme" }),
      ),
    });
    await waitFor(() => expect(field().value).toBe("Minh An"));
    const legal = screen.getByLabelText(
      t.general.legalLabel,
    ) as HTMLInputElement;
    expect(legal.value).toBe("Acme");
    expect(legal.disabled).toBe(true);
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
