import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen } from "@notrelix/testing";
import type { MyAccount } from "../../../core/my-accounts";
import { en, vi as viCopy } from "../account-accounts.copy";
import {
  AccountAccountsSurface,
  type AccountAccountsSurfaceProps,
} from "../account-accounts-surface";

const ACCOUNTS: readonly MyAccount[] = [
  {
    id: "a1",
    name: "Tập đoàn Minh An",
    slug: "minh-an",
    type: "Team",
    status: "Active",
    myRole: "Owner",
  },
  {
    id: "a2",
    name: "Studio Hải Phòng",
    slug: "studio-hp",
    type: "Team",
    status: "Suspended",
    myRole: "Admin",
  },
  {
    id: "a3",
    name: "Tân Lộc Logistics",
    slug: "tan-loc",
    type: "Team",
    status: "Active",
    myRole: "Member",
  },
];

function render(props: Partial<AccountAccountsSurfaceProps> = {}) {
  const all: AccountAccountsSurfaceProps = {
    copy: en,
    accounts: { status: "ready", data: ACCOUNTS },
    hasMore: false,
    loadingMore: false,
    onLoadMore: vi.fn(),
    onRetry: vi.fn(),
    ...props,
  };
  return {
    props: all,
    view: renderPureUi(<AccountAccountsSurface {...all} />),
  };
}

describe("AccountAccountsSurface", () => {
  it("lists each account with its address and the role held there, and marks one that is not active", () => {
    render();
    expect(
      screen.getByRole("heading", { level: 2, name: en.title }),
    ).toBeTruthy();
    expect(
      screen
        .getAllByRole("listitem")
        .filter((li) => li.dataset.f === "acc-row"),
    ).toHaveLength(3);
    const body = document.body.textContent ?? "";
    expect(body).toContain("Tập đoàn Minh An");
    expect(body).toContain("minh-an");
    expect(body).toContain(en.roles.Owner);
    expect(body).toContain(en.roles.Admin);
    expect(body).toContain(en.roles.Member);
    expect(screen.getAllByText(en.statusLabels.Suspended)).toHaveLength(1);
  });

  it("speaks Vietnamese from the board copy", () => {
    render({ copy: viCopy });
    expect(
      screen.getByRole("heading", { level: 2, name: "Tài khoản của tôi" }),
    ).toBeTruthy();
    expect(document.body.textContent).toContain("Chủ sở hữu");
    expect(document.body.textContent).toContain("Đã tạm khoá");
  });

  it("shows a loading state, an error with a retry, and an empty state", () => {
    const loading = render({ accounts: { status: "loading" } });
    expect(screen.getByRole("status", { name: en.loading })).toBeTruthy();
    loading.view.unmount();

    const failed = render({ accounts: { status: "error" } });
    expect(screen.getByRole("alert").textContent).toContain(en.loadError);
    fireEvent.click(screen.getByRole("button", { name: en.retry }));
    expect(failed.props.onRetry).toHaveBeenCalledTimes(1);
    failed.view.unmount();

    render({ accounts: { status: "ready", data: [] } });
    expect(screen.getByText(en.empty)).toBeTruthy();
  });

  it("offers Load more only while the server has more rows", () => {
    const first = render();
    expect(screen.queryByRole("button", { name: en.loadMore })).toBeNull();
    first.view.unmount();

    const more = render({ hasMore: true });
    fireEvent.click(screen.getByRole("button", { name: en.loadMore }));
    expect(more.props.onLoadMore).toHaveBeenCalledTimes(1);
  });

  it("has no Open action where the host offers no switch", () => {
    render();
    expect(screen.queryByRole("button", { name: /^Open/ })).toBeNull();
  });

  it("opens an account from its row; the account in use cannot be opened again", () => {
    const onOpen = vi.fn();
    render({ onOpen, activeAccountId: "a1" });
    expect(
      (
        screen.getByRole("button", {
          name: `${en.openActive}: Tập đoàn Minh An`,
        }) as HTMLButtonElement
      ).disabled,
    ).toBe(true);
    fireEvent.click(
      screen.getByRole("button", { name: `${en.open}: Tân Lộc Logistics` }),
    );
    expect(onOpen).toHaveBeenCalledWith(ACCOUNTS[2]);
  });

  it("holds every Open while one account is being checked", () => {
    render({ onOpen: vi.fn(), activeAccountId: "a1", openingId: "a3" });
    for (const name of ["Studio Hải Phòng", "Tân Lộc Logistics"]) {
      expect(
        (
          screen.getByRole("button", {
            name: `${en.open}: ${name}`,
          }) as HTMLButtonElement
        ).disabled,
      ).toBe(true);
    }
  });

  it("says why an account could not be opened, in both languages", () => {
    const lost = render({
      onOpen: vi.fn(),
      refusal: { name: "Studio Hải Phòng", reason: "lost" },
    });
    expect(screen.getByRole("alert").textContent).toContain(
      en.openLost.replace("{{name}}", "Studio Hải Phòng"),
    );
    lost.view.unmount();
    render({
      copy: viCopy,
      onOpen: vi.fn(),
      refusal: { name: "Studio Hải Phòng", reason: "unavailable" },
    });
    expect(screen.getByRole("alert").textContent).toContain(
      viCopy.openUnavailable.replace("{{name}}", "Studio Hải Phòng"),
    );
  });

  it("shows the plan column with a label only for the accounts the person owns or administers", () => {
    render({
      planLabels: {
        a1: { name: "Enterprise", tier: "Enterprise" },
        a2: { name: "Business", tier: "Pro" },
      },
    });
    expect(screen.getByText(en.columnPlan)).toBeTruthy();
    expect(screen.getByText("Enterprise")).toBeTruthy();
    expect(screen.getByText("Business")).toBeTruthy();
    // The Member row (a3) has no answer: nothing is drawn for it.
    const rows = screen
      .getAllByRole("listitem")
      .filter((li) => li.dataset.f === "acc-row");
    expect(rows[2]?.querySelectorAll('[data-f="tag"]')).toHaveLength(0);
  });

  it("has no plan column at all for a person who is only a Member everywhere", () => {
    render({
      accounts: {
        status: "ready",
        data: ACCOUNTS.filter((account) => account.myRole === "Member"),
      },
      planLabels: { a3: { name: "Business", tier: "Pro" } },
    });
    expect(screen.queryByText(en.columnPlan)).toBeNull();
    expect(screen.queryByText("Business")).toBeNull();
  });

  it("speaks Vietnamese for the plan column", () => {
    render({ copy: viCopy, planLabels: {} });
    expect(screen.getByText("Gói")).toBeTruthy();
  });
});
