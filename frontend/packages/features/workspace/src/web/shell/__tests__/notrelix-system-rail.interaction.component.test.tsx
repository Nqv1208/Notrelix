import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen, within } from "@notrelix/testing";

import {
  systemRailCopyFixture,
  systemRailDrawerScenario,
  systemRailEdgeDataScenario,
  systemRailHiddenScenario,
  systemRailOverlayScenario,
  systemRailPinnedScenario,
  type SystemRailScenario,
} from "../../../verification/workspace-system-rail-fixtures";
import type { NotrelixSystemRailCopy } from "../notrelix-system-rail.copy";
import {
  NotrelixSystemRailSurface,
  type NotrelixSystemRailSurfaceProps,
  type SystemRailWorkspace,
} from "../notrelix-system-rail-surface";

const LOCALES = ["vi", "en"] as const;

function renderRail(
  scenario: SystemRailScenario,
  overrides: Partial<NotrelixSystemRailSurfaceProps> = {},
) {
  const props: NotrelixSystemRailSurfaceProps = {
    ...scenario,
    onSwitchWorkspace: vi.fn(),
    onCreateWorkspace: vi.fn(),
    onOpenAllInbox: vi.fn(),
    // No cross-workspace search producer: omitted by default, as in the app.
    onOpenAccount: vi.fn(),
    onTogglePinned: vi.fn(),
    onClose: vi.fn(),
    ...overrides,
  };
  const view = renderPureUi(<NotrelixSystemRailSurface {...props} />);
  return { props, view };
}

/** The accessible name the rail gives a workspace entry. */
function workspaceName(
  copy: NotrelixSystemRailCopy,
  workspace: SystemRailWorkspace,
): string {
  const guest = workspace.isGuest ? ` ${copy.guest}` : "";
  const unread =
    workspace.unread !== null && workspace.unread > 0
      ? `, ${copy.unread.replace("{{count}}", String(workspace.unread))}`
      : "";
  return `${workspace.name}${guest}${unread}`;
}

function rail(copy: NotrelixSystemRailCopy) {
  return screen.getByRole("navigation", { name: copy.label });
}

function badgeOf(element: HTMLElement): string | null {
  return (
    element.querySelector('[data-slot="system-rail-badge"]')?.textContent ??
    null
  );
}

describe("NotrelixSystemRailSurface", () => {
  it("FUI[workspace.system-rail:hidden] renders nothing focusable when hidden", () => {
    for (const locale of LOCALES) {
      const { view } = renderRail(systemRailHiddenScenario(locale));
      expect(screen.queryByRole("navigation")).toBeNull();
      expect(
        view.container.querySelectorAll("button, a[href], [tabindex]"),
      ).toHaveLength(0);
      view.unmount();
    }
  });

  it("FUI[workspace.system-rail:render] names the rail, marks the current workspace and labels guests", () => {
    for (const locale of LOCALES) {
      const copy = systemRailCopyFixture(locale);
      const scenario = systemRailOverlayScenario(locale);
      const { view } = renderRail(scenario);
      const nav = rail(copy);
      const [current, unread, guest] = scenario.workspaces;

      const currentButton = within(nav).getByRole("button", {
        name: workspaceName(copy, current!),
      });
      expect(currentButton.getAttribute("aria-current")).toBe("page");
      expect(within(currentButton).getByText(current!.shortName)).toBeTruthy();

      const unreadButton = within(nav).getByRole("button", {
        name: workspaceName(copy, unread!),
      });
      expect(unreadButton.getAttribute("aria-current")).toBeNull();
      expect(badgeOf(unreadButton)).toBe("2");

      // Guest membership is part of the accessible name: "(khách)" / "(guest)".
      const guestButton = within(nav).getByRole("button", {
        name: `${guest!.name} ${copy.guest}`,
      });
      // Unread unavailable (null) → no badge, never "0".
      expect(badgeOf(guestButton)).toBeNull();
      expect(badgeOf(currentButton)).toBeNull();

      // Dedicated rail roles: dark in every appearance, no borrowed `.dark` scope.
      expect(nav.classList.contains("bg-rail")).toBe(true);
      expect(nav.classList.contains("dark")).toBe(false);
      expect(within(nav).getByRole("img", { name: copy.logo })).toBeTruthy();
      expect(
        within(nav).getByRole("img", {
          name: copy.user.replace("{{name}}", "Nguyễn Thu Hà"),
        }),
      ).toBeTruthy();
      view.unmount();
    }
  });

  it("FUI[workspace.system-rail:edge-data] caps large counts and hides zero or unknown counts", () => {
    for (const locale of LOCALES) {
      const copy = systemRailCopyFixture(locale);
      const scenario = systemRailEdgeDataScenario(locale);
      const { view } = renderRail(scenario);
      const nav = rail(copy);
      const buttons = scenario.workspaces.map((workspace) =>
        within(nav).getByRole("button", {
          name: workspaceName(copy, workspace),
        }),
      );
      expect(buttons).toHaveLength(8);
      expect(buttons.map(badgeOf)).toEqual([
        null,
        "3",
        "99+",
        null,
        null,
        "7",
        null,
        "99",
      ]);
      const allInbox = within(nav).getByRole("button", {
        name: `${copy.allInbox.label}, ${copy.unread.replace("{{count}}", "120")}`,
      });
      expect(badgeOf(allInbox)).toBe("99+");
      // No signed-in user → no avatar.
      expect(within(nav).getAllByRole("img")).toHaveLength(1);
      view.unmount();
    }
  });

  it("FUI[workspace.system-rail:dismiss] closes the overlay on Escape and on the scrim", () => {
    for (const locale of LOCALES) {
      const copy = systemRailCopyFixture(locale);
      const { props, view } = renderRail(systemRailOverlayScenario(locale));
      fireEvent.keyDown(rail(copy), { key: "Escape" });
      expect(props.onClose).toHaveBeenCalledTimes(1);

      const scrim = view.container.querySelector(
        '[data-slot="system-rail-scrim"]',
      );
      expect(scrim).not.toBeNull();
      fireEvent.click(scrim!);
      expect(props.onClose).toHaveBeenCalledTimes(2);
      view.unmount();
    }
  });

  it("FUI[workspace.system-rail:focus-loss] closes the overlay when focus leaves it, not when it moves inside", () => {
    for (const locale of LOCALES) {
      const copy = systemRailCopyFixture(locale);
      const scenario = systemRailOverlayScenario(locale);
      const outside = document.createElement("button");
      document.body.append(outside);
      const { props, view } = renderRail(scenario);
      const nav = rail(copy);
      const [current, other] = scenario.workspaces;
      const currentButton = within(nav).getByRole("button", {
        name: workspaceName(copy, current!),
      });
      const otherButton = within(nav).getByRole("button", {
        name: workspaceName(copy, other!),
      });

      // Focus moving between rail entries keeps it open.
      fireEvent.blur(currentButton, { relatedTarget: otherButton });
      expect(props.onClose).not.toHaveBeenCalled();

      // Tabbing past the last entry closes the overlay.
      fireEvent.blur(otherButton, { relatedTarget: outside });
      expect(props.onClose).toHaveBeenCalledTimes(1);
      view.unmount();
      outside.remove();
    }

    // Pinned: focus leaving the rail is ordinary navigation.
    const copy = systemRailCopyFixture("vi");
    const pinned = renderRail(systemRailPinnedScenario("vi"));
    const first = within(rail(copy)).getAllByRole("button")[0]!;
    fireEvent.blur(first, { relatedTarget: document.body });
    expect(pinned.props.onClose).not.toHaveBeenCalled();
  });

  it("FUI[workspace.system-rail:pinned] stays in flow without a scrim and ignores Escape when pinned", () => {
    const copy = systemRailCopyFixture("vi");
    const { props, view } = renderRail(systemRailPinnedScenario("vi"));
    expect(
      view.container.querySelector('[data-slot="system-rail-scrim"]'),
    ).toBeNull();
    expect(rail(copy).getAttribute("data-presentation")).toBe("pinned");
    fireEvent.keyDown(rail(copy), { key: "Escape" });
    expect(props.onClose).not.toHaveBeenCalled();
  });

  it("FUI[workspace.system-rail:drawer] lists the workspaces as a column beside the panel in the mobile drawer", () => {
    for (const locale of LOCALES) {
      const copy = systemRailCopyFixture(locale);
      const scenario = systemRailDrawerScenario(locale);
      const outside = document.createElement("button");
      document.body.append(outside);
      outside.focus();
      const { props, view } = renderRail(scenario);
      const nav = rail(copy);
      expect(nav.getAttribute("data-presentation")).toBe("drawer");
      // The drawer owns focus and dismissal: no scrim, no focus move.
      expect(
        view.container.querySelector('[data-slot="system-rail-scrim"]'),
      ).toBeNull();
      expect(document.activeElement).toBe(outside);

      // Workspaces and Add only; account-level entries stay on desktop.
      expect(
        within(nav)
          .getAllByRole("button")
          .map(
            (button) => button.getAttribute("aria-label") ?? button.textContent,
          ),
      ).toEqual([
        ...scenario.workspaces.map((workspace) =>
          workspaceName(copy, workspace),
        ),
        copy.create.label,
      ]);

      fireEvent.click(
        within(nav).getByRole("button", {
          name: workspaceName(copy, scenario.workspaces[1]!),
        }),
      );
      expect(props.onSwitchWorkspace).toHaveBeenCalledWith(
        "ws-minh-an-da-nang",
      );
      fireEvent.click(
        within(nav).getByRole("button", { name: copy.create.label }),
      );
      expect(props.onCreateWorkspace).toHaveBeenCalledTimes(1);
      fireEvent.keyDown(nav, { key: "Escape" });
      fireEvent.blur(nav.querySelector("button")!, { relatedTarget: outside });
      expect(props.onClose).not.toHaveBeenCalled();
      view.unmount();
      outside.remove();
    }
  });

  it("FUI[workspace.system-rail:switch-workspace] switches to another workspace; the current one closes the overlay", () => {
    for (const locale of LOCALES) {
      const copy = systemRailCopyFixture(locale);
      const scenario = systemRailOverlayScenario(locale);
      const { props, view } = renderRail(scenario);
      const nav = rail(copy);
      fireEvent.click(
        within(nav).getByRole("button", {
          name: workspaceName(copy, scenario.workspaces[1]!),
        }),
      );
      expect(props.onSwitchWorkspace).toHaveBeenCalledWith(
        "ws-minh-an-da-nang",
      );
      // The current workspace closes the overlay instead of switching.
      fireEvent.click(
        within(nav).getByRole("button", {
          name: workspaceName(copy, scenario.workspaces[0]!),
        }),
      );
      expect(props.onSwitchWorkspace).toHaveBeenCalledTimes(1);
      expect(props.onClose).toHaveBeenCalledTimes(1);
      view.unmount();
    }

    // Pinned: the current workspace does nothing.
    const copy = systemRailCopyFixture("vi");
    const scenario = systemRailPinnedScenario("vi");
    const pinned = renderRail(scenario);
    fireEvent.click(
      within(rail(copy)).getByRole("button", {
        name: workspaceName(copy, scenario.workspaces[0]!),
      }),
    );
    expect(pinned.props.onSwitchWorkspace).not.toHaveBeenCalled();
    expect(pinned.props.onClose).not.toHaveBeenCalled();
  });

  it("FUI[workspace.system-rail:create] opens workspace creation from Add", () => {
    for (const locale of LOCALES) {
      const copy = systemRailCopyFixture(locale);
      const { props, view } = renderRail(systemRailOverlayScenario(locale));
      const add = within(rail(copy)).getByRole("button", {
        name: copy.create.label,
      });
      expect(add.getAttribute("title")).toBe(copy.create.title);
      fireEvent.click(add);
      expect(props.onCreateWorkspace).toHaveBeenCalledTimes(1);
      view.unmount();
    }
  });

  it("FUI[workspace.system-rail:all-inbox] keeps the all-workspace inbox inert with its reason in the tooltip and description until it is available", () => {
    for (const locale of LOCALES) {
      const copy = systemRailCopyFixture(locale);
      const { props, view } = renderRail(systemRailOverlayScenario(locale));
      const nav = rail(copy);
      const allInbox = within(nav).getByRole("button", {
        name: copy.allInbox.label,
      }) as HTMLButtonElement;
      // It looks active like the design, stays focusable and does nothing.
      expect(allInbox.disabled).toBe(false);
      expect(allInbox.getAttribute("aria-disabled")).toBe("true");
      expect(allInbox.getAttribute("title")).toContain(
        copy.allInbox.unavailable,
      );
      // Global search carries the same reason text, so find this one by id.
      const reasonId = allInbox.getAttribute("aria-describedby") ?? "";
      const reason = within(nav).getByText(copy.allInbox.unavailable, {
        selector: `#${CSS.escape(reasonId)}`,
      });
      expect(reason.id).toBe(reasonId);
      expect(reason.className).toContain("sr-only");
      fireEvent.click(allInbox);
      expect(props.onOpenAllInbox).not.toHaveBeenCalled();
      view.unmount();

      // Both account-level entries available: no reason is shown at all.
      const available = renderRail(systemRailEdgeDataScenario(locale), {
        onOpenGlobalSearch: vi.fn(),
      });
      const enabled = within(rail(copy)).getByRole("button", {
        name: new RegExp(`^${copy.allInbox.label}`),
      }) as HTMLButtonElement;
      expect(enabled.disabled).toBe(false);
      expect(enabled.getAttribute("aria-disabled")).toBeNull();
      expect(enabled.getAttribute("aria-describedby")).toBeNull();
      expect(screen.queryByText(copy.allInbox.unavailable)).toBeNull();
      fireEvent.click(enabled);
      expect(available.props.onOpenAllInbox).toHaveBeenCalledTimes(1);
      available.view.unmount();
    }
  });

  it("FUI[workspace.system-rail:search] keeps global search inert with its reason in the tooltip and description until a handler exists, then opens it", () => {
    for (const locale of LOCALES) {
      const copy = systemRailCopyFixture(locale);
      const { view } = renderRail(systemRailOverlayScenario(locale));
      const nav = rail(copy);
      const search = within(nav).getByRole("button", {
        name: copy.search.label,
      }) as HTMLButtonElement;
      expect(search.getAttribute("title")).toContain(copy.search.unavailable);
      expect(search.disabled).toBe(false);
      expect(search.getAttribute("aria-disabled")).toBe("true");
      fireEvent.click(search);
      const reason = within(nav).getByText(copy.search.unavailable, {
        selector: `#${CSS.escape(search.getAttribute("aria-describedby") ?? "")}`,
      });
      expect(reason).toBeTruthy();
      view.unmount();

      const onOpenGlobalSearch = vi.fn();
      const available = renderRail(systemRailEdgeDataScenario(locale), {
        onOpenGlobalSearch,
      });
      const enabled = within(rail(copy)).getByRole("button", {
        name: copy.search.label,
      }) as HTMLButtonElement;
      expect(enabled.disabled).toBe(false);
      expect(enabled.getAttribute("aria-disabled")).toBeNull();
      expect(enabled.getAttribute("aria-describedby")).toBeNull();
      fireEvent.click(enabled);
      expect(onOpenGlobalSearch).toHaveBeenCalledTimes(1);
      available.view.unmount();
    }
  });

  it("FUI[workspace.system-rail:account] opens account settings", () => {
    for (const locale of LOCALES) {
      const copy = systemRailCopyFixture(locale);
      const { props, view } = renderRail(systemRailOverlayScenario(locale));
      const settings = within(rail(copy)).getByRole("button", {
        name: copy.settings.label,
      });
      expect(settings.getAttribute("title")).toBe(copy.settings.title);
      fireEvent.keyDown(settings, { key: "Enter" });
      const menu = screen.getByRole("menu", { name: copy.settings.menu });
      // A member without an Account role sees only their own account.
      expect(within(menu).getAllByRole("menuitem")).toHaveLength(1);
      expect(within(menu).queryByText(copy.settings.admin)).toBeNull();
      fireEvent.click(
        within(menu).getByRole("menuitem", {
          name: new RegExp(copy.settings.account),
        }),
      );
      expect(props.onOpenAccount).toHaveBeenCalledTimes(1);
      view.unmount();
    }
  });

  it("FUI[workspace.system-rail:account-admin] lists Account administration for its Owners and Admins (UC-ACC-H01)", () => {
    for (const locale of LOCALES) {
      const copy = systemRailCopyFixture(locale);
      const onOpen = vi.fn();
      const { view } = renderRail(systemRailOverlayScenario(locale), {
        adminEntry: { accountName: "Minh An", onOpen },
      });
      fireEvent.keyDown(
        within(rail(copy)).getByRole("button", { name: copy.settings.label }),
        { key: "Enter" },
      );
      const menu = screen.getByRole("menu", { name: copy.settings.menu });
      expect(within(menu).getByText(copy.settings.admin)).toBeTruthy();
      const item = within(menu).getByRole("menuitem", {
        name: new RegExp(copy.settings.adminItem),
      });
      expect(item.textContent).toContain(
        copy.settings.adminNote.replace("{{account}}", "Minh An"),
      );
      fireEvent.click(item);
      expect(onOpen).toHaveBeenCalledTimes(1);
      view.unmount();
    }
  });

  it("FUI[workspace.system-rail:account-switcher] lists the person's Accounts, marks the one in use and switches to another", () => {
    for (const locale of LOCALES) {
      const copy = systemRailCopyFixture(locale);
      const onSwitch = vi.fn();
      const onOpenAll = vi.fn();
      const { view } = renderRail(systemRailOverlayScenario(locale), {
        accountSwitcher: {
          accounts: [
            {
              id: "a1",
              name: "Minh An",
              initials: "MA",
              tone: "blue",
              meta: "Owner",
              current: true,
            },
            {
              id: "a2",
              name: "Studio HP",
              initials: "HP",
              tone: "sage",
              meta: "Admin · Suspended",
              current: false,
            },
          ],
          onSwitch,
          onOpenAll,
        },
      });
      fireEvent.keyDown(
        within(rail(copy)).getByRole("button", { name: copy.settings.label }),
        { key: "Enter" },
      );
      const menu = screen.getByRole("menu", { name: copy.settings.menu });
      expect(within(menu).getByText(copy.settings.accounts)).toBeTruthy();
      const inUse = within(menu).getByRole("menuitem", {
        name: copy.settings.accountInUse.replace("{{name}}", "Minh An"),
      });
      expect(inUse.getAttribute("aria-current")).toBe("true");
      const other = within(menu).getByRole("menuitem", {
        name: /Studio HP/,
      });
      expect(other.getAttribute("aria-current")).toBeNull();
      expect(other.textContent).toContain("Admin · Suspended");
      fireEvent.click(other);
      expect(onSwitch).toHaveBeenCalledWith("a2");
      view.unmount();

      const again = renderRail(systemRailOverlayScenario(locale), {
        accountSwitcher: { accounts: [], onSwitch, onOpenAll },
      });
      fireEvent.keyDown(
        within(rail(copy)).getByRole("button", { name: copy.settings.label }),
        { key: "Enter" },
      );
      fireEvent.click(
        within(
          screen.getByRole("menu", { name: copy.settings.menu }),
        ).getByRole("menuitem", { name: copy.settings.accountsAll }),
      );
      expect(onOpenAll).toHaveBeenCalledTimes(1);
      again.view.unmount();
    }
  });

  it("FUI[workspace.system-rail:single-account] shows no account switcher without one", () => {
    for (const locale of LOCALES) {
      const copy = systemRailCopyFixture(locale);
      const { view } = renderRail(systemRailOverlayScenario(locale));
      fireEvent.keyDown(
        within(rail(copy)).getByRole("button", { name: copy.settings.label }),
        { key: "Enter" },
      );
      const menu = screen.getByRole("menu", { name: copy.settings.menu });
      expect(within(menu).queryByText(copy.settings.accounts)).toBeNull();
      view.unmount();
    }
  });

  it("FUI[workspace.system-rail:pin] toggles the pinned preference with a pressed state", () => {
    for (const locale of LOCALES) {
      const copy = systemRailCopyFixture(locale);
      const overlay = renderRail(systemRailOverlayScenario(locale));
      const unpinned = within(rail(copy)).getByRole("button", {
        name: copy.pin.label,
      });
      expect(unpinned.getAttribute("aria-pressed")).toBe("false");
      fireEvent.click(unpinned);
      expect(overlay.props.onTogglePinned).toHaveBeenCalledTimes(1);
      overlay.view.unmount();

      const pinned = renderRail(systemRailPinnedScenario(locale));
      const pressed = within(rail(copy)).getByRole("button", {
        name: copy.pin.label,
      });
      expect(pressed.getAttribute("aria-pressed")).toBe("true");
      fireEvent.click(pressed);
      expect(pinned.props.onTogglePinned).toHaveBeenCalledTimes(1);
      pinned.view.unmount();
    }
  });

  it("FUI[workspace.system-rail:pin-focus] keeps focus on the pin button when the overlay becomes pinned", () => {
    for (const locale of LOCALES) {
      const copy = systemRailCopyFixture(locale);
      const props: NotrelixSystemRailSurfaceProps = {
        ...systemRailOverlayScenario(locale),
        onSwitchWorkspace: vi.fn(),
        onCreateWorkspace: vi.fn(),
        onOpenAllInbox: vi.fn(),
        onOpenAccount: vi.fn(),
        onTogglePinned: vi.fn(),
        onClose: vi.fn(),
      };
      const view = renderPureUi(<NotrelixSystemRailSurface {...props} />);
      const pin = within(rail(copy)).getByRole("button", {
        name: copy.pin.label,
      });
      pin.focus();
      fireEvent.click(pin);
      view.rerender(
        <NotrelixSystemRailSurface {...props} presentation="pinned" />,
      );
      // Same element (no remount), still focused, now pressed.
      expect(
        within(rail(copy)).getByRole("button", { name: copy.pin.label }),
      ).toBe(pin);
      expect(document.activeElement).toBe(pin);
      expect(pin.getAttribute("aria-pressed")).toBe("true");
      view.unmount();
    }
  });

  it("FUI[workspace.system-rail:keyboard] moves focus into the overlay and keeps a top-to-bottom tab order", () => {
    for (const locale of LOCALES) {
      const copy = systemRailCopyFixture(locale);
      const scenario = systemRailOverlayScenario(locale);
      const { view } = renderRail(scenario);
      const nav = rail(copy);
      const current = within(nav).getByRole("button", {
        name: workspaceName(copy, scenario.workspaces[0]!),
      });
      expect(document.activeElement).toBe(current);
      // The rail scopes its own focus ring (the app ring is < 3:1 on it).
      expect(nav.className).toContain("[--focus-ring:var(--rail-focus-ring)]");

      const focusable = Array.from(
        nav.querySelectorAll<HTMLElement>("button:not([disabled]), a[href]"),
      );
      expect(
        focusable.map(
          (element) =>
            element.getAttribute("aria-label") ?? element.textContent?.trim(),
        ),
      ).toEqual([
        ...scenario.workspaces.map((workspace) =>
          workspaceName(copy, workspace),
        ),
        copy.create.label,
        // Inert entries stay focusable so their reason is reachable.
        copy.allInbox.label,
        copy.search.label,
        // The pin control sits in the free space above Settings.
        copy.pin.label,
        copy.settings.label,
      ]);
      for (const element of focusable) {
        expect(element.getAttribute("tabindex")).not.toBe("-1");
        element.focus();
        expect(document.activeElement).toBe(element);
      }
      view.unmount();
    }
  });
});
