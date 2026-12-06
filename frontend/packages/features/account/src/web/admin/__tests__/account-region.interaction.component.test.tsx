import { describe, expect, it, vi } from "vitest";
import { fireEvent, screen } from "@notrelix/testing";

import { AccountRegionSurface } from "../account-region-surface";
import { info, mount, refusal, t } from "./administration-test-kit";

const surface = (props: Parameters<typeof AccountRegionSurface>[0]) => (
  <AccountRegionSurface {...props} />
);
const r = t.region;
const region = {
  defaultRegionCode: "VN",
  version: 4,
  supported: [
    { code: "VN", name: "Vietnam" },
    { code: "SG", name: "Singapore" },
  ],
};
const base = () => ({
  getAccountInfo: vi.fn(async () => info()),
  getRegion: vi.fn(async () => region),
});
const shown = () => screen.findByText("Vietnam", { selector: "b" });
const choose = (code: string) =>
  fireEvent.change(screen.getByLabelText(r.choose), {
    target: { value: code },
  });

describe("Account region", () => {
  it("shows loading, then the current default and the supported list", async () => {
    mount(surface, base());
    expect(screen.getAllByRole("status").length).toBeGreaterThan(0);
    expect(await shown()).toBeTruthy();
    expect(screen.getByRole("option", { name: "Singapore" })).toBeTruthy();
    expect(
      (screen.getByRole("button", { name: r.set }) as HTMLButtonElement)
        .disabled,
    ).toBe(true);
  });

  it("asks for a confirmation that explains new data only, then saves with the version", async () => {
    const setRegion = vi.fn(async () => undefined);
    mount(surface, { ...base(), setRegion });
    await shown();
    choose("SG");
    fireEvent.click(screen.getByRole("button", { name: r.set }));
    expect(
      screen.getByText(
        "Only new data uses Singapore. Data that already exists stays where it is.",
      ),
    ).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: r.confirm }));
    expect(
      await screen.findByText("Singapore is now the default region."),
    ).toBeTruthy();
    expect(setRegion).toHaveBeenCalledWith("SG", 4);
  });

  it("can cancel the confirmation without saving", async () => {
    const setRegion = vi.fn();
    mount(surface, { ...base(), setRegion });
    await shown();
    choose("SG");
    fireEvent.click(screen.getByRole("button", { name: r.set }));
    fireEvent.click(screen.getByRole("button", { name: t.common.cancel }));
    expect(setRegion).not.toHaveBeenCalled();
    expect(screen.getByRole("button", { name: r.set })).toBeTruthy();
  });

  it("explains an unsupported region and a conflict (412) with a reload", async () => {
    const setRegion = vi
      .fn()
      .mockRejectedValueOnce(refusal(400, "accounts.region.unsupported"))
      .mockRejectedValueOnce(refusal(412, "common.precondition-failed"));
    const getRegion = vi.fn(async () => region);
    mount(surface, {
      getAccountInfo: vi.fn(async () => info()),
      getRegion,
      setRegion,
    });
    await shown();
    choose("SG");
    fireEvent.click(screen.getByRole("button", { name: r.set }));
    fireEvent.click(screen.getByRole("button", { name: r.confirm }));
    expect(await screen.findByText(r.unsupported)).toBeTruthy();
    choose("SG");
    fireEvent.click(screen.getByRole("button", { name: r.set }));
    fireEvent.click(screen.getByRole("button", { name: r.confirm }));
    fireEvent.click(
      await screen.findByRole("button", { name: t.common.reload }),
    );
    await vi.waitFor(() =>
      expect(getRegion.mock.calls.length).toBeGreaterThan(1),
    );
  });

  it("turns a Member away without reading the region", async () => {
    const s = {
      getAccountInfo: vi.fn(async () => info({ myRole: "Member" })),
      getRegion: vi.fn(),
    };
    mount(surface, s);
    expect(await screen.findByText(t.common.forbiddenTitle)).toBeTruthy();
    expect(s.getRegion).not.toHaveBeenCalled();
  });

  it("shows the error with a retry, and read-only on a Closed account", async () => {
    const getRegion = vi
      .fn()
      .mockRejectedValueOnce(new Error("down"))
      .mockResolvedValue(region);
    mount(surface, {
      getAccountInfo: vi.fn(async () => info({ status: "Closed" })),
      getRegion,
    });
    fireEvent.click(
      await screen.findByRole("button", { name: t.common.retry }),
    );
    await shown();
    expect(
      (screen.getByLabelText(r.choose) as HTMLSelectElement).disabled,
    ).toBe(true);
    expect(screen.getByText(r.memberReadOnly)).toBeTruthy();
  });
});
