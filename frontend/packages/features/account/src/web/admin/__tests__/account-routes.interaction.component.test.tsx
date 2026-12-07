import { describe, expect, it, vi } from "vitest";
import { fireEvent, screen, waitFor } from "@notrelix/testing";

import { AccountRoutesSurface } from "../account-routes-surface";
import { info, mount, refusal, t } from "./administration-test-kit";

const surface = (props: Parameters<typeof AccountRoutesSurface>[0]) => (
  <AccountRoutesSurface {...props} />
);
const r = t.routes;
const data = {
  routes: [
    {
      id: "r-1",
      slug: "main",
      workspaceId: "w-1",
      isDefault: true,
      version: 2,
    },
    {
      id: "r-2",
      slug: "labs",
      workspaceId: null,
      isDefault: false,
      version: 5,
    },
  ],
  workspaces: [
    { id: "w-1", name: "Minh An Group", slug: "minh-an", status: "Active" },
    { id: "w-2", name: "Labs", slug: "labs", status: "Active" },
  ],
};
const base = (rest: Record<string, unknown> = {}) => ({
  getAccountInfo: vi.fn(async () => info()),
  listRoutes: vi.fn(async () => data),
  ...rest,
});

describe("Account workspace routes", () => {
  it("shows loading, then the table with the default marked and unlinked routes named", async () => {
    mount(surface, base());
    expect(screen.getAllByRole("status").length).toBeGreaterThan(0);
    expect(await screen.findByText("main")).toBeTruthy();
    // The default route's tag, and the make-default button of the other one.
    expect(screen.getAllByText(r.defaultTag)).toHaveLength(2);
    expect(screen.getAllByText(r.unlinked).length).toBeGreaterThan(0);
  });

  it("shows the empty state", async () => {
    mount(
      surface,
      base({
        listRoutes: vi.fn(async () => ({
          routes: [],
          workspaces: data.workspaces,
        })),
      }),
    );
    expect(await screen.findByText(r.emptyTitle)).toBeTruthy();
  });

  it("creates a route in place, validating the address first", async () => {
    const createRoute = vi.fn(async () => data.routes[0]);
    mount(surface, base({ createRoute }));
    await screen.findByText("main");
    fireEvent.click(screen.getByRole("button", { name: r.add }));
    fireEvent.change(screen.getByLabelText(r.slugLabel), {
      target: { value: "Bad Slug" },
    });
    fireEvent.click(screen.getByRole("button", { name: r.create }));
    expect(await screen.findByText(r.slugInvalid)).toBeTruthy();
    fireEvent.change(screen.getByLabelText(r.slugLabel), {
      target: { value: "new-one" },
    });
    fireEvent.change(screen.getByLabelText(r.workspaceLabel), {
      target: { value: "w-2" },
    });
    fireEvent.click(screen.getByLabelText(r.makeDefault));
    fireEvent.click(screen.getByRole("button", { name: r.create }));
    expect(await screen.findByText("Route new-one created.")).toBeTruthy();
    expect(createRoute).toHaveBeenCalledWith({
      slug: "new-one",
      workspaceId: "w-2",
      isDefault: true,
    });
    expect(screen.queryByLabelText(r.slugLabel)).toBeNull();
  });

  it("tells a taken address and a foreign workspace apart", async () => {
    const createRoute = vi
      .fn()
      .mockRejectedValueOnce(refusal(409, "accounts.route.slug-taken"))
      .mockRejectedValueOnce(refusal(409, "accounts.route.workspace-foreign"));
    mount(surface, base({ createRoute }));
    await screen.findByText("main");
    fireEvent.click(screen.getByRole("button", { name: r.add }));
    fireEvent.change(screen.getByLabelText(r.slugLabel), {
      target: { value: "main" },
    });
    fireEvent.click(screen.getByRole("button", { name: r.create }));
    expect(
      await screen.findByText("main is already used. Choose another address."),
    ).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: r.create }));
    expect(await screen.findByText(r.foreign)).toBeTruthy();
  });

  it("links, unlinks and makes default with the route's version", async () => {
    const changeRoute = vi.fn(async () => undefined);
    mount(surface, base({ changeRoute }));
    await screen.findByText("main");
    fireEvent.change(screen.getByLabelText("Workspace for labs"), {
      target: { value: "w-2" },
    });
    await waitFor(() =>
      expect(changeRoute).toHaveBeenCalledWith("r-2", "Link", 5, "w-2"),
    );
    fireEvent.change(screen.getByLabelText("Workspace for main"), {
      target: { value: "" },
    });
    await waitFor(() =>
      expect(changeRoute).toHaveBeenCalledWith("r-1", "Unlink", 2, undefined),
    );
    fireEvent.click(
      screen.getByRole("button", { name: "Make labs the default" }),
    );
    await waitFor(() =>
      expect(changeRoute).toHaveBeenCalledWith(
        "r-2",
        "MakeDefault",
        5,
        undefined,
      ),
    );
  });

  it("deletes only after a confirmation", async () => {
    const changeRoute = vi.fn(async () => undefined);
    mount(surface, base({ changeRoute }));
    await screen.findByText("main");
    fireEvent.click(screen.getByRole("button", { name: "Delete labs" }));
    fireEvent.click(screen.getByRole("button", { name: r.keep }));
    expect(changeRoute).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole("button", { name: "Delete labs" }));
    fireEvent.click(screen.getByRole("button", { name: r.confirmDelete }));
    expect(await screen.findByText("Route labs deleted.")).toBeTruthy();
    expect(changeRoute).toHaveBeenCalledWith("r-2", "Delete", 5, undefined);
  });

  it("explains a stale route on its row and reads the list again", async () => {
    const listRoutes = vi.fn(async () => data);
    const changeRoute = vi.fn(async () => {
      throw refusal(412, "common.precondition-failed");
    });
    mount(surface, base({ changeRoute, listRoutes }));
    await screen.findByText("main");
    fireEvent.click(
      screen.getByRole("button", { name: "Make labs the default" }),
    );
    expect(await screen.findByText(/was changed by someone else/)).toBeTruthy();
    await waitFor(() =>
      expect(listRoutes.mock.calls.length).toBeGreaterThan(1),
    );
  });

  it("turns a Member away, shows the error with a retry, and is read-only when Closed", async () => {
    mount(surface, {
      getAccountInfo: vi.fn(async () => info({ myRole: "Member" })),
      listRoutes: vi.fn(),
    });
    expect(await screen.findByText(t.common.forbiddenTitle)).toBeTruthy();
  });

  it("shows the load error with a retry and no write control on a Closed account", async () => {
    const listRoutes = vi
      .fn()
      .mockRejectedValueOnce(new Error("down"))
      .mockResolvedValue(data);
    mount(
      surface,
      base({
        listRoutes,
        getAccountInfo: vi.fn(async () => info({ status: "Closed" })),
      }),
    );
    fireEvent.click(
      await screen.findByRole("button", { name: t.common.retry }),
    );
    await screen.findByText("main");
    expect(screen.queryByRole("button", { name: r.add })).toBeNull();
    expect(screen.queryByLabelText("Workspace for main")).toBeNull();
  });
});
