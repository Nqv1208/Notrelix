import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen, within } from "@notrelix/testing";

import {
  COMMENTS,
  SHARE,
  TOC,
  docsCopy,
} from "../../verification/docs-ui-fixtures";
import type {
  DocCommentView,
  DocPageCallbacks,
  DocPublicLinkView,
} from "../doc-page-models";
import { DocShareDialogSurface } from "../doc-share-dialog-surface";
import { DocSidePanelSurface } from "../doc-page-surfaces";

const c = docsCopy.share.publicLink;

const READY: DocPublicLinkView = {
  status: "ready",
  allowed: true,
  links: [],
  createdUrl: null,
  busy: false,
  failed: null,
};

function open(
  publicLink: DocPublicLinkView | undefined,
  callbacks: DocPageCallbacks = {},
) {
  renderPureUi(
    <DocShareDialogSurface
      copy={docsCopy}
      pageTitle="Roadmap"
      share={{ ...SHARE, ...(publicLink ? { publicLink } : {}) }}
      callbacks={callbacks}
    />,
  );
  return screen.getByRole("dialog");
}

describe("the public link of the Share dialog (UC-DCT-A15)", () => {
  it("is not offered to a person who may not share the page", () => {
    const dialog = open(undefined);
    expect(within(dialog).queryByText(c.title)).toBeNull();
  });

  it("says it is loading while the links are read", () => {
    const first = open({ ...READY, status: "loading" });
    expect(within(first).getByRole("status").textContent).toBe(c.loading);
  });

  it("offers a retry when the links could not be read", () => {
    const onPublicLinkRetry = vi.fn();
    const dialog = open({ ...READY, status: "error" }, { onPublicLinkRetry });
    expect(within(dialog).getByRole("alert").textContent).toContain(c.error);
    fireEvent.click(within(dialog).getByRole("button", { name: c.retry }));
    expect(onPublicLinkRetry).toHaveBeenCalledTimes(1);
  });

  it("says public links are off, and offers no Create, while the workspace switch is off", () => {
    const dialog = open({ ...READY, allowed: false });
    expect(within(dialog).getByText(c.off)).toBeTruthy();
    expect(within(dialog).queryByRole("button", { name: c.create })).toBeNull();
  });

  it("FUI[docs.page.share:public-link] creates a link for the chosen number of days", () => {
    const onPublicLinkCreate = vi.fn();
    const dialog = open(READY, { onPublicLinkCreate });
    fireEvent.keyDown(within(dialog).getByLabelText(c.expiryLabel), {
      key: "Enter",
    });
    fireEvent.click(screen.getByRole("option", { name: c.days30 }));
    fireEvent.click(within(dialog).getByRole("button", { name: c.create }));
    expect(onPublicLinkCreate).toHaveBeenCalledWith(30);
  });

  it("shows the address of a link made a moment ago, with Copy, and tells it is shown once", () => {
    const onPublicLinkCopy = vi.fn().mockResolvedValue(undefined);
    const onPublicLinkDismiss = vi.fn();
    const dialog = open(
      { ...READY, createdUrl: "https://app.example/p/abc" },
      { onPublicLinkDismiss, onPublicLinkCopy },
    );
    expect(
      (within(dialog).getByLabelText(c.address) as HTMLInputElement).value,
    ).toBe("https://app.example/p/abc");
    expect(within(dialog).getByText(c.created)).toBeTruthy();
    expect(within(dialog).queryByRole("button", { name: c.create })).toBeNull();
    fireEvent.click(within(dialog).getByRole("button", { name: c.copy }));
    expect(onPublicLinkCopy).toHaveBeenCalledWith("https://app.example/p/abc");
    fireEvent.click(
      within(dialog).getByRole("button", { name: c.doneCreated }),
    );
    expect(onPublicLinkDismiss).toHaveBeenCalledTimes(1);
  });

  it("lists the open links without an address, and turns one off only after a confirmation", () => {
    const onPublicLinkRevoke = vi.fn();
    const dialog = open(
      {
        ...READY,
        links: [
          {
            id: "l1",
            createdAt: "2026-12-06T00:00:00Z",
            expiresAt: "2026-12-20T12:00:00Z",
          },
        ],
      },
      { onPublicLinkRevoke },
    );
    expect(within(dialog).queryByLabelText(c.address)).toBeNull();
    fireEvent.click(within(dialog).getByRole("button", { name: c.revoke }));
    expect(onPublicLinkRevoke).not.toHaveBeenCalled();
    expect(within(dialog).getByRole("alert").textContent).toBe(c.revokeAsk);
    fireEvent.click(
      within(dialog).getByRole("button", { name: c.revokeCancel }),
    );
    expect(onPublicLinkRevoke).not.toHaveBeenCalled();
    fireEvent.click(within(dialog).getByRole("button", { name: c.revoke }));
    fireEvent.click(
      within(dialog).getByRole("button", { name: c.revokeConfirm }),
    );
    expect(onPublicLinkRevoke).toHaveBeenCalledWith("l1");
  });

  it("rotates a link only after a confirmation, with the same button style as Turn off", () => {
    const onPublicLinkRotate = vi.fn();
    const dialog = open(
      {
        ...READY,
        links: [
          {
            id: "l1",
            createdAt: "2026-12-06T00:00:00Z",
            expiresAt: "2026-12-20T12:00:00Z",
          },
        ],
      },
      { onPublicLinkRotate, onPublicLinkRevoke: vi.fn() },
    );
    const rotate = within(dialog).getByRole("button", { name: c.rotate });
    expect(rotate.className).toBe(
      within(dialog).getByRole("button", { name: c.revoke }).className,
    );
    fireEvent.click(rotate);
    expect(onPublicLinkRotate).not.toHaveBeenCalled();
    expect(within(dialog).getByRole("alert").textContent).toBe(c.rotateAsk);
    fireEvent.click(
      within(dialog).getByRole("button", { name: c.revokeCancel }),
    );
    expect(onPublicLinkRotate).not.toHaveBeenCalled();
    fireEvent.click(within(dialog).getByRole("button", { name: c.rotate }));
    fireEvent.click(
      within(dialog).getByRole("button", { name: c.rotateConfirm }),
    );
    expect(onPublicLinkRotate).toHaveBeenCalledWith("l1");
  });

  it("offers no Rotate when the host cannot rotate, and says a rotation failed", () => {
    const dialog = open({
      ...READY,
      links: [{ id: "l1", createdAt: null, expiresAt: null }],
      failed: "rotate",
    });
    expect(within(dialog).queryByRole("button", { name: c.rotate })).toBeNull();
    expect(within(dialog).getByText(c.rotateFailed)).toBeTruthy();
  });

  it("keeps revoke available while the switch is off, and says a write failed", () => {
    const dialog = open({
      ...READY,
      allowed: false,
      links: [{ id: "l1", createdAt: null, expiresAt: null }],
      failed: "revoke",
    });
    expect(within(dialog).getByRole("button", { name: c.revoke })).toBeTruthy();
    expect(within(dialog).getByText(c.revokeFailed)).toBeTruthy();
  });

  it("is pending while a link is being made", () => {
    const dialog = open({ ...READY, busy: true });
    expect(
      (
        within(dialog).getByRole("button", {
          name: c.creating,
        }) as HTMLButtonElement
      ).disabled,
    ).toBe(true);
  });
});

describe("Delete on a comment (UC-COL-C02)", () => {
  const AUTHOR = COMMENTS[0]!.author;
  const comment = (extra: Partial<DocCommentView>): DocCommentView => ({
    id: "c1",
    author: AUTHOR,
    quote: null,
    body: "Someone else's comment",
    when: "today",
    ...extra,
  });

  function panel(comments: readonly DocCommentView[], callbacks = {}) {
    renderPureUi(
      <DocSidePanelSurface
        copy={docsCopy}
        tab="comments"
        tasks={[]}
        relatedDocs={[]}
        toc={TOC}
        comments={comments}
        canComment
        callbacks={callbacks}
      />,
    );
  }

  it("is not shown on someone else's comment to a person who may not moderate", () => {
    panel([comment({})]);
    expect(
      screen.queryByRole("button", { name: docsCopy.comments.delete }),
    ).toBeNull();
  });

  it("is shown to a moderator, asks for a confirmation, and deletes only after it", () => {
    const onCommentDelete = vi.fn();
    panel([comment({ canDelete: true })], { onCommentDelete });
    fireEvent.click(
      screen.getByRole("button", { name: docsCopy.comments.delete }),
    );
    expect(onCommentDelete).not.toHaveBeenCalled();
    expect(screen.getByText(docsCopy.comments.deleteConfirm)).toBeTruthy();
    fireEvent.click(
      screen.getByRole("button", { name: docsCopy.comments.delete }),
    );
    expect(onCommentDelete).toHaveBeenCalledWith("c1");
  });
});
