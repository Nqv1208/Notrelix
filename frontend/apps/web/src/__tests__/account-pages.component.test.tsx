import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { afterEach, describe, expect, it, vi } from "vitest";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { AccountScopeProvider } from "@notrelix/query";
import { I18nProvider, type Locale } from "@notrelix/i18n";
import { ThemeProvider } from "@notrelix/ui-web";
import { webCatalogs } from "../i18n/catalogs";

type Handler = (url: string, body?: unknown) => unknown;

const runtime = vi.hoisted(() => ({
  get: undefined as Handler | undefined,
  patch: undefined as Handler | undefined,
  put: undefined as Handler | undefined,
  post: undefined as Handler | undefined,
  del: undefined as Handler | undefined,
  upload: undefined as
    ((url: string, form: FormData, options: unknown) => unknown) | undefined,
  navigate: undefined as unknown as (options: { to: string }) => unknown,
  search: {} as Record<string, unknown>,
}));

vi.mock("@notrelix/runtime-web", () => ({
  useAppRuntime: () => ({
    env: { mockApi: false, apiUrl: "https://api.test" },
    api: {
      api: {
        get: async (url: string) => runtime.get?.(url),
        patch: async (url: string, body: unknown) => runtime.patch?.(url, body),
        put: async (url: string, body: unknown) => runtime.put?.(url, body),
        post: async (url: string, body: unknown) => runtime.post?.(url, body),
        delete: async (url: string) => runtime.del?.(url),
        upload: async (url: string, form: FormData, options: unknown) =>
          runtime.upload?.(url, form, options),
      },
      endpoints: {
        auth: {
          bootstrap: "/auth/bootstrap",
          profile: "/auth/me",
          securitySummary: "/auth/security/summary",
          securityActivity: "/auth/security/activity",
          stepUpRequirement: "/auth/security/step-up/requirement",
          stepUpCompleteMfa: "/auth/security/step-up/complete-mfa",
          stepUpCompletePassword: "/auth/security/step-up/complete-password",
          stepUpClaimProvider: "/auth/security/step-up/claim-provider",
          oauthStepUpStart: (provider: string) =>
            `/auth/oauth/${provider}/step-up/start`,
          sessions: "/auth/sessions",
          sessionRevoke: (id: string) => `/auth/sessions/${id}/revoke`,
          sessionsRevokeOthers: "/auth/sessions/revoke-others",
          mfaEnrollmentStart: "/auth/mfa/enrollment/start",
          mfaEnrollmentVerify: "/auth/mfa/enrollment/verify",
          mfaDisable: "/auth/mfa/disable",
          mfaRecoveryCodes: "/auth/mfa/recovery-codes/regenerate",
          changePassword: "/auth/change-password",
        },
        users: {
          updateProfile: "/profile",
          preferences: "/profile/preferences",
          avatar: "/profile/avatar",
        },
        account: {
          workspaces: "/account/workspaces",
          defaultWorkspace: "/account/default-workspace",
          leaveWorkspace: (id: string) => `/account/workspaces/${id}`,
        },
        accounts: {
          deletedWorkspaces: (id: string) =>
            `/accounts/${id}/workspaces/deleted`,
          sso: "/accounts/security-policy/sso",
          ssoProvider: "/accounts/security-policy/sso/provider",
          ssoDomains: "/accounts/security-policy/sso/domains",
          ssoDomain: (id: string) =>
            `/accounts/security-policy/sso/domains/${id}`,
          ssoDomainVerify: (id: string) =>
            `/accounts/security-policy/sso/domains/${id}/verify`,
          ssoRequire: "/accounts/security-policy/sso/require",
          scim: "/accounts/security-policy/scim",
        },
        workspaces: {
          restore: (id: string) => `/workspaces/${id}/restore`,
          detail: (id: string) => `/workspaces/${id}`,
          myJobTitle: (id: string) => `/workspaces/${id}/members/me/job-title`,
          myMembership: (id: string) => `/workspaces/${id}/members/me`,
        },
        notifications: {
          list: "/notifications",
          read: (id: string) => `/notifications/${id}/read`,
          readAll: (id: string) => `/workspaces/${id}/inbox/read-all`,
          preferences: "/profile/notification-preferences",
        },
      },
    },
  }),
}));

vi.mock("@tanstack/react-router", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@tanstack/react-router")>()),
  useParams: () => ({ workspaceId: "w-1" }),
  useNavigate: () => vi.fn(),
  useSearch: () => runtime.search,
  useRouter: () => ({
    navigate: (options: { to: string }) => runtime.navigate(options),
  }),
}));

vi.mock("@/shell/guards/auth-guard", () => ({
  AuthGuard: ({ children }: { children: React.ReactNode }) => children,
}));

import { AccountOutsideWorkspacePage } from "../routes/account/workspaces";
import { AccountAppearancePage } from "../routes/workspaces/$workspaceId/account/appearance";
import { AccountNotificationsPage } from "../routes/workspaces/$workspaceId/account/notifications";
import { AccountSecurityPage } from "../routes/workspaces/$workspaceId/account/security";
import { AccountProfilePage } from "../routes/workspaces/$workspaceId/account/profile";
import { AccountWorkspacesPage } from "../routes/workspaces/$workspaceId/account/workspaces";

(
  globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }
).IS_REACT_ACT_ENVIRONMENT = true;

let root: Root | undefined;
let host: HTMLElement | undefined;

afterEach(() => {
  act(() => root?.unmount());
  host?.remove();
  root = undefined;
  host = undefined;
  runtime.get = undefined;
  runtime.patch = undefined;
  runtime.put = undefined;
  runtime.post = undefined;
  runtime.del = undefined;
  runtime.upload = undefined;
  runtime.navigate = vi.fn();
  runtime.search = {};
});

async function mount(page: React.ReactElement, locale: Locale) {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  host = document.createElement("div");
  document.body.appendChild(host);
  root = createRoot(host);
  await act(async () => {
    root?.render(
      <QueryClientProvider client={queryClient}>
        <AccountScopeProvider accountId="acc-test">
          <I18nProvider catalogs={webCatalogs} initialLocale={locale}>
            <ThemeProvider target={null}>{page}</ThemeProvider>
          </I18nProvider>
        </AccountScopeProvider>
      </QueryClientProvider>,
    );
  });
}

const text = () => host?.textContent ?? "";

/** Polls inside `act` so React state updates from queries stay wrapped. */
async function until(assertion: () => void, attempts = 60) {
  for (let attempt = 0; ; attempt += 1) {
    try {
      assertion();
      return;
    } catch (error) {
      if (attempt >= attempts) throw error;
      await act(async () => {
        await new Promise((resolve) => setTimeout(resolve, 10));
      });
    }
  }
}

/** Types into the first enabled text field (the name field of the profile). */
async function typeInFirstField(value: string) {
  const input = host?.querySelector(
    "input[id]:not([disabled])",
  ) as HTMLInputElement | null;
  if (!input) throw new Error("No input");
  const setter = Object.getOwnPropertyDescriptor(
    HTMLInputElement.prototype,
    "value",
  )?.set;
  await act(async () => {
    setter?.call(input, value);
    input.dispatchEvent(new Event("input", { bubbles: true }));
  });
}

async function clickButton(label: string) {
  const button = Array.from(host?.querySelectorAll("button") ?? []).find(
    (element) => element.textContent === label,
  );
  if (!button) throw new Error(`No button "${label}"`);
  await act(async () => {
    button.click();
  });
}

/** Radios are native inputs; switches carry the switch role. */
const controlSelector = (role: "radio" | "switch") =>
  role === "radio" ? 'input[type="radio"]' : '[role="switch"]';

const stateOf = (element: HTMLElement | undefined) =>
  element instanceof HTMLInputElement
    ? String(element.checked)
    : element?.getAttribute("aria-checked");

/** Clicks the radio or switch with this accessible name. */
async function clickControl(role: "radio" | "switch", name: string) {
  const control = Array.from(
    host?.querySelectorAll<HTMLElement>(controlSelector(role)) ?? [],
  ).find((element) => {
    const labelledBy = element.getAttribute("aria-labelledby");
    const label = labelledBy
      ? host?.querySelector(`[id="${labelledBy}"]`)?.textContent
      : (host?.querySelector(`label[for="${element.id}"]`)?.textContent ??
        element.closest("label")?.textContent ??
        element.textContent);
    return label === name || label?.startsWith(name);
  });
  if (!control) throw new Error(`No ${role} "${name}"`);
  await act(async () => {
    control.click();
  });
  return control;
}

const checked = (role: "radio" | "switch", name: string) =>
  stateOf(
    Array.from(
      host?.querySelectorAll<HTMLElement>(controlSelector(role)) ?? [],
    ).find((element) => {
      const labelledBy = element.getAttribute("aria-labelledby");
      const label = labelledBy
        ? host?.querySelector(`[id="${labelledBy}"]`)?.textContent
        : (host?.querySelector(`label[for="${element.id}"]`)?.textContent ??
          element.closest("label")?.textContent);
      return label?.startsWith(name);
    }),
  );

/** A routed GET: the profile and every account-page read. */
function reads(table: Record<string, unknown>): Handler {
  return (url) => {
    if (!(url in table)) throw new Error(`No fixture for ${url}`);
    const value = table[url];
    if (value instanceof Error) throw value;
    return value;
  };
}

const profile = {
  id: "u-1",
  name: "Ada Lovelace",
  email: "ada@example.com",
  avatarUrl: null,
};
const prefs = {
  locale: "vi",
  timezone: "Asia/Ho_Chi_Minh",
  theme: "light",
  phone: "+84912468135",
  phoneVisibleToWorkspaceMembers: false,
  version: 2,
};
const member = {
  userId: "u-1",
  jobTitle: "Implementation lead",
  version: 4,
  joinedAt: "2024-03-04T00:00:00.000Z",
};
const workspace = { id: "w-1", name: "Minh An Group" };
const base = {
  "/auth/me": profile,
  "/profile/preferences": prefs,
  "/workspaces/w-1": workspace,
  "/workspaces/w-1/members/me": member,
};

describe("AccountProfilePage container", () => {
  it("passes the Vietnamese copy and locale formatters to the surface", async () => {
    runtime.get = reads(base);
    await mount(<AccountProfilePage />, "vi");
    await until(() => expect(text()).toContain("Múi giờ"));
    expect(text()).toContain("Thành phố Hồ Chí Minh");
    // The join date is formatted for vi, not for en.
    expect(text()).toMatch(/Tham gia từ 04\/03\/2024/);
    expect(text()).not.toContain("Member since");
  });

  it("saves the name, the preferences with their version and the job title with the membership version", async () => {
    const stored = { ...profile };
    const patch = vi.fn((url: string, body: unknown) =>
      url === "/profile"
        ? Object.assign(stored, body)
        : { ...prefs, ...(body as object), version: 3 },
    );
    const put = vi.fn(() => ({}));
    // A read returns a copy: the cache must see a new object after the write.
    runtime.get = (url) =>
      url === "/auth/me"
        ? { ...stored }
        : (base as Record<string, unknown>)[url];
    runtime.patch = patch;
    runtime.put = put;
    await mount(<AccountProfilePage />, "en");
    await until(() => expect(text()).toContain("Time zone"));

    await typeInFirstField("  Ada King  ");
    await clickButton("Save changes");

    await until(() => expect(text()).toContain("Profile updated."));
    expect(patch).toHaveBeenCalledWith("/profile", { name: "Ada King" });
    // The phone and zone did not change, so no preferences write goes out.
    expect(patch).not.toHaveBeenCalledWith(
      "/profile/preferences",
      expect.anything(),
    );
    expect(put).not.toHaveBeenCalled();
  });

  it("saves the phone as an international number with its visibility in one preferences write", async () => {
    const patch = vi.fn((_url: string, body: unknown) => ({
      ...prefs,
      ...(body as object),
      version: 3,
    }));
    runtime.get = reads(base);
    runtime.patch = patch;
    await mount(<AccountProfilePage />, "en");
    await until(() => expect(text()).toContain("Time zone"));

    const setter = Object.getOwnPropertyDescriptor(
      HTMLInputElement.prototype,
      "value",
    )?.set;
    const phone = host?.querySelector<HTMLInputElement>('input[type="tel"]');
    const visible = host?.querySelector<HTMLInputElement>(
      'input[type="checkbox"]',
    );
    if (!phone || !visible) throw new Error("No phone controls");
    expect(visible.checked).toBe(false);
    await act(async () => {
      setter?.call(phone, "+84 (988) 000-111");
      phone.dispatchEvent(new Event("input", { bubbles: true }));
    });
    await act(async () => {
      visible.click();
    });
    await clickButton("Save changes");

    await until(() => expect(text()).toContain("Profile updated."));
    expect(patch).toHaveBeenCalledTimes(1);
    expect(patch).toHaveBeenCalledWith("/profile/preferences", {
      phone: "+84988000111",
      phoneVisibleToWorkspaceMembers: true,
      timezone: "Asia/Ho_Chi_Minh",
      expectedVersion: 2,
    });
  });

  describe("job title", () => {
    const JOB_TITLE_URL = "/workspaces/w-1/members/me/job-title";
    const conflict = "These settings were changed on another device";

    async function typeIntoJobTitle(value: string) {
      const input = host?.querySelector<HTMLInputElement>(
        'input[autocomplete="organization-title"]',
      );
      if (!input) throw new Error("No job title input");
      const setter = Object.getOwnPropertyDescriptor(
        HTMLInputElement.prototype,
        "value",
      )?.set;
      await act(async () => {
        setter?.call(input, value);
        input.dispatchEvent(new Event("input", { bubbles: true }));
      });
    }

    /** The membership read follows a job title write, as the producer does. */
    async function open() {
      let stored = { ...member };
      runtime.get = (url) =>
        url === "/workspaces/w-1/members/me"
          ? { ...stored }
          : (base as Record<string, unknown>)[url];
      const write = runtime.put;
      runtime.put = (url, body) => {
        const answer = write?.(url, body);
        if (answer instanceof Promise)
          return answer.then((value) => {
            stored = { ...stored, ...(body as object), version: 5 };
            return value;
          });
        stored = { ...stored, ...(body as object), version: 5 };
        return answer;
      };
      await mount(<AccountProfilePage />, "en");
      await until(() => expect(text()).toContain("Time zone"));
    }

    it("saves a changed job title with the membership version and says the profile was updated", async () => {
      const put = vi.fn(() => ({}));
      runtime.put = put;
      await open();
      await typeIntoJobTitle("  Lead  ");
      await clickButton("Save changes");
      await until(() => expect(text()).toContain("Profile updated."));
      expect(put).toHaveBeenCalledTimes(1);
      expect(put).toHaveBeenCalledWith(JOB_TITLE_URL, {
        jobTitle: "Lead",
        expectedVersion: 4,
      });
    });

    it("clears the job title when the field is blanked", async () => {
      const put = vi.fn(() => ({}));
      runtime.put = put;
      await open();
      await typeIntoJobTitle("   ");
      await clickButton("Save changes");
      await until(() => expect(text()).toContain("Profile updated."));
      expect(put).toHaveBeenCalledWith(JOB_TITLE_URL, {
        jobTitle: "",
        expectedVersion: 4,
      });
    });

    it("sends nothing when the job title is only re-spaced", async () => {
      const put = vi.fn(() => ({}));
      runtime.put = put;
      await open();
      await typeIntoJobTitle("  Implementation lead ");
      expect(
        Array.from(host?.querySelectorAll("button") ?? []).some(
          (button) => button.textContent === "Save changes",
        ),
      ).toBe(false);
      expect(put).not.toHaveBeenCalled();
    });

    it("refuses a job title over 100 characters before anything is sent", async () => {
      const put = vi.fn(() => ({}));
      runtime.put = put;
      await open();
      await typeIntoJobTitle("x".repeat(101));
      expect(text()).toContain("A job title is at most 100 characters.");
      expect(
        Array.from(host?.querySelectorAll("button") ?? []).find(
          (button) => button.textContent === "Save changes",
        )?.disabled,
      ).toBe(true);
      expect(put).not.toHaveBeenCalled();
    });

    it("disables the job title input while it is being saved", async () => {
      let finish: () => void = () => undefined;
      runtime.put = () =>
        new Promise((resolve) => {
          finish = () => resolve({});
        });
      await open();
      await typeIntoJobTitle("Lead");
      await clickButton("Save changes");
      const input = () =>
        host?.querySelector<HTMLInputElement>(
          'input[autocomplete="organization-title"]',
        );
      await until(() => expect(input()?.disabled).toBe(true));
      expect(text()).not.toContain("Profile updated.");
      await act(async () => finish());
      await until(() => expect(text()).toContain("Profile updated."));
      expect(input()?.disabled).toBe(false);
    });

    it("says nothing was saved when the membership changed elsewhere (412)", async () => {
      runtime.put = () => {
        throw Object.assign(new Error("stale"), { status: 412 });
      };
      await open();
      await typeIntoJobTitle("Lead");
      await clickButton("Save changes");
      await until(() => expect(text()).toContain(conflict));
      expect(text()).not.toContain("Profile updated.");
    });

    it("shows the generic save error on a server error or a network failure", async () => {
      runtime.put = () => {
        throw Object.assign(new Error("boom"), { status: 500 });
      };
      await open();
      await typeIntoJobTitle("Lead");
      await clickButton("Save changes");
      await until(() =>
        expect(text()).toContain("We couldn't save your changes."),
      );
      expect(text()).not.toContain(conflict);
      expect(text()).not.toContain("Profile updated.");

      runtime.put = () => {
        throw new TypeError("Failed to fetch");
      };
      await typeIntoJobTitle("Lead 2");
      await clickButton("Save changes");
      await until(() =>
        expect(text()).toContain("We couldn't save your changes."),
      );
      expect(text()).not.toContain("Profile updated.");
    });
  });

  it("shows the localized error with a retry when the profile cannot load", async () => {
    runtime.get = reads({ ...base, "/auth/me": new Error("boom") });
    await mount(<AccountProfilePage />, "vi");
    await until(() => expect(text()).toContain("Không thể tải hồ sơ của bạn."));

    runtime.get = reads(base);
    await clickButton("Thử lại");
    await until(() => expect(text()).toContain("Múi giờ"));
  });
});

describe("AccountProfilePage profile photo", () => {
  const png = () =>
    new File([new Uint8Array([0x89, 0x50])], "me.png", { type: "image/png" });

  async function pick(file: File) {
    const input = host?.querySelector<HTMLInputElement>("input[type=file]");
    if (!input) throw new Error("No file input");
    await act(async () => {
      Object.defineProperty(input, "files", {
        value: [file],
        configurable: true,
      });
      input.dispatchEvent(new Event("change", { bubbles: true }));
    });
  }

  it("sends the File itself, shows the new photo and keeps the session user in step", async () => {
    const upload = vi.fn(() => ({
      avatarUrl: "/api/v1/users/u-1/avatar?v=a1",
    }));
    let current: unknown = profile;
    runtime.get = (url) =>
      url === "/auth/me" ? current : (base as Record<string, unknown>)[url];
    runtime.upload = upload;
    await mount(<AccountProfilePage />, "en");
    await until(() => expect(text()).toContain("Time zone"));
    const file = png();
    current = { ...profile, avatarUrl: "/api/v1/users/u-1/avatar?v=a1" };
    await pick(file);
    await until(() => expect(upload).toHaveBeenCalledTimes(1));
    const [url, form, options] = upload.mock.calls[0] as unknown as [
      string,
      FormData,
      { method: string },
    ];
    expect(url).toBe("/profile/avatar");
    expect(form.get("file")).toBeInstanceOf(File);
    expect((form.get("file") as File).name).toBe("me.png");
    expect(options).toMatchObject({ method: "PUT" });
    await until(() => expect(host?.querySelector("img")).not.toBeNull());
    expect(host?.querySelector("img")?.getAttribute("src")).toContain(
      "/api/v1/users/u-1/avatar?v=a1",
    );
    expect(text()).not.toContain("We couldn't");
  });

  it("refuses a wrong type or a big file before sending, and says why", async () => {
    const upload = vi.fn();
    runtime.get = reads(base);
    runtime.upload = upload;
    await mount(<AccountProfilePage />, "en");
    await until(() => expect(text()).toContain("Time zone"));
    await pick(new File(["x"], "me.gif", { type: "image/gif" }));
    await until(() => expect(text()).toContain("Choose a PNG, JPEG or WebP."));
    await pick(
      new File([new Uint8Array(1_500_001)], "big.png", { type: "image/png" }),
    );
    await until(() => expect(text()).toContain("That photo is too large."));
    expect(upload).not.toHaveBeenCalled();
  });

  it("explains the producer's refusals: too large and unsupported format", async () => {
    runtime.get = reads(base);
    await mount(<AccountProfilePage />, "en");
    await until(() => expect(text()).toContain("Time zone"));
    runtime.upload = () => {
      throw Object.assign(new Error("big"), {
        status: 413,
        code: "identity.avatar.too-large",
      });
    };
    await pick(png());
    await until(() => expect(text()).toContain("That photo is too large."));
    runtime.upload = () => {
      throw Object.assign(new Error("fmt"), {
        status: 415,
        code: "identity.avatar.unsupported-format",
      });
    };
    await pick(png());
    await until(() => expect(text()).toContain("Choose a PNG, JPEG or WebP."));
    runtime.upload = () => {
      throw new Error("down");
    };
    await pick(png());
    await until(() =>
      expect(text()).toContain("We couldn't change your photo."),
    );
  });

  it("removes the photo and updates the profile", async () => {
    let current: unknown = {
      ...profile,
      avatarUrl: "/api/v1/users/u-1/avatar?v=a1",
    };
    const del = vi.fn(() => {
      current = { ...profile, avatarUrl: null };
      return { avatarUrl: null };
    });
    runtime.get = (url) =>
      url === "/auth/me" ? current : (base as Record<string, unknown>)[url];
    runtime.del = del;
    await mount(<AccountProfilePage />, "en");
    await until(() => expect(text()).toContain("Remove photo"));
    await clickButton("Remove photo");
    // It asks first; keeping the photo changes nothing.
    await until(() => expect(text()).toContain("Remove your photo?"));
    await clickButton("Keep it");
    expect(del).not.toHaveBeenCalled();
    await clickButton("Remove photo");
    await clickButton("Remove");
    await until(() => expect(del).toHaveBeenCalledWith("/profile/avatar"));
    await until(() => expect(text()).not.toContain("Remove photo"));
  });
});

describe("AccountAppearancePage container", () => {
  it("passes the Vietnamese copy and the current device appearance to the surface", async () => {
    runtime.get = reads(base);
    await mount(<AccountAppearancePage />, "vi");
    await until(() => expect(text()).toContain("Thu gọn theo mặc định"));
    expect(text()).toContain("Chế độ hiển thị");
    expect(text()).toContain("Màu nhấn");
    expect(text()).not.toContain("Accent color");
    expect(checked("radio", "Sáng")).toBe("true");
    expect(checked("radio", "Xanh Notrelix")).toBe("true");
    expect(checked("radio", "Tiếng Việt")).toBe("true");
    await until(() => expect(text()).toContain("Minh An Group"));
  });

  it("applies a mode choice to the theme runtime and mirrors light/dark/system to the account with the version", async () => {
    const patch = vi.fn((_url: string, body: unknown) => ({
      ...prefs,
      ...(body as object),
    }));
    runtime.get = reads(base);
    runtime.patch = patch;
    await mount(<AccountAppearancePage />, "en");
    await until(() => expect(text()).toContain("Accent color"));
    // The mirror quotes the version it read the preferences at.
    await until(() => expect(text()).toContain("Collapsed by default"));

    await clickControl("radio", "Dark");
    expect(checked("radio", "Dark")).toBe("true");
    await until(() =>
      expect(patch).toHaveBeenCalledWith("/profile/preferences", {
        theme: "dark",
        expectedVersion: 2,
      }),
    );
    await until(() => expect(text()).toContain("Saved."));

    patch.mockClear();
    await clickControl("radio", "High contrast");
    expect(checked("radio", "High contrast")).toBe("true");
    expect(patch).not.toHaveBeenCalled();
  });

  it("applies an accent choice and switches the language through the runtimes", async () => {
    runtime.get = reads(base);
    runtime.patch = (_url, body) => ({ ...prefs, ...(body as object) });
    await mount(<AccountAppearancePage />, "en");
    await until(() => expect(text()).toContain("Accent color"));
    await clickControl("radio", "Coral");
    expect(checked("radio", "Coral")).toBe("true");
    expect(checked("radio", "Notrelix Blue")).toBe("false");
    await clickControl("radio", "Tiếng Việt");
    await until(() => expect(text()).toContain("Màu nhấn"));
  });

  it("keeps the sidebar default in this browser only and never sends it to the account", async () => {
    const patch = vi.fn();
    runtime.get = reads(base);
    runtime.patch = patch;
    await mount(<AccountAppearancePage />, "en");
    await until(() => expect(text()).toContain("Collapsed by default"));

    await clickControl("switch", "Collapsed by default");
    await until(() => expect(text()).toContain("Saved."));
    expect(patch).not.toHaveBeenCalled();
    expect(checked("switch", "Collapsed by default")).toBe("true");
  });
});

describe("AccountSecurityPage container", () => {
  const summary = {
    serverTime: "2026-10-12T03:40:00.000Z",
    hasPasswordCredential: true,
    passwordChangedAt: null,
    mfa: { isEnabled: true, recoveryCodesRemaining: 8 },
    activeSessionCount: 2,
    linkedProviders: [],
  };
  const sessions = [
    {
      id: "s-1",
      status: 0,
      createdAt: "2026-10-12T03:00:00.000Z",
      expiresAt: "2026-11-12T03:00:00.000Z",
      userAgent:
        "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 Chrome/126.0 Safari/537.36",
      isCurrent: true,
    },
    {
      id: "s-2",
      status: 0,
      createdAt: "2026-10-12T01:40:00.000Z",
      expiresAt: "2026-11-12T03:00:00.000Z",
      userAgent: "Mozilla/5.0 (iPhone; CPU iPhone OS 17_5) Mobile Safari/604.1",
      isCurrent: false,
    },
    {
      id: "s-3",
      status: 1,
      createdAt: "2026-10-01T01:40:00.000Z",
      expiresAt: "2026-11-01T03:00:00.000Z",
      userAgent: "Mozilla/5.0 (iPad) Safari/604.1",
      isCurrent: false,
    },
  ];
  /** The Account's single sign-on setup as a member (not the Owner) reads it. */
  const ssoSetup = {
    canManage: false,
    planIncluded: true,
    redirectUri: "https://api.example/api/v1/auth/sso/callback",
    requireSso: false,
    provider: null,
    domains: [],
  };
  const scimSetup = {
    on: false,
    planIncluded: true,
    hasVerifiedDomain: true,
    lastSyncAt: null,
    defaultWorkspaceIds: [],
    defaultWorkspaceRole: "Member",
    workspaces: [],
    recentFailures: [],
    baseUrl: "https://api.example/scim/v2",
  };
  const table = {
    "/auth/me": profile,
    "/workspaces/w-1": workspace,
    "/auth/bootstrap": { accountId: "acc-1" },
    "/accounts/security-policy/sso": ssoSetup,
    "/accounts/security-policy/scim": scimSetup,
    "/auth/security/summary": summary,
    "/auth/sessions": sessions,
    "/auth/security/activity": {
      items: [
        {
          id: "a-1",
          type: "SignInSucceeded",
          occurredAt: "2026-10-12T03:00:00.000Z",
          ipAddress: "10.0.0.1",
          userAgent: "Chrome/126.0 Macintosh",
        },
      ],
      nextCursor: null,
    },
  };

  it("derives devices from the user agent, shows only active sessions and the activity", async () => {
    runtime.get = reads(table);
    await mount(<AccountSecurityPage />, "vi");
    await until(() => expect(text()).toContain("Xác thực hai yếu tố"));
    expect(text()).toContain("2 phiên đang hoạt động");
    expect(text()).toContain("Chrome · macOS");
    expect(text()).toContain("Đăng nhập 2 giờ trước");
    expect(text()).toContain("Hoạt động bảo mật gần đây");
    expect(text()).toContain("Đã bật");
  });

  it("draws the single sign-on block: read-only for a member, the setup for the Owner", async () => {
    runtime.get = reads(table);
    await mount(<AccountSecurityPage />, "en");
    await until(() =>
      expect(text()).toContain(
        "Only the account Owner can set up single sign-on",
      ),
    );
    expect(host?.querySelector('[aria-label="Set up provider"]')).toBeNull();

    runtime.get = reads({
      ...table,
      "/accounts/security-policy/sso": { ...ssoSetup, canManage: true },
    });
    await mount(<AccountSecurityPage />, "en");
    await until(() => expect(text()).toContain("Set up provider"));
  });

  it("asks for a proof before creating new backup codes and shows them once", async () => {
    const post = vi.fn((url: string) =>
      url === "/auth/security/step-up/requirement"
        ? { requiredFactor: "MfaChallenge", challengeToken: "challenge-1" }
        : url === "/auth/security/step-up/complete-mfa"
          ? { proofToken: "proof-1" }
          : { recoveryCodes: ["AAAA-1111", "BBBB-2222"] },
    );
    runtime.get = reads(table);
    runtime.post = post;
    await mount(<AccountSecurityPage />, "en");
    await until(() => expect(text()).toContain("Backup codes"));
    await clickButton("Create new codes");
    await until(() =>
      expect(text()).toContain("Confirm to create new backup codes"),
    );
    await typeInFirstField("123456");
    await clickButton("Confirm");
    await until(() => expect(text()).toContain("AAAA-1111"));
    expect(post).toHaveBeenCalledWith("/auth/security/step-up/requirement", {
      purpose: "RegenerateRecoveryCodes",
    });
    expect(post).toHaveBeenCalledWith("/auth/mfa/recovery-codes/regenerate", {
      stepUpToken: "proof-1",
    });
  });

  it("turns two-factor on after a password proof, with a QR code of the producer's address, then shows the recovery codes once", async () => {
    let proofs = 0;
    const post = vi.fn((url: string) =>
      url === "/auth/security/step-up/requirement"
        ? { requiredFactor: "Password", challengeToken: null }
        : url === "/auth/security/step-up/complete-password"
          ? { proofToken: `proof-${++proofs}` }
          : url === "/auth/mfa/enrollment/start"
            ? {
                mfaMethodId: "method-1",
                secret: "JBSWY3DPEHPK3PXP",
                otpAuthUri:
                  "otpauth://totp/Notrelix:ada%40example.com?secret=JBSWY3DPEHPK3PXP&issuer=Notrelix",
              }
            : {
                mfaMethodId: "method-1",
                recoveryCodes: ["AAAA-1111", "BBBB-2222"],
                otherSessionsEnded: 2,
              },
    );
    runtime.get = reads({
      ...table,
      "/auth/security/summary": {
        ...summary,
        mfa: { isEnabled: false, recoveryCodesRemaining: 0 },
      },
    });
    runtime.post = post;
    await mount(<AccountSecurityPage />, "en");
    await until(() =>
      expect(text()).toContain("Turn on two-factor authentication"),
    );
    await clickButton("Turn on two-factor authentication");
    // A session alone cannot enrol a factor: the password comes first.
    await until(() =>
      expect(text()).toContain("Confirm to turn on two-factor authentication"),
    );
    await typeInFirstField("old-password-1");
    await clickButton("Confirm");
    await until(() => expect(text()).toContain("JBSWY3DPEHPK3PXP"));
    expect(post).toHaveBeenCalledWith("/auth/mfa/enrollment/start", {
      stepUpToken: "proof-1",
    });
    expect(
      host?.querySelector(
        'svg[aria-label="QR code for your authenticator app"]',
      ),
    ).not.toBeNull();

    await typeInFirstField("482931");
    await clickButton("Confirm");
    await until(() => expect(text()).toContain("AAAA-1111"));
    // Activating spends its own proof and says how many other devices it signed out.
    expect(post).toHaveBeenCalledWith("/auth/mfa/enrollment/verify", {
      mfaMethodId: "method-1",
      code: "482931",
      stepUpToken: "proof-2",
    });
    expect(text()).toContain("2 other devices were signed out.");
  });

  describe("a person who signs in with a provider and has no password", () => {
    const providerOnly = {
      ...summary,
      hasPasswordCredential: false,
      mfa: { isEnabled: false, recoveryCodesRemaining: 0 },
      linkedProviders: ["Google"],
    };
    const providerTable = { ...table, "/auth/security/summary": providerOnly };
    const enrolment = {
      mfaMethodId: "method-1",
      secret: "JBSWY3DPEHPK3PXP",
      otpAuthUri:
        "otpauth://totp/Notrelix:ada%40example.com?secret=JBSWY3DPEHPK3PXP&issuer=Notrelix",
    };

    it("is offered the provider, never a password prompt, and leaves for the provider with the page to come back to", async () => {
      const assign = vi.fn();
      vi.stubGlobal("location", { ...window.location, assign });
      runtime.get = reads(providerTable);
      runtime.post = vi.fn((url: string) =>
        url === "/auth/security/step-up/requirement"
          ? { requiredFactor: "OAuth", challengeToken: null }
          : url === "/auth/oauth/Google/step-up/start"
            ? { authorizationUrl: "https://accounts.google.test/authorize?s=1" }
            : undefined,
      );
      await mount(<AccountSecurityPage />, "en");
      await until(() =>
        expect(text()).toContain("Turn on two-factor authentication"),
      );
      await clickButton("Turn on two-factor authentication");
      await until(() =>
        expect(text()).toContain(
          "Confirm to turn on two-factor authentication",
        ),
      );
      expect(host?.querySelector('input[type="password"]')).toBeNull();
      expect(text()).toContain("there is no password to enter");

      await clickButton("Confirm with Google");
      // A POST (no link can start it); the browser then leaves for the URL it answered.
      await until(() =>
        expect(assign).toHaveBeenCalledWith(
          "https://accounts.google.test/authorize?s=1",
        ),
      );
      expect(runtime.post).toHaveBeenCalledWith(
        "/auth/oauth/Google/step-up/start",
        {
          purpose: "EnrollMfa",
          returnUrl: "/workspaces/w-1/account/security?stepUp=enroll",
        },
      );
      vi.unstubAllGlobals();
    });

    it("comes back with the provider's proofs: the first starts the enrolment, the second activates it", async () => {
      runtime.search = { stepUp: "enroll" };
      runtime.get = reads(providerTable);
      const post = vi.fn((url: string) =>
        url === "/auth/security/step-up/claim-provider"
          ? { proofToken: "proof-1", spareProofToken: "proof-2" }
          : url === "/auth/mfa/enrollment/start"
            ? enrolment
            : {
                mfaMethodId: "method-1",
                recoveryCodes: ["AAAA-1111"],
                otherSessionsEnded: 0,
              },
      );
      runtime.post = post;
      await mount(<AccountSecurityPage />, "en");
      await until(() => expect(text()).toContain("JBSWY3DPEHPK3PXP"));
      expect(post).toHaveBeenCalledWith("/auth/mfa/enrollment/start", {
        stepUpToken: "proof-1",
      });

      await typeInFirstField("482931");
      await clickButton("Confirm");
      await until(() => expect(text()).toContain("AAAA-1111"));
      expect(post).toHaveBeenCalledWith("/auth/mfa/enrollment/verify", {
        mfaMethodId: "method-1",
        code: "482931",
        stepUpToken: "proof-2",
      });
    });

    it("spends the proof on the action that asked for it (sign out the other devices)", async () => {
      runtime.search = { stepUp: "others" };
      runtime.get = reads(providerTable);
      const post = vi.fn((url: string) =>
        url === "/auth/security/step-up/claim-provider"
          ? { proofToken: "proof-1", spareProofToken: null }
          : { revokedCount: 1 },
      );
      runtime.post = post;
      await mount(<AccountSecurityPage />, "en");
      await until(() =>
        expect(post).toHaveBeenCalledWith("/auth/sessions/revoke-others", {
          stepUpToken: "proof-1",
        }),
      );
    });

    it("says the provider could not confirm the person, and asks nothing of the backend", async () => {
      runtime.search = { stepUp: "others", stepUpResult: "failed" };
      runtime.get = reads(providerTable);
      const post = vi.fn();
      runtime.post = post;
      await mount(<AccountSecurityPage />, "en");
      await until(() =>
        expect(host?.querySelector('[role="alert"]')?.textContent).toContain(
          "We could not confirm you with Google",
        ),
      );
      expect(host?.querySelector('input[type="password"]')).toBeNull();
      expect(post).not.toHaveBeenCalled();
    });

    it("says so when the proof is gone (the claim is refused), and offers the provider again", async () => {
      runtime.search = { stepUp: "enroll" };
      runtime.get = reads(providerTable);
      runtime.post = vi.fn(() => {
        throw Object.assign(new Error("invalid"), {
          status: 400,
          code: "identity.security.step-up-invalid",
        });
      });
      await mount(<AccountSecurityPage />, "en");
      await until(() =>
        expect(host?.querySelector('[role="alert"]')?.textContent).toContain(
          "We could not confirm you with Google",
        ),
      );
      expect(text()).toContain("Confirm with Google");
    });
  });

  it("changes the password with a second-factor proof, then tells the person every session ended", async () => {
    const post = vi.fn((url: string) =>
      url === "/auth/security/step-up/requirement"
        ? { requiredFactor: "MfaChallenge", challengeToken: "challenge-1" }
        : url === "/auth/security/step-up/complete-mfa"
          ? { proofToken: "proof-1" }
          : undefined,
    );
    runtime.get = reads(table);
    runtime.post = post;
    await mount(<AccountSecurityPage />, "en");
    await until(() => expect(text()).toContain("Change password"));
    await clickButton("Change password");
    await until(() => expect(text()).toContain("Change your password"));

    const fill = async (label: string, value: string) => {
      const field = Array.from(host?.querySelectorAll("label") ?? []).find(
        (element) => element.textContent === label,
      );
      const input = host?.querySelector<HTMLInputElement>(
        `#${CSS.escape(field?.htmlFor ?? "")}`,
      );
      if (!input) throw new Error(`No field "${label}"`);
      const setter = Object.getOwnPropertyDescriptor(
        HTMLInputElement.prototype,
        "value",
      )?.set;
      await act(async () => {
        setter?.call(input, value);
        input.dispatchEvent(new Event("input", { bubbles: true }));
      });
    };
    await fill("Current password", "old-password-1");
    await fill("Code", "123456");
    await fill("New password", "new-password-2");
    await fill("Repeat the new password", "new-password-2");
    const submit = Array.from(host?.querySelectorAll("button") ?? []).filter(
      (element) => element.textContent === "Change password",
    );
    await act(async () => {
      submit[submit.length - 1]?.click();
    });

    await until(() => expect(text()).toContain("Password changed"));
    expect(post).toHaveBeenCalledWith("/auth/security/step-up/requirement", {
      purpose: "ChangePassword",
    });
    expect(post).toHaveBeenCalledWith("/auth/change-password", {
      currentPassword: "old-password-1",
      newPassword: "new-password-2",
      stepUpToken: "proof-1",
    });
    expect(text()).toContain("signed out of every device");
  });

  it("says the current password is wrong when the producer refuses it", async () => {
    const post = vi.fn((url: string) => {
      if (url === "/auth/security/step-up/requirement")
        return {
          requiredFactor: "MfaChallenge",
          challengeToken: "challenge-1",
        };
      if (url === "/auth/security/step-up/complete-mfa")
        return { proofToken: "proof-1" };
      throw Object.assign(new Error("refused"), {
        status: 400,
        code: "identity.auth.invalid-current-password",
      });
    });
    runtime.get = reads(table);
    runtime.post = post;
    await mount(<AccountSecurityPage />, "en");
    await until(() => expect(text()).toContain("Change password"));
    await clickButton("Change password");
    await until(() => expect(text()).toContain("Change your password"));
    const inputs = Array.from(
      host?.querySelectorAll<HTMLInputElement>("form input") ?? [],
    );
    const setter = Object.getOwnPropertyDescriptor(
      HTMLInputElement.prototype,
      "value",
    )?.set;
    const values = [
      "old-password-1",
      "123456",
      "new-password-2",
      "new-password-2",
    ];
    for (const [index, input] of inputs.entries())
      await act(async () => {
        setter?.call(input, values[index] ?? "");
        input.dispatchEvent(new Event("input", { bubbles: true }));
      });
    const submit = Array.from(host?.querySelectorAll("button") ?? []).filter(
      (element) => element.textContent === "Change password",
    );
    await act(async () => {
      submit[submit.length - 1]?.click();
    });
    await until(() => expect(text()).toContain("That password is not right."));
    expect(text()).not.toContain("signed out of every device, including");
  });

  /** The button of the device row that is not this device. */
  const otherDeviceSignOut = () =>
    Array.from(
      host?.querySelectorAll<HTMLButtonElement>(
        'button[aria-label^="Sign out "]',
      ) ?? [],
    ).find((b) => !b.getAttribute("aria-label")?.includes("(this device)"));
  const thisDeviceSignOut = () =>
    Array.from(
      host?.querySelectorAll<HTMLButtonElement>(
        'button[aria-label^="Sign out "]',
      ) ?? [],
    ).find((b) => b.getAttribute("aria-label")?.includes("(this device)"));

  it("signs out another device, says when it was already gone, and shows a failure as a failure", async () => {
    let revoke: () => unknown = () => undefined;
    const post = vi.fn((url: string) =>
      url.endsWith("/revoke") ? revoke() : undefined,
    );
    const get = vi.fn(reads(table));
    runtime.get = get;
    runtime.post = post;
    await mount(<AccountSecurityPage />, "en");
    await until(() => expect(text()).toContain("Active sessions"));

    await act(async () => otherDeviceSignOut()?.click());
    await until(() => expect(text()).toContain("Signed out."));
    expect(post).toHaveBeenCalledWith("/auth/sessions/s-2/revoke", {});

    // The producer answers 404 for a session already gone or not the caller's: the list is read again and says so.
    const reads404 = get.mock.calls.filter(
      ([url]) => url === "/auth/sessions",
    ).length;
    revoke = () => {
      throw Object.assign(new Error("gone"), { status: 404 });
    };
    await act(async () => otherDeviceSignOut()?.click());
    await until(() =>
      expect(text()).toContain("That device was already signed out."),
    );
    await until(() =>
      expect(
        get.mock.calls.filter(([url]) => url === "/auth/sessions").length,
      ).toBeGreaterThan(reads404),
    );
    expect(host?.querySelector('[role="alert"]')).toBeNull();

    revoke = () => {
      throw Object.assign(new Error("boom"), { status: 500 });
    };
    await act(async () => otherDeviceSignOut()?.click());
    await until(() =>
      expect(host?.querySelector('[role="alert"]')).not.toBeNull(),
    );
  });

  it("asks before signing this device out, keeps it on Cancel, and ends it only after the confirmation", async () => {
    const post = vi.fn(() => undefined);
    runtime.get = reads(table);
    runtime.post = post;
    await mount(<AccountSecurityPage />, "en");
    await until(() => expect(text()).toContain("Active sessions"));

    await act(async () => thisDeviceSignOut()?.click());
    await until(() => expect(text()).toContain("Sign out of this device?"));
    expect(post).not.toHaveBeenCalled();
    await clickButton("Cancel");
    expect(text()).not.toContain("Sign out of this device?");
    expect(post).not.toHaveBeenCalled();

    await act(async () => thisDeviceSignOut()?.click());
    await until(() => expect(text()).toContain("Sign out of this device?"));
    await clickButton("Sign out");
    await until(() =>
      expect(post).toHaveBeenCalledWith("/auth/sessions/s-1/revoke", {}),
    );
  });

  it("turns two-factor off after a code, then says every session ended", async () => {
    const post = vi.fn((url: string) =>
      url === "/auth/security/step-up/requirement"
        ? { requiredFactor: "MfaChallenge", challengeToken: "challenge-1" }
        : url === "/auth/security/step-up/complete-mfa"
          ? { proofToken: "proof-1" }
          : undefined,
    );
    runtime.get = reads(table);
    runtime.post = post;
    await mount(<AccountSecurityPage />, "en");
    await until(() => expect(text()).toContain("Two-factor authentication"));
    await clickButton("Turn off two-factor authentication");
    await until(() =>
      expect(text()).toContain("Confirm to turn off two-factor authentication"),
    );
    await typeInFirstField("123456");
    await clickButton("Confirm");
    await until(() =>
      expect(text()).toContain("Two-factor authentication is off"),
    );
    expect(post).toHaveBeenCalledWith("/auth/security/step-up/requirement", {
      purpose: "DisableMfa",
    });
    expect(post).toHaveBeenCalledWith("/auth/mfa/disable", {
      stepUpToken: "proof-1",
    });
  });

  it("answers a wrong code, a throttled step and an expired verification in words, and opens a fresh challenge when it expired", async () => {
    let complete: () => unknown = () => ({ proofToken: "proof-1" });
    let requirements = 0;
    const post = vi.fn((url: string) => {
      if (url === "/auth/security/step-up/requirement") {
        requirements += 1;
        return {
          requiredFactor: "MfaChallenge",
          challengeToken: `challenge-${requirements}`,
        };
      }
      if (url === "/auth/security/step-up/complete-mfa") return complete();
      return { recoveryCodes: ["AAAA-1111"] };
    });
    runtime.get = reads(table);
    runtime.post = post;
    await mount(<AccountSecurityPage />, "en");
    await until(() => expect(text()).toContain("Backup codes"));
    await clickButton("Create new codes");
    await until(() =>
      expect(text()).toContain("Confirm to create new backup codes"),
    );

    complete = () => {
      throw Object.assign(new Error("wrong"), {
        status: 400,
        code: "identity.security.step-up-invalid-code",
      });
    };
    await typeInFirstField("000000");
    await clickButton("Confirm");
    await until(() => expect(text()).toContain("That code is not right"));
    expect(requirements).toBe(1);

    complete = () => {
      throw Object.assign(new Error("slow down"), {
        status: 429,
        details: { retryAfterSeconds: 42 },
      });
    };
    await typeInFirstField("000001");
    await clickButton("Confirm");
    await until(() =>
      expect(text()).toContain("Too many tries. Try again in 42 seconds."),
    );
    expect(
      (
        Array.from(host?.querySelectorAll("button") ?? []).find(
          (b) => b.textContent === "Confirm",
        ) as HTMLButtonElement
      ).disabled,
    ).toBe(true);

    // Out of tries or too old: a fresh challenge opens for the same step and the page says so.
    runtime.post = vi.fn((url: string) => {
      if (url === "/auth/security/step-up/requirement") {
        requirements += 1;
        return { requiredFactor: "MfaChallenge", challengeToken: "fresh" };
      }
      throw Object.assign(new Error("expired"), {
        status: 400,
        code: "identity.security.step-up-invalid",
      });
    });
    await clickButton("Cancel");
    await clickButton("Create new codes");
    await until(() =>
      expect(text()).toContain("Confirm to create new backup codes"),
    );
    await typeInFirstField("000002");
    await clickButton("Confirm");
    await until(() => expect(text()).toContain("That verification expired"));
    expect(requirements).toBeGreaterThanOrEqual(3);
  });

  it("refuses a wrong password at the proof step, and a wrong first code at the activation, without losing the setup", async () => {
    let proofs = 0;
    const verify: () => unknown = () => {
      throw Object.assign(new Error("wrong"), {
        status: 400,
        code: "identity.mfa.invalid-verification-code",
      });
    };
    let password: () => unknown = () => {
      throw Object.assign(new Error("wrong"), {
        status: 400,
        code: "identity.security.step-up-invalid-password",
      });
    };
    const post = vi.fn((url: string) =>
      url === "/auth/security/step-up/requirement"
        ? { requiredFactor: "Password", challengeToken: null }
        : url === "/auth/security/step-up/complete-password"
          ? (password(), { proofToken: `proof-${++proofs}` })
          : url === "/auth/mfa/enrollment/start"
            ? {
                mfaMethodId: "method-1",
                secret: "JBSWY3DPEHPK3PXP",
                otpAuthUri: "",
              }
            : verify(),
    );
    runtime.get = reads({
      ...table,
      "/auth/security/summary": {
        ...summary,
        mfa: { isEnabled: false, recoveryCodesRemaining: 0 },
      },
    });
    runtime.post = post;
    await mount(<AccountSecurityPage />, "en");
    await until(() =>
      expect(text()).toContain("Turn on two-factor authentication"),
    );
    await clickButton("Turn on two-factor authentication");
    await until(() =>
      expect(text()).toContain("Confirm to turn on two-factor authentication"),
    );
    await typeInFirstField("wrong-password");
    await clickButton("Confirm");
    await until(() => expect(text()).toContain("That password is not right."));
    expect(post).not.toHaveBeenCalledWith(
      "/auth/mfa/enrollment/start",
      expect.anything(),
    );

    password = () => undefined;
    await typeInFirstField("old-password-1");
    await clickButton("Confirm");
    await until(() => expect(text()).toContain("JBSWY3DPEHPK3PXP"));
    await typeInFirstField("000000");
    await clickButton("Confirm");
    await until(() => expect(text()).toContain("That code is not right"));
    // The key stays on screen so the person can try the next code.
    expect(text()).toContain("JBSWY3DPEHPK3PXP");
  });

  it("shows the localized error with a retry when the settings cannot load", async () => {
    runtime.get = reads({
      ...table,
      "/auth/security/summary": new Error("boom"),
    });
    await mount(<AccountSecurityPage />, "vi");
    await until(() =>
      expect(text()).toContain("Không thể tải cài đặt bảo mật của bạn."),
    );
    runtime.get = reads(table);
    await clickButton("Thử lại");
    await until(() => expect(text()).toContain("Xác thực hai yếu tố"));
  });
});

describe("AccountNotificationsPage container", () => {
  const prefsOf = {
    version: 3,
    rows: [
      { type: "assigned", inApp: true, email: true },
      { type: "mention", inApp: true, email: true },
      { type: "approval", inApp: true, email: true },
      { type: "overdue", inApp: true, email: false },
      { type: "watching", inApp: true, email: false },
      { type: "invitation", inApp: true, email: true },
      { type: "digest", inApp: false, email: false },
    ],
  };
  const url = "/profile/notification-preferences";
  const table = { "/auth/me": profile, [url]: prefsOf };
  const cell = (name: string) =>
    host?.querySelector<HTMLElement>(`[role="checkbox"][aria-label="${name}"]`);

  it("passes the Vietnamese copy and the saved choices of the account to the surface", async () => {
    runtime.get = reads(table);
    await mount(<AccountNotificationsPage />, "vi");
    await until(() => expect(text()).toContain("mọi workspace của bạn"));
    expect(text()).toContain("@Ada Lovelace");
    // Mobile is not offered; quiet hours are, off until saved.
    expect(text()).not.toContain("Di động");
    expect(text()).toContain("Giờ yên lặng");
    expect(
      cell("Được giao việc: Trong ứng dụng")?.getAttribute("aria-checked"),
    ).toBe("true");
    expect(
      cell("Tóm tắt hằng ngày: Trong ứng dụng")?.getAttribute("aria-checked"),
    ).toBe("false");
  });

  it("saves only the changed cell with the version it was read at", async () => {
    const patch = vi.fn(() => ({ ...prefsOf, version: 4 }));
    runtime.get = reads(table);
    runtime.patch = patch;
    await mount(<AccountNotificationsPage />, "en");
    await until(() => expect(text()).toContain("Daily digest"));
    await act(async () => cell("Daily digest: In the app")?.click());
    await clickButton("Save preferences");
    await until(() =>
      expect(text()).toContain("Notification preferences saved."),
    );
    expect(patch).toHaveBeenCalledWith(url, {
      expectedVersion: 3,
      rows: [{ type: "digest", inApp: true }],
    });
  });

  it("says the choices changed on another device, keeps the cells and refetches after a 412 (UC-COL-G12)", async () => {
    let reads412 = 0;
    runtime.get = (u) => {
      if (u === url) reads412 += 1;
      return (table as Record<string, unknown>)[u];
    };
    runtime.patch = () => {
      throw Object.assign(new Error("stale"), { status: 412 });
    };
    await mount(<AccountNotificationsPage />, "vi");
    await until(() => expect(text()).toContain("mọi workspace của bạn"));
    await act(async () => cell("Tóm tắt hằng ngày: Email")?.click());
    await clickButton("Lưu tùy chọn");
    await until(() =>
      expect(text()).toContain("Tùy chọn của bạn đã đổi trên thiết bị khác."),
    );
    await until(() => expect(reads412).toBeGreaterThan(1));
  });

  it("announces any other failed save as a plain failure", async () => {
    runtime.get = reads(table);
    runtime.patch = () => {
      throw Object.assign(new Error("down"), { status: 500 });
    };
    await mount(<AccountNotificationsPage />, "vi");
    await until(() => expect(text()).toContain("mọi workspace của bạn"));
    await act(async () => cell("Tóm tắt hằng ngày: Email")?.click());
    await clickButton("Lưu tùy chọn");
    await until(() =>
      expect(text()).toContain("Không thể lưu tùy chọn thông báo của bạn."),
    );
  });

  it("explains a failed load and retries", async () => {
    runtime.get = reads({ ...table, [url]: new Error("boom") });
    await mount(<AccountNotificationsPage />, "vi");
    await until(() =>
      expect(text()).toContain("Không thể tải tùy chọn thông báo của bạn."),
    );
    runtime.get = reads(table);
    await clickButton("Thử lại");
    await until(() => expect(text()).toContain("mọi workspace của bạn"));
  });
});

describe("AccountWorkspacesPage container", () => {
  /** The producer's shape: a bare array, a capitalised role, nullable counts. */
  const list = [
    {
      id: "w-1",
      name: "Minh An Group",
      slug: "minh-an",
      role: "Admin",
      memberCount: 86,
      departmentCount: 5,
      isDefault: true,
      canLeave: true,
    },
    {
      id: "w-2",
      name: "Minh An Đà Nẵng",
      slug: "da-nang",
      role: "Member",
      memberCount: 18,
      departmentCount: null,
      isDefault: false,
      canLeave: true,
    },
    {
      id: "w-3",
      name: "Tân Lộc Logistics",
      slug: "tan-loc",
      role: "Guest",
      memberCount: null,
      departmentCount: null,
      isDefault: false,
      canLeave: true,
    },
  ];

  it("lists the workspaces in Vietnamese from the producer's shape and makes another one the default", async () => {
    const put = vi.fn(() => null);
    runtime.get = reads({ "/account/workspaces": list });
    runtime.put = put;
    await mount(<AccountWorkspacesPage />, "vi");
    await until(() => expect(text()).toContain("Mặc định khi mở ứng dụng"));
    expect(text()).toContain("Quản trị workspace · 86 người · 5 không gian");
    expect(text()).toContain("Thành viên · 18 người");
    // A guest sees no counts; nothing is invented for unread notifications.
    expect(text()).toContain("Khách");
    expect(text()).not.toContain("chưa đọc");
    await clickButton("Đặt làm mặc định");
    await until(() =>
      expect(text()).toContain("Minh An Đà Nẵng sẽ là nơi mở mặc định."),
    );
    expect(put).toHaveBeenCalledWith("/account/default-workspace", {
      workspaceId: "w-2",
    });
  });

  it("explains a refused default in readable words", async () => {
    runtime.get = reads({ "/account/workspaces": list });
    runtime.put = () => {
      throw Object.assign(new Error("gone"), { status: 404 });
    };
    await mount(<AccountWorkspacesPage />, "en");
    await until(() => expect(text()).toContain("Opens by default"));
    await clickButton("Make default");
    await until(() => expect(text()).toContain("We couldn't do that."));
  });

  async function confirmLeave(name: string) {
    const trigger = host?.querySelector<HTMLButtonElement>(
      `button[aria-label="Leave the workspace ${name}…"]`,
    );
    if (!trigger) throw new Error(`No leave button for ${name}`);
    await act(async () => trigger.click());
    const confirm = Array.from(
      document.querySelectorAll<HTMLButtonElement>(
        '[role="alertdialog"] button',
      ),
    ).find((button) => button.textContent === "Leave workspace");
    if (!confirm) throw new Error("No confirm button");
    await act(async () => confirm.click());
  }

  it("leaves another workspace, says so and reads the list again", async () => {
    let current = list;
    const del = vi.fn(() => {
      current = list.filter((entry) => entry.id !== "w-3");
      return null;
    });
    runtime.get = (url) =>
      url === "/account/workspaces" ? current : undefined;
    runtime.del = del;
    await mount(<AccountWorkspacesPage />, "en");
    await until(() => expect(text()).toContain("Tân Lộc Logistics"));
    await confirmLeave("Tân Lộc Logistics");
    await until(() => expect(text()).toContain("You left Tân Lộc Logistics."));
    expect(del).toHaveBeenCalledWith("/account/workspaces/w-3");
    await until(() => expect(text()).not.toMatch(/Leave the workspace Tân/));
    expect(runtime.navigate).not.toHaveBeenCalled();
  });

  it("leaves the workspace the page is shown in by going to the default one that remains", async () => {
    let current = list;
    runtime.get = (url) =>
      url === "/account/workspaces" ? current : undefined;
    runtime.del = () => {
      current = list
        .filter((entry) => entry.id !== "w-1")
        .map((entry) => ({ ...entry, isDefault: entry.id === "w-2" }));
      return null;
    };
    await mount(<AccountWorkspacesPage />, "en");
    await until(() => expect(text()).toContain("Minh An Group"));
    await confirmLeave("Minh An Group");
    await until(() =>
      expect(runtime.navigate).toHaveBeenCalledWith({ to: "/workspaces/w-2" }),
    );
  });

  it("goes to onboarding when no workspace remains", async () => {
    const only = [{ ...list[0]! }];
    let current = only;
    runtime.get = (url) =>
      url === "/account/workspaces" ? current : undefined;
    runtime.del = () => {
      current = [];
      return null;
    };
    await mount(<AccountWorkspacesPage />, "en");
    await until(() => expect(text()).toContain("Minh An Group"));
    await confirmLeave("Minh An Group");
    await until(() =>
      expect(runtime.navigate).toHaveBeenCalledWith({ to: "/onboarding" }),
    );
  });

  it("says why the last owner cannot leave when the producer still refuses", async () => {
    runtime.get = reads({ "/account/workspaces": list });
    runtime.del = () => {
      throw Object.assign(new Error("last"), {
        status: 409,
        code: "workspaces.member.last-owner-cannot-leave",
      });
    };
    await mount(<AccountWorkspacesPage />, "en");
    await until(() => expect(text()).toContain("Tân Lộc Logistics"));
    await confirmLeave("Tân Lộc Logistics");
    await until(() =>
      expect(text()).toContain("You are the only owner of this workspace."),
    );
    expect(runtime.navigate).not.toHaveBeenCalled();
  });
});

describe("AccountWorkspacesPage leave states", () => {
  const owned = [
    {
      id: "w-1",
      name: "Minh An Group",
      slug: "minh-an",
      role: "Owner",
      memberCount: 86,
      departmentCount: 5,
      isDefault: true,
      canLeave: false,
    },
    {
      id: "w-2",
      name: "Minh An Đà Nẵng",
      slug: "da-nang",
      role: "Member",
      memberCount: 18,
      departmentCount: null,
      isDefault: false,
      canLeave: true,
    },
  ];

  it("leads the sole owner to the workspace settings to hand the workspace over, and no other row", async () => {
    runtime.get = reads({ "/account/workspaces": owned });
    await mount(<AccountWorkspacesPage />, "en");
    await until(() => expect(text()).toContain("Minh An Group"));
    const links = Array.from(
      host?.querySelectorAll<HTMLAnchorElement>(
        'a[aria-label^="Transfer the ownership of"]',
      ) ?? [],
    );
    expect(links).toHaveLength(1);
    expect(links[0]?.getAttribute("href")).toBe("/workspaces/w-1/settings");
    expect(text()).toContain("You are the only owner of Minh An Group.");
    await act(async () => links[0]?.click());
    expect(runtime.navigate).toHaveBeenCalledWith({
      to: "/workspaces/w-1/settings",
    });
  });

  it("shows a leave in progress: the buttons stay off until the producer answers", async () => {
    let finish: () => void = () => undefined;
    runtime.get = reads({ "/account/workspaces": owned });
    runtime.del = () =>
      new Promise<null>((resolve) => {
        finish = () => resolve(null);
      });
    await mount(<AccountWorkspacesPage />, "en");
    await until(() => expect(text()).toContain("Minh An Đà Nẵng"));
    const trigger = host?.querySelector<HTMLButtonElement>(
      'button[aria-label="Leave the workspace Minh An Đà Nẵng…"]',
    );
    await act(async () => trigger?.click());
    const confirm = Array.from(
      document.querySelectorAll<HTMLButtonElement>(
        '[role="alertdialog"] button',
      ),
    ).find((button) => button.textContent === "Leave workspace");
    await act(async () => confirm?.click());
    await until(() =>
      expect(
        host?.querySelector<HTMLButtonElement>(
          'button[aria-label="Leave the workspace Minh An Đà Nẵng…"]',
        )?.disabled,
      ).toBe(true),
    );
    await act(async () => finish());
  });

  it("says a failed leave in words and keeps the workspace listed", async () => {
    runtime.get = reads({ "/account/workspaces": owned });
    runtime.del = () => {
      throw Object.assign(new Error("offline"), { status: 0 });
    };
    await mount(<AccountWorkspacesPage />, "en");
    await until(() => expect(text()).toContain("Minh An Đà Nẵng"));
    const trigger = host?.querySelector<HTMLButtonElement>(
      'button[aria-label="Leave the workspace Minh An Đà Nẵng…"]',
    );
    await act(async () => trigger?.click());
    const confirm = Array.from(
      document.querySelectorAll<HTMLButtonElement>(
        '[role="alertdialog"] button',
      ),
    ).find((button) => button.textContent === "Leave workspace");
    await act(async () => confirm?.click());
    await until(() => expect(text()).toContain("We couldn't do that."));
    expect(text()).toContain("Minh An Đà Nẵng");
  });
});

describe("AccountOutsideWorkspacePage container", () => {
  it("lets a person with no workspace reach Recently deleted and restore one", async () => {
    const post = vi.fn(() => null);
    runtime.get = reads({
      "/account/workspaces": [],
      "/auth/me": { name: "Hà", email: "ha@example.com" },
      // The list reads under the Account in use (the scope of `mount`), which is the bootstrap's by default.
      "/auth/bootstrap": { accountId: "acc-test" },
      "/accounts/acc-test/workspaces/deleted": [
        {
          id: "w-9",
          name: "Minh An Group",
          deletedAt: new Date(Date.now() - 86_400_000).toISOString(),
          purgeAfter: new Date(Date.now() + 29 * 86_400_000).toISOString(),
          version: 7,
        },
      ],
    });
    runtime.post = post;
    await mount(<AccountOutsideWorkspacePage />, "en");
    await until(() => expect(text()).toContain("Recently deleted"));
    // The frame offers the one page that needs no workspace.
    expect(host?.querySelectorAll("nav[aria-label] a")).toHaveLength(1);
    expect(text()).toContain("Minh An Group");
    await clickButton("Restore");
    await until(() =>
      expect(post).toHaveBeenCalledWith("/workspaces/w-9/restore", {
        expectedVersion: 7,
      }),
    );
  });
});
