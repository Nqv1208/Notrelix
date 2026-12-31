import { describe, expect, it, vi } from "vitest";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { AccountScopeProvider } from "@notrelix/query";
import { fireEvent, render, screen, waitFor } from "@notrelix/testing";

import type { AccountService } from "../../../core/api/account.service";
import type { ScimSettings } from "../../../core/scim";
import { accountSecurityCopy } from "../account-security.copy";
import { AccountScimSection } from "../account-scim-section";

const copy = accountSecurityCopy("en");
const t = copy.scim;

const off: ScimSettings = {
  on: false,
  planIncluded: true,
  hasVerifiedDomain: true,
  lastSyncAt: null,
  defaultWorkspaceIds: [],
  defaultWorkspaceRole: "Member",
  workspaces: [{ id: "w1", name: "Sales" }],
  recentFailures: [],
  baseUrl: "https://api.example/scim/v2",
};

function mount(service: Partial<AccountService>) {
  render(
    <QueryClientProvider
      client={
        new QueryClient({ defaultOptions: { queries: { retry: false } } })
      }
    >
      <AccountScopeProvider accountId="acc-1">
        <AccountScimSection
          copy={copy}
          service={service as unknown as AccountService}
        />
      </AccountScopeProvider>
    </QueryClientProvider>,
  );
}

describe("AccountScimSection", () => {
  it("turns on, shows the token once, and saves the workspaces", async () => {
    const getScim = vi
      .fn<() => Promise<ScimSettings>>()
      .mockResolvedValueOnce(off)
      .mockResolvedValue({
        ...off,
        on: true,
        recentFailures: [
          { at: "2026-12-30T10:00:00Z", message: "No member seat" },
        ],
      });
    const issueScimToken = vi.fn(async () => ({
      token: "scim_secret",
      baseUrl: off.baseUrl,
    }));
    const setScimWorkspaces = vi.fn(async () => {});
    mount({ getScim, issueScimToken, setScimWorkspaces });

    fireEvent.click(await screen.findByRole("button", { name: t.turnOn }));
    expect(await screen.findByDisplayValue("scim_secret")).toBeTruthy();
    expect(await screen.findByText(/No member seat/)).toBeTruthy();

    fireEvent.click(screen.getByLabelText("Sales"));
    fireEvent.click(screen.getByRole("button", { name: t.save }));
    await waitFor(() =>
      expect(setScimWorkspaces).toHaveBeenCalledWith(["w1"], "Member"),
    );
  });

  it("cannot be turned on without the plan", async () => {
    mount({ getScim: vi.fn(async () => ({ ...off, planIncluded: false })) });
    const button = await screen.findByRole("button", { name: t.turnOn });
    expect((button as HTMLButtonElement).disabled).toBe(true);
    expect(screen.getByText(t.planRequired, { exact: false })).toBeTruthy();
  });

  it("is permission denied on a 403, with nothing to press", async () => {
    mount({
      getScim: vi.fn(async () => {
        throw Object.assign(new Error("refused"), { status: 403 });
      }),
    });
    expect(await screen.findByText(t.forbidden)).toBeTruthy();
    expect(screen.queryByRole("button")).toBeNull();
  });
});
