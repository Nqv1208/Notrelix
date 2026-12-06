import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import {
  onlineManager,
  QueryClient,
  QueryClientProvider,
} from "@tanstack/react-query";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { I18nProvider } from "@notrelix/i18n";
import { AppError } from "@notrelix/kernel";

vi.mock("sonner", () => ({ toast: { error: vi.fn() } }));

import { toast } from "sonner";
import { OfflineWriteBridge } from "../providers/offline-bridge";
import { OfflineBannerHost } from "../shell/workspace/offline-banner-host";

(
  globalThis as typeof globalThis & { IS_REACT_ACT_ENVIRONMENT?: boolean }
).IS_REACT_ACT_ENVIRONMENT = true;

let root: Root;
let host: HTMLDivElement;
let client: QueryClient;

function mount(locale: "en" | "vi" = "en") {
  act(() => {
    root.render(
      <QueryClientProvider client={client}>
        <I18nProvider catalogs={[]} initialLocale={locale}>
          <OfflineBannerHost />
          <OfflineWriteBridge />
        </I18nProvider>
      </QueryClientProvider>,
    );
  });
}

const networkError = () =>
  new AppError({ kind: "network", message: "Failed to fetch" });

beforeEach(() => {
  vi.mocked(toast.error).mockReset();
  client = new QueryClient({
    defaultOptions: { mutations: { retry: false, networkMode: "always" } },
  });
  host = document.createElement("div");
  document.body.append(host);
  root = createRoot(host);
});
afterEach(() => {
  act(() => root.unmount());
  host.remove();
  onlineManager.setOnline(true);
});

describe("web offline policy UI (UC-PLT-L02)", () => {
  it("shows no banner online, a banner that names the policy when the network drops, and removes it on return", () => {
    mount();
    expect(host.querySelector("[data-f=offline-banner]")).toBeNull();

    act(() => onlineManager.setOnline(false));
    const banner = host.querySelector("[data-f=offline-banner]");
    expect(banner?.getAttribute("role")).toBe("status");
    expect(banner?.textContent).toContain("You are offline.");
    expect(banner?.textContent).toContain("not saved");

    act(() => onlineManager.setOnline(true));
    expect(host.querySelector("[data-f=offline-banner]")).toBeNull();
  });

  it("speaks Vietnamese when that is the language", () => {
    mount("vi");
    act(() => onlineManager.setOnline(false));
    expect(
      host.querySelector("[data-f=offline-banner]")?.textContent,
    ).toContain("ngoại tuyến");
  });

  it("says a write that could not reach the server was not saved, once, and retry sends it again", async () => {
    mount();
    const write = vi
      .fn()
      .mockRejectedValueOnce(networkError())
      .mockRejectedValueOnce(networkError())
      .mockResolvedValueOnce("saved");
    const mutation = client
      .getMutationCache()
      .build(client, { mutationFn: write });

    await act(async () => {
      await mutation.execute({ title: "x" }).catch(() => {});
      await mutation.execute({ title: "x" }).catch(() => {});
    });

    const calls = vi.mocked(toast.error).mock.calls;
    expect(calls).toHaveLength(2);
    expect(new Set(calls.map((call) => call[1]?.id)).size).toBe(1);
    expect(calls[0]![0]).toBe("Not saved");
    expect(calls[0]![1]?.description).toContain("still on screen");

    await act(async () => {
      (calls[1]![1]!.action as unknown as { onClick: () => void }).onClick();
    });
    expect(write).toHaveBeenCalledTimes(3);
    expect(write.mock.lastCall?.[0]).toEqual({ title: "x" });
    expect(mutation.state.status).toBe("success");
  });

  it("stays quiet for a write the server refused, which is not an offline case", async () => {
    mount();
    const mutation = client.getMutationCache().build(client, {
      mutationFn: () =>
        Promise.reject(new AppError({ kind: "forbidden", message: "no" })),
    });
    await act(async () => {
      await mutation.execute(undefined).catch(() => {});
    });
    expect(toast.error).not.toHaveBeenCalled();
  });
});
