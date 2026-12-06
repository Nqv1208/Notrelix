import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { I18nProvider } from "@notrelix/i18n";
import { AppError } from "@notrelix/kernel";

vi.mock("sonner", () => ({ toast: { error: vi.fn() } }));

import { toast } from "sonner";
import {
  collaborationLimitOf,
  CollaborationRateLimitBridge,
} from "../providers/collaboration-rate-limit-bridge";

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
          <CollaborationRateLimitBridge />
        </I18nProvider>
      </QueryClientProvider>,
    );
  });
}

const limited = (details: Record<string, unknown>) =>
  new AppError({
    kind: "rate_limited",
    status: 429,
    message: "Too many",
    details,
  });

async function fail(error: AppError) {
  const mutation = client
    .getMutationCache()
    .build(client, { mutationFn: () => Promise.reject(error) });
  await act(async () => {
    await mutation.execute(undefined).catch(() => {});
  });
}

beforeEach(() => {
  vi.mocked(toast.error).mockReset();
  client = new QueryClient({ defaultOptions: { mutations: { retry: false } } });
  host = document.createElement("div");
  document.body.append(host);
  root = createRoot(host);
});
afterEach(() => {
  act(() => root.unmount());
  host.remove();
});

describe("Collaboration rate-limit toast (UC-COL-H05)", () => {
  it("names the limited action and the wait the server asked for", async () => {
    mount();
    await fail(limited({ policy: "collaboration.comment", retryAfter: 12 }));
    expect(toast.error).toHaveBeenCalledWith("You are commenting too fast", {
      id: "collaboration-rate-limited",
      description: "Try again in 12 s.",
    });
  });

  it("reads a long wait in minutes, rounded up", async () => {
    mount();
    await fail(limited({ policy: "collaboration.upload", retryAfter: 61 }));
    expect(vi.mocked(toast.error).mock.calls[0]![1]?.description).toBe(
      "Try again in 2 min.",
    );
  });

  it("speaks Vietnamese when that is the language", async () => {
    mount("vi");
    await fail(limited({ policy: "collaboration.react", retryAfter: 5 }));
    expect(toast.error).toHaveBeenCalledWith(
      "Bạn đang thả cảm xúc quá nhanh",
      expect.objectContaining({ description: "Thử lại sau 5 giây." }),
    );
  });

  it("stays quiet for another feature's 429 and for any other refusal", async () => {
    mount();
    await fail(limited({ policy: "chat.message", retryAfter: 3 }));
    await fail(new AppError({ kind: "forbidden", message: "no" }));
    expect(toast.error).not.toHaveBeenCalled();
    expect(collaborationLimitOf(limited({}))).toBeNull();
  });
});
