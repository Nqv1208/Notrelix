import { describe, expect, it, vi } from "vitest";
import { renderPureUi } from "@notrelix/testing";

import { spacePageOverviewScenario } from "../../../verification/workspace-space-page-fixtures";
import { shellNavigationFixture } from "../../../verification/workspace-shell-fixtures";
import { WorkspaceSpaceSurface } from "../workspace-space-surface";

// jsdom has no layout, so these assert the phone-safe classes on the containers that
// used to force #workspace-main wider than the 390 px screen.
describe("space page at phone width", () => {
  const scenario = spacePageOverviewScenario();
  const props = {
    ...scenario,
    navigation: shellNavigationFixture(() => undefined),
    onCreateChild: vi.fn(),
    onCreateBoard: vi.fn(),
    onCreateDoc: vi.fn(),
    onMoveSpace: vi.fn(),
    onUnarchive: vi.fn(),
    onSave: vi.fn(),
    onArchive: vi.fn(),
    onDelete: null,
    onAddMembers: vi.fn(),
    onExpandTeam: vi.fn(),
    onChangeMemberRole: vi.fn(),
    onRemoveMember: vi.fn(),
    onRetry: vi.fn(),
    onRetryContent: vi.fn(),
    onRetryMembers: vi.fn(),
  };

  it("lets the title block shrink and wrap so a long space name cannot widen the shell", () => {
    renderPureUi(<WorkspaceSpaceSurface {...props} />);
    const crumb = document.querySelector('[data-f="crumbt"]');
    const title = document.querySelector('[data-f="h1"]');
    expect(crumb).not.toBeNull();
    expect(title).not.toBeNull();
    expect(crumb!.className).toContain("max-md:min-w-0");
    expect(crumb!.className).toContain("max-md:flex-1");
    expect(title!.className).toContain("max-md:break-words");
  });

  it("keeps the access definition list inside a phone-width column", () => {
    renderPureUi(<WorkspaceSpaceSurface {...props} />);
    const access = document.querySelector('[data-f="accdl"]');
    expect(access).not.toBeNull();
    expect(access!.className).toContain(
      "max-md:grid-cols-[96px_minmax(0,1fr)]",
    );
    for (const value of Array.from(access!.querySelectorAll('[data-f="dd"]'))) {
      expect(value.className).toContain("max-md:break-words");
    }
  });
});
