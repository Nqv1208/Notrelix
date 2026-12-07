import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { fireEvent, renderPureUi, screen, within } from "@notrelix/testing";

import { HEADER, docsCopy } from "../../verification/docs-ui-fixtures";
import { DocPageBarSurface, DocToolbarSurface } from "../doc-page-surfaces";

const realMatchMedia = window.matchMedia;

/** The phone breakpoint is `max-md` (767 px); `width` decides which side of it the test stands on. */
function viewportAt(phone: boolean) {
  window.matchMedia = ((query: string) => ({
    matches: query.includes("767px") ? phone : false,
    addEventListener: () => undefined,
    removeEventListener: () => undefined,
  })) as unknown as typeof window.matchMedia;
}

beforeEach(() => viewportAt(true));
afterEach(() => {
  window.matchMedia = realMatchMedia;
});

describe("the document chrome on a phone", () => {
  it("keeps the save state in the page bar, not in a second row", () => {
    renderPureUi(
      <DocPageBarSurface
        copy={docsCopy}
        header={HEADER}
        saveState="saved"
        callbacks={{ onOpenComments: () => undefined }}
      />,
    );
    const header = screen.getByRole("banner");
    expect(
      within(header).getByRole("status", { name: docsCopy.header.saved }),
    ).toBeTruthy();
    expect(screen.queryByText(docsCopy.header.saved)).toBeNull();
  });

  it("moves the menu bar and Print into the More sheet", () => {
    renderPureUi(
      <DocPageBarSurface
        copy={docsCopy}
        header={HEADER}
        saveState="saved"
        menus={<p>Menu entries</p>}
        callbacks={{ onPrint: () => undefined }}
      />,
    );
    fireEvent.click(screen.getByRole("button", { name: docsCopy.header.more }));
    const sheet = screen.getByRole("dialog", {
      name: docsCopy.header.moreSheet,
    });
    expect(within(sheet).getByText("Menu entries")).toBeTruthy();
    expect(
      within(sheet).getByRole("button", { name: docsCopy.toolbar.print }),
    ).toBeTruthy();
  });

  it("leaves no menu bar and no Print in the tool row", () => {
    renderPureUi(
      <DocToolbarSurface
        copy={docsCopy}
        fileMenuOpen={false}
        canFormat={false}
        callbacks={{ onPrint: () => undefined }}
      />,
    );
    expect(screen.queryByRole("menubar")).toBeNull();
    expect(
      screen.queryByRole("button", { name: docsCopy.toolbar.print }),
    ).toBeNull();
    expect(
      screen.getByRole("toolbar", { name: docsCopy.toolbar.label }),
    ).toBeTruthy();
  });
});

describe("the document chrome on a desktop", () => {
  it("keeps the menu bar and Print in the toolbar", () => {
    viewportAt(false);
    renderPureUi(
      <DocToolbarSurface
        copy={docsCopy}
        fileMenuOpen={false}
        canFormat={false}
        callbacks={{ onPrint: () => undefined }}
      />,
    );
    expect(screen.getByRole("menubar")).toBeTruthy();
    expect(
      screen.getByRole("button", { name: docsCopy.toolbar.print }),
    ).toBeTruthy();
  });

  it("keeps the save state as a row in the page bar", () => {
    viewportAt(false);
    renderPureUi(
      <DocPageBarSurface copy={docsCopy} header={HEADER} saveState="saved" />,
    );
    expect(screen.getByText(docsCopy.header.saved)).toBeTruthy();
  });
});
