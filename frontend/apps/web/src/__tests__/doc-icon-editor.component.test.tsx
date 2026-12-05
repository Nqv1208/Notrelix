import { act, createElement } from "react";
import { createRoot } from "react-dom/client";
import { describe, expect, it, vi } from "vitest";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import {
  createUseDocEditor,
  docsQueryKeys,
  type DocsApiClient,
  type PageApiEndpoints,
} from "@notrelix/docs-state";

// Only the two reads an icon write makes (the page and its breadcrumb).
const testEndpoints = {
  pages: {
    detail: (pageId: string) => `/pages/${pageId}`,
    breadcrumb: (pageId: string) => `/pages/${pageId}/breadcrumb`,
  },
} as unknown as PageApiEndpoints;

const page = (icon: string, version: number) => ({
  id: "page-1",
  workspaceId: "ws-1",
  title: "P",
  icon,
  createdAt: "2026-10-01T00:00:00.000Z",
  updatedAt: "2026-10-02T00:00:00.000Z",
  version,
});

function setup(
  patch: (body: unknown) => Promise<unknown>,
  stored = page("📄", 3),
) {
  const patchMock = vi.fn((_url: string, body: unknown) => patch(body));
  const api = {
    get: vi.fn((url: string) =>
      Promise.resolve(url.endsWith("/breadcrumb") ? [] : stored),
    ),
    post: vi.fn(),
    patch: patchMock,
    delete: vi.fn(),
  } as unknown as DocsApiClient;
  const client = new QueryClient({
    defaultOptions: { mutations: { retry: false }, queries: { retry: false } },
  });
  const invalidate = vi.spyOn(client, "invalidateQueries");
  client.setQueryData(docsQueryKeys.detail("ws-1", "page-1"), {
    ...page("📄", 3),
    blocks: [],
    breadcrumb: [],
  });
  const useDocEditor = createUseDocEditor(api, testEndpoints);
  const view: { result: { current: ReturnType<typeof useDocEditor> } } = {
    result: { current: undefined as never },
  };
  const Probe = () => {
    view.result.current = useDocEditor("ws-1", "page-1");
    return null;
  };
  (
    globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }
  ).IS_REACT_ACT_ENVIRONMENT = true;
  const root = createRoot(document.createElement("div"));
  void act(() =>
    root.render(
      createElement(QueryClientProvider, { client }, createElement(Probe)),
    ),
  );
  return { view, patchMock, invalidate, client };
}

const refused = (status: number) =>
  Promise.reject(Object.assign(new Error("refused"), { status }));

describe("useDocEditor.updateIcon", () => {
  it("quotes the page version and refreshes the tree and breadcrumbs when saved", async () => {
    const { view, patchMock, invalidate } = setup(() => Promise.resolve());
    let outcome: string | undefined;
    await act(async () => {
      outcome = await view.result.current.updateIcon("🚀");
    });
    expect(outcome).toBe("saved");
    expect(patchMock).toHaveBeenCalledWith(expect.any(String), {
      icon: "🚀",
      expectedVersion: 3,
    });
    const keys = invalidate.mock.calls.map((call) => JSON.stringify(call[0]));
    expect(keys.some((key) => key.includes("breadcrumb"))).toBe(true);
    expect(keys.some((key) => key.includes("list"))).toBe(true);
  });

  it("sends a cleared icon as an empty string", async () => {
    const { view, patchMock } = setup(() => Promise.resolve());
    await act(async () => {
      await view.result.current.updateIcon(null);
    });
    expect(patchMock).toHaveBeenCalledWith(expect.any(String), {
      icon: "",
      expectedVersion: 3,
    });
  });

  it("answers conflict on 412 and keeps the stored page in the cache", async () => {
    const { view, client } = setup(() => refused(412), page("🔥", 4));
    let outcome: string | undefined;
    await act(async () => {
      outcome = await view.result.current.updateIcon("🚀");
    });
    expect(outcome).toBe("conflict");
    expect(
      client.getQueryData<{ icon: string }>(
        docsQueryKeys.detail("ws-1", "page-1"),
      )?.icon,
    ).toBe("🔥");
  });

  it("treats a 412 whose stored icon is already the wanted one as saved", async () => {
    const { view } = setup(() => refused(412), page("🚀", 4));
    let outcome: string | undefined;
    await act(async () => {
      outcome = await view.result.current.updateIcon("🚀");
    });
    expect(outcome).toBe("saved");
  });

  it.each([
    [400, "invalid"],
    [403, "forbidden"],
    [404, "gone"],
    [409, "gone"],
    [500, "failed"],
  ] as const)("maps %s to %s", async (status, expected) => {
    const { view } = setup(() => refused(status));
    let outcome: string | undefined;
    await act(async () => {
      outcome = await view.result.current.updateIcon("🚀");
    });
    expect(outcome).toBe(expected);
  });
});
