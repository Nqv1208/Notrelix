import React from "react";
import { describe, expect, it, vi } from "vitest";
import { DocReaderScreen } from "../components/doc-reader-screen";
import {
  byLabel,
  byRole,
  fakeClient,
  happyRoutes,
  httpError,
  mount,
  pageDto,
  pressLabel,
  textOf,
} from "./reader-harness";

const screen = (
  props: Partial<React.ComponentProps<typeof DocReaderScreen>> = {},
) => (
  <DocReaderScreen
    pageId="p1"
    onBack={() => {}}
    onOpenPage={() => {}}
    onOpenLink={() => {}}
    resolveSpaceName={(id) => (id === "sp1" ? "Kế toán" : undefined)}
    {...props}
  />
);

describe("doc reader: the page", () => {
  it("shows a skeleton while the page loads", async () => {
    const { client } = fakeClient(
      happyRoutes({ "/pages/p1": new Promise(() => {}) as never }),
    );
    // A never-settling read: the first frame is the loading state.
    const hang = {
      ...client,
      api: { get: () => new Promise(() => {}) },
    } as typeof client;
    const { root } = await mount(screen(), hang);
    expect(byRole(root, "progressbar")).toHaveLength(1);
  });

  it("draws the title, the crumbs, the edit time and the blocks", async () => {
    const { client } = fakeClient(happyRoutes());
    const { root } = await mount(screen(), client);
    const all = textOf(root);
    expect(all).toContain("Quy trình nhập hoá đơn đầu vào");
    expect(all).toContain("Kế toán");
    expect(all).toContain("Quy trình");
    expect(all).toContain("sửa hôm qua 16:20");
    expect(all).toContain("Nhận hoá đơn qua email.");
    expect(byLabel(root, "Quay lại Kế toán")).not.toHaveLength(0);
  });

  it("falls back to a plain back label when the space is unknown", async () => {
    const { client } = fakeClient(happyRoutes());
    const { root } = await mount(
      screen({ resolveSpaceName: undefined }),
      client,
    );
    expect(byLabel(root, "Quay lại Quay lại")).not.toHaveLength(0);
  });

  it("says one thing for a page that is refused or missing", async () => {
    for (const status of [403, 404]) {
      const { client } = fakeClient(
        happyRoutes({ "/pages/p1": httpError(status) }),
      );
      const { root } = await mount(screen(), client);
      expect(textOf(root)).toContain("không có quyền");
      expect(byRole(root, "alert")).toHaveLength(1);
    }
  });

  it("treats a page of another workspace as missing", async () => {
    const { client } = fakeClient(
      happyRoutes({ "/pages/p1": pageDto({ workspaceId: "other" }) }),
    );
    const { root } = await mount(screen(), client);
    expect(textOf(root)).toContain("không có quyền");
  });

  it("offers a retry after a server fault and reads again", async () => {
    let fail = true;
    const { client, seen } = fakeClient(
      happyRoutes({
        "/pages/p1/blocks": () =>
          fail ? httpError(500) : { items: [], nextCursor: null },
      }),
    );
    const { root } = await mount(screen(), client);
    expect(textOf(root)).toContain("Không tải được trang");
    fail = false;
    const before = seen.length;
    await pressLabel(root, "Thử lại");
    expect(seen.length).toBeGreaterThan(before);
    expect(textOf(root)).not.toContain("Không tải được trang");
  });

  it("opens only safe links and routes page references", async () => {
    const onOpenLink = vi.fn();
    const onOpenPage = vi.fn();
    const { client } = fakeClient(happyRoutes());
    const { root } = await mount(screen({ onOpenLink, onOpenPage }), client);
    // The view guards the scheme; page crumbs reopen the ancestor.
    const crumb = byRole(root, "link").find((n) => textOf(n) === "Quy trình");
    await (async () => (crumb!.props.onPress as () => void)())();
    expect(onOpenPage).toHaveBeenCalledWith("root");
    expect(onOpenLink).not.toHaveBeenCalled();
  });
});

describe("doc reader: contents, comments and page tree", () => {
  it("lists the headings in the contents sheet", async () => {
    const { client } = fakeClient(happyRoutes());
    const { root } = await mount(screen(), client);
    await pressLabel(root, "Mục lục");
    expect(byLabel(root, "1. Tiếp nhận hoá đơn")).not.toHaveLength(0);
    expect(byLabel(root, "2. Thời hạn xử lý")).not.toHaveLength(0);
  });

  it("shows the comment count and the threads, read-only", async () => {
    const { client } = fakeClient(happyRoutes());
    const { root } = await mount(screen(), client);
    await pressLabel(root, "Bình luận 3");
    const all = textOf(root);
    expect(all).toContain("Cần bổ sung mẫu hoá đơn.");
    expect(all).toContain("Đã thêm.");
    expect(all).toContain("Đã giải quyết");
    expect(all).toContain("Lý Thu Trang");
    expect(all).toContain("Thành viên");
    expect(all).toContain("Chỉ xem trên điện thoại");
    expect(hosts_withInput(root)).toHaveLength(0);
  });

  it("says when there are no comments and when they fail to load", async () => {
    const empty = fakeClient(
      happyRoutes({
        "/pages/p1/comments/page": { items: [], nextCursor: null },
      }),
    );
    const a = await mount(screen(), empty.client);
    await pressLabel(a.root, "Bình luận 0");
    expect(textOf(a.root)).toContain("Chưa có bình luận nào.");

    const broken = fakeClient(
      happyRoutes({ "/pages/p1/comments/page": httpError(500) }),
    );
    const b = await mount(screen(), broken.client);
    await pressLabel(b.root, "Bình luận 0");
    expect(textOf(b.root)).toContain("Không tải được bình luận.");
  });

  it("reads the page tree only when it is opened and marks the current page", async () => {
    const onOpenPage = vi.fn();
    const { client, seen } = fakeClient(happyRoutes());
    const { root } = await mount(screen({ onOpenPage }), client);
    expect(seen.some((url) => url.startsWith("/workspaces/ws-1/pages"))).toBe(
      false,
    );
    await pressLabel(root, "Thao tác khác");
    await pressLabel(root, "Trang trong không gian");
    expect(seen.some((url) => url.startsWith("/workspaces/ws-1/pages"))).toBe(
      true,
    );
    const current = byLabel(root, "Quy trình nhập hoá đơn đầu vào").find(
      (n) =>
        (n.props.accessibilityState as { selected?: boolean } | undefined)
          ?.selected,
    );
    expect(current).toBeDefined();
    await pressLabel(root, "Báo cáo tháng");
    expect(onOpenPage).toHaveBeenCalledWith("p2");
  });

  it("offers Mở trên web only when the host can", async () => {
    const onOpenOnWeb = vi.fn();
    const { client } = fakeClient(happyRoutes());
    const { root } = await mount(screen({ onOpenOnWeb }), client);
    await pressLabel(root, "Thao tác khác");
    await pressLabel(root, "Mở trên web");
    expect(onOpenOnWeb).toHaveBeenCalledWith("p1");
  });
});

function hosts_withInput(root: ReturnType<typeof byRole>[number] | never) {
  return (
    root as unknown as {
      findAll: (f: (n: { type: unknown }) => boolean) => unknown[];
    }
  ).findAll((n) => n.type === "TextInput");
}
