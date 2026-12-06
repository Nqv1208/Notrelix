import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen } from "@notrelix/testing";
import type { Block } from "@notrelix/docs-core";

import { docsCopy } from "../../verification/docs-ui-fixtures";
import { DocPublicPageSurface } from "../doc-public-page-surface";

const t = docsCopy.publicPage;

function block(
  id: string,
  type: Block["type"],
  position: number,
  runs: { text: string; marks: object[] }[],
  extra: object = {},
): Block {
  return {
    id,
    pageId: "public",
    parentId: null,
    type,
    position,
    version: 1,
    createdAt: "2026-12-06T00:00:00Z",
    content: { v: 1, runs },
    properties: {},
    ...extra,
  } as unknown as Block;
}

const PAGE = {
  title: "Roadmap",
  icon: "📄",
  blocks: [
    block("h", "heading_1", 1000, [{ text: "Plan", marks: [] }]),
    block("p", "paragraph", 2000, [
      { text: "Read ", marks: [{ type: "bold" }] },
      { text: "safe", marks: [{ type: "link", href: "https://example.com" }] },
      {
        text: "unsafe",
        marks: [{ type: "link", href: "javascript:alert(1)" }],
      },
    ]),
    block("l1", "bulleted_list", 3000, [{ text: "one", marks: [] }]),
    block("l2", "bulleted_list", 4000, [{ text: "two", marks: [] }]),
    block("t", "todo", 5000, [{ text: "ship", marks: [] }], {
      properties: { checked: true },
    }),
  ],
};

describe("the public page (UC-DCT-A15)", () => {
  it("is a clean sheet: the page and the Made with Notrelix footer, and no app chrome, comments or edit controls", () => {
    const { container } = renderPureUi(
      <DocPublicPageSurface copy={docsCopy} status="ready" page={PAGE} />,
    );

    expect(
      screen.getByRole("heading", { level: 1, name: /Roadmap/ }),
    ).toBeTruthy();
    expect(
      screen.getByRole("heading", { level: 2, name: "Plan" }),
    ).toBeTruthy();
    expect(screen.getByText(t.madeWith)).toBeTruthy();
    expect(screen.getAllByRole("listitem")).toHaveLength(3);
    expect(container.querySelector("[contenteditable]")).toBeNull();
    expect(screen.queryByRole("button")).toBeNull();
    expect(screen.queryByRole("navigation")).toBeNull();
  });

  it("keeps a link only when its address is safe to follow", () => {
    renderPureUi(
      <DocPublicPageSurface copy={docsCopy} status="ready" page={PAGE} />,
    );

    const links = screen.getAllByRole("link");
    expect(links).toHaveLength(1);
    expect(links[0]!.getAttribute("href")).toBe("https://example.com");
    expect(links[0]!.getAttribute("rel")).toContain("noopener");
    expect(screen.getByText("unsafe")).toBeTruthy();
  });

  it("asks search engines and referrers to keep away while it is open, and cleans up after", () => {
    const view = renderPureUi(
      <DocPublicPageSurface copy={docsCopy} status="ready" page={PAGE} />,
    );

    expect(
      document.head
        .querySelector('meta[name="robots"]')
        ?.getAttribute("content"),
    ).toBe("noindex, nofollow");
    expect(
      document.head
        .querySelector('meta[name="referrer"]')
        ?.getAttribute("content"),
    ).toBe("no-referrer");
    view.unmount();
    expect(document.head.querySelector('meta[name="robots"]')).toBeNull();
  });

  it("draws loading, unavailable and failed, with a retry only for failed", () => {
    const onRetry = vi.fn();
    const loading = renderPureUi(
      <DocPublicPageSurface copy={docsCopy} status="loading" page={null} />,
    );
    expect(screen.getByRole("status").textContent).toBe(t.loading);
    loading.unmount();

    const gone = renderPureUi(
      <DocPublicPageSurface
        copy={docsCopy}
        status="unavailable"
        page={null}
        onRetry={onRetry}
      />,
    );
    expect(screen.getByRole("alert").textContent).toContain(t.unavailableTitle);
    expect(screen.queryByRole("button", { name: t.retry })).toBeNull();
    gone.unmount();

    renderPureUi(
      <DocPublicPageSurface
        copy={docsCopy}
        status="error"
        page={null}
        onRetry={onRetry}
      />,
    );
    fireEvent.click(screen.getByRole("button", { name: t.retry }));
    expect(onRetry).toHaveBeenCalledTimes(1);
    expect(screen.getByText(t.madeWith)).toBeTruthy();
  });
});
