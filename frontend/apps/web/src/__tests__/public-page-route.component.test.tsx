import { act } from "react";
import { createRoot } from "react-dom/client";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { afterEach, describe, expect, it, vi } from "vitest";
import { I18nProvider } from "@notrelix/i18n";
import { docPageCopy } from "@notrelix/docs-web";
import { webCatalogs } from "../i18n/catalogs";

const api = { get: vi.fn() };

vi.mock("@tanstack/react-router", () => ({
  useParams: () => ({ linkToken: "tok-123" }),
}));
vi.mock("@notrelix/runtime-web", () => ({
  useFeatureRuntimeDependencies: () => ({
    api,
    endpoints: {
      publicPages: { detail: (token: string) => `/public/pages/${token}` },
    },
  }),
}));

const { PublicPageRoutePage } = await import("../routes/p/$linkToken");
const t = docPageCopy("en").publicPage;

async function show(until: string): Promise<HTMLElement> {
  const client = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  const mount = document.createElement("div");
  document.body.appendChild(mount);
  const root = createRoot(mount);
  await act(async () => {
    root.render(
      <QueryClientProvider client={client}>
        <I18nProvider catalogs={webCatalogs} initialLocale="en">
          <PublicPageRoutePage />
        </I18nProvider>
      </QueryClientProvider>,
    );
  });
  for (let attempt = 0; attempt < 120; attempt += 1) {
    if ((mount.textContent ?? "").includes(until)) break;
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve, 25));
    });
  }
  return mount;
}

afterEach(() => {
  api.get.mockReset();
  document.body.innerHTML = "";
});

describe("the public page route (UC-DCT-A15)", () => {
  it("reads the page by its token alone and shows it with the Made with Notrelix footer", async () => {
    api.get.mockResolvedValue({
      title: "Roadmap",
      icon: "📄",
      updatedAt: null,
      blocks: [
        {
          id: "b1",
          parentId: null,
          type: "Text",
          content: { v: 1, runs: [{ text: "Hello visitor", marks: [] }] },
          properties: {},
          position: "a0",
        },
      ],
    });

    const mount = await show("Hello visitor");

    expect(mount.textContent).toContain("Hello visitor");
    expect(api.get).toHaveBeenCalledWith("/public/pages/tok-123");
    expect(mount.textContent).toContain(t.madeWith);
  });

  it("says the link opens nothing on a 404, without telling why and without a retry", async () => {
    api.get.mockRejectedValue(
      Object.assign(new Error("nope"), { status: 404 }),
    );

    const mount = await show(t.unavailableTitle);

    expect(mount.querySelector('[role="alert"]')?.textContent).toContain(
      t.unavailableTitle,
    );
    expect(mount.querySelector("button")).toBeNull();
  });

  it("offers a retry when the read failed for another reason", async () => {
    api.get.mockRejectedValue(
      Object.assign(new Error("boom"), { status: 500 }),
    );

    const mount = await show(t.errorTitle);

    expect(mount.querySelector("button")?.textContent).toBe(t.retry);
  });
});
