import { describe, expect, it, vi } from "vitest";
import { fireEvent, renderPureUi, screen, within } from "@notrelix/testing";

import {
  BLOCKS,
  COMMENTS,
  HEADER,
  RELATED_DOCS,
  SHARE,
  TASKS,
  TOC,
  VERSIONS,
  docsCopy,
  docsPageScreenDefaultScenario,
  docsPageScreenConvertScenario,
  docsPageScreenEmptyScenario,
  docsPageScreenFileMenuScenario,
  docsPageScreenLoadingScenario,
  docsPageScreenMentionScenario,
  docsPageScreenNotFoundScenario,
  docsPageScreenPagePickerScenario,
  docsPageScreenReadOnlyScenario,
  docsPageScreenSaveErrorScenario,
  docsPageScreenShareScenario,
  docsPageScreenSlashScenario,
  docsPageScreenTrashScenario,
  docsPageScreenVersionsScenario,
} from "../../verification/docs-ui-fixtures";
import { DocReactionBar } from "../doc-reaction-bar";
import {
  DocArticleSurface,
  DocPageBarSurface,
  DocPageScreenSurface,
  DocShareDialogSurface,
  DocSidePanelSurface,
  DocToolbarSurface,
  DocVersionPanelSurface,
} from "../doc-page-surfaces";

const ARTICLE = {
  copy: docsCopy,
  title: HEADER.title,
  chips: docsPageScreenDefaultScenario().chips,
  why: docsPageScreenDefaultScenario().why,
  blocks: BLOCKS,
  overlay: { kind: "none" } as const,
  mentionTasks: [],
};

/** Opens the styled Select behind a label and picks one option by its text. */
function choose(trigger: HTMLElement, option: string | RegExp) {
  fireEvent.keyDown(trigger, { key: "Enter" });
  fireEvent.click(screen.getByRole("option", { name: option }));
}

describe("docs web pure surfaces", () => {
  it("FUI[docs.page.screen:render] renders the document bar, tools, sheet and side panel from fixture data", () => {
    const onPanelTab = vi.fn();
    renderPureUi(
      <DocPageScreenSurface
        {...docsPageScreenDefaultScenario()}
        callbacks={{ onPanelTab }}
      />,
    );

    expect(
      screen.getByRole("heading", {
        level: 1,
        name: docsCopy.titlePlaceholder,
      }),
    ).toHaveProperty("textContent", HEADER.title);
    expect(
      screen.getByRole("heading", { name: "Phạm vi áp dụng" }),
    ).toBeTruthy();
    expect(
      screen.getByRole("toolbar", { name: docsCopy.toolbar.label }),
    ).toBeTruthy();
    expect(
      screen.getByRole("table", { name: docsCopy.blocks.liveTable }),
    ).toBeTruthy();
    expect(
      screen.getByText("Công việc được nhắc", { selector: "h3" }),
    ).toBeTruthy();

    fireEvent.click(screen.getByRole("tab", { name: /Mục lục/ }));
    fireEvent.click(screen.getByRole("tab", { name: /Bình luận/ }));
    expect(onPanelTab).toHaveBeenNthCalledWith(1, "toc");
    expect(onPanelTab).toHaveBeenNthCalledWith(2, "comments");
  });

  it("FUI[docs.page.screen:panel] closes and reopens the side panel from its tab row and the document bar", () => {
    const onPanelOpenChange = vi.fn();
    const open = renderPureUi(
      <DocPageScreenSurface
        {...docsPageScreenDefaultScenario()}
        callbacks={{ onPanelOpenChange }}
      />,
    );
    const toggle = screen.getByRole("button", {
      name: docsCopy.header.hidePanel,
    });
    expect(toggle.getAttribute("aria-pressed")).toBe("true");
    fireEvent.click(
      within(screen.getByRole("complementary")).getByRole("button", {
        name: docsCopy.panel.close,
      }),
    );
    fireEvent.click(toggle);
    expect(onPanelOpenChange).toHaveBeenNthCalledWith(1, false);
    expect(onPanelOpenChange).toHaveBeenNthCalledWith(2, false);
    open.unmount();

    renderPureUi(
      <DocPageScreenSurface
        {...docsPageScreenDefaultScenario()}
        panelOpen={false}
        callbacks={{ onPanelOpenChange }}
      />,
    );
    expect(screen.queryByRole("complementary")).toBeNull();
    const reopen = screen.getByRole("button", {
      name: docsCopy.header.showPanel,
    });
    expect(reopen.getAttribute("aria-pressed")).toBe("false");
    fireEvent.click(reopen);
    expect(onPanelOpenChange).toHaveBeenLastCalledWith(true);
  });

  it("FUI[docs.page.screen:states] renders loading, not found, empty, read-only, save error and overlay states", () => {
    const loading = renderPureUi(
      <DocPageScreenSurface {...docsPageScreenLoadingScenario()} />,
    );
    expect(screen.getByRole("status", { name: docsCopy.loading })).toBeTruthy();
    loading.unmount();

    const missing = renderPureUi(
      <DocPageScreenSurface {...docsPageScreenNotFoundScenario()} />,
    );
    expect(screen.getByText(docsCopy.notFound)).toBeTruthy();
    expect(
      screen.getByRole("heading", { name: docsCopy.notFoundTitle }),
    ).toBeTruthy();
    // Nothing to leave to: no button.
    expect(screen.queryByRole("button", { name: docsCopy.notFoundBack })).toBe(
      null,
    );
    missing.unmount();

    const onLeavePage = vi.fn();
    const withWayBack = renderPureUi(
      <DocPageScreenSurface
        {...docsPageScreenNotFoundScenario()}
        callbacks={{ onLeavePage }}
      />,
    );
    fireEvent.click(
      screen.getByRole("button", { name: docsCopy.notFoundBack }),
    );
    expect(onLeavePage).toHaveBeenCalledTimes(1);
    withWayBack.unmount();

    const empty = renderPureUi(
      <DocPageScreenSurface {...docsPageScreenEmptyScenario()} />,
    );
    expect(screen.getByText(docsCopy.blocks.emptyDoc)).toBeTruthy();
    empty.unmount();

    const readOnly = renderPureUi(
      <DocPageScreenSurface {...docsPageScreenReadOnlyScenario()} />,
    );
    expect(
      screen
        .getByRole("heading", { level: 1, name: docsCopy.titlePlaceholder })
        .getAttribute("contenteditable"),
    ).toBe("false");
    expect(
      screen
        .getAllByRole("textbox")
        .every((box) => box.getAttribute("aria-readonly") === "true"),
    ).toBe(true);
    expect(screen.getByText(docsCopy.notice.readOnlyTitle)).toBeTruthy();
    readOnly.unmount();

    const failed = renderPureUi(
      <DocPageScreenSurface {...docsPageScreenSaveErrorScenario()} />,
    );
    expect(screen.getByRole("alert").textContent).toContain(
      docsCopy.header.retry,
    );
    failed.unmount();

    const menu = renderPureUi(
      <DocPageScreenSurface {...docsPageScreenFileMenuScenario()} />,
    );
    expect(
      screen.getByRole("menu", { name: docsCopy.fileMenu.label }),
    ).toBeTruthy();
    expect(
      screen.getByRole("menu", { name: docsCopy.fileMenu.downloadLabel }),
    ).toBeTruthy();
    menu.unmount();

    const slash = renderPureUi(
      <DocPageScreenSurface {...docsPageScreenSlashScenario()} />,
    );
    expect(
      screen.getByRole("listbox", { name: docsCopy.slash.label }),
    ).toBeTruthy();
    slash.unmount();

    const mention = renderPureUi(
      <DocPageScreenSurface {...docsPageScreenMentionScenario()} />,
    );
    expect(screen.getAllByRole("option")).toHaveLength(4);
    mention.unmount();

    renderPureUi(<DocPageScreenSurface {...docsPageScreenShareScenario()} />);
    expect(screen.getByRole("dialog")).toBeTruthy();

    // The page behind the dialog is not reachable.
    expect(
      screen.queryByRole("toolbar", { name: docsCopy.toolbar.label }),
    ).toBeNull();
  });

  it("FUI[docs.page.screen:versions] swaps the tools and side tabs for the version bar and version list", () => {
    renderPureUi(
      <DocPageScreenSurface {...docsPageScreenVersionsScenario()} />,
    );

    expect(
      screen
        .getAllByRole("status")
        .some((node) => node.textContent?.includes("phiên bản 5")),
    ).toBe(true);
    expect(screen.queryByRole("toolbar")).toBeNull();
    expect(
      screen.getByRole("heading", { name: docsCopy.versions.title }),
    ).toBeTruthy();
  });

  it("shows Follow, then Following once the viewer follows the page, and routes the toggle (UC-COL-B17)", () => {
    const onToggleFollow = vi.fn();
    const { rerender } = renderPureUi(
      <DocPageBarSurface
        copy={docsCopy}
        header={HEADER}
        saveState="saved"
        callbacks={{ following: false, onToggleFollow }}
      />,
    );
    const follow = screen.getByRole("button", { name: docsCopy.header.follow });
    expect(follow.getAttribute("aria-pressed")).toBe("false");
    fireEvent.click(follow);
    expect(onToggleFollow).toHaveBeenCalledTimes(1);

    rerender(
      <DocPageBarSurface
        copy={docsCopy}
        header={HEADER}
        saveState="saved"
        callbacks={{ following: true, onToggleFollow }}
      />,
    );
    expect(
      screen
        .getByRole("button", { name: docsCopy.header.following })
        .getAttribute("aria-pressed"),
    ).toBe("true");
  });

  it("shows a star that pins and unpins the page, waits while saving, and hides without pins", () => {
    const onTogglePin = vi.fn();
    const { rerender } = renderPureUi(
      <DocPageBarSurface
        copy={docsCopy}
        header={HEADER}
        saveState="saved"
        callbacks={{ pinned: false, onTogglePin }}
      />,
    );
    const pin = screen.getByRole("button", { name: docsCopy.header.pin });
    expect(pin.getAttribute("aria-pressed")).toBe("false");
    expect(pin.getAttribute("title")).toBe(docsCopy.header.pin);
    fireEvent.click(pin);
    expect(onTogglePin).toHaveBeenCalledTimes(1);

    rerender(
      <DocPageBarSurface
        copy={docsCopy}
        header={HEADER}
        saveState="saved"
        callbacks={{ pinned: true, onTogglePin }}
      />,
    );
    expect(
      screen
        .getByRole("button", { name: docsCopy.header.unpin })
        .getAttribute("aria-pressed"),
    ).toBe("true");

    rerender(
      <DocPageBarSurface
        copy={docsCopy}
        header={HEADER}
        saveState="saved"
        callbacks={{ pinned: true, pinPending: true, onTogglePin }}
      />,
    );
    const waiting = screen.getByRole("button", { name: docsCopy.header.unpin });
    expect(waiting.getAttribute("aria-disabled")).toBe("true");
    fireEvent.click(waiting);
    expect(onTogglePin).toHaveBeenCalledTimes(1);

    rerender(
      <DocPageBarSurface copy={docsCopy} header={HEADER} saveState="saved" />,
    );
    expect(
      screen.queryByRole("button", { name: docsCopy.header.pin }),
    ).toBeNull();
    expect(
      screen.queryByRole("button", { name: docsCopy.header.unpin }),
    ).toBeNull();
  });

  it("hides the follow toggle when the host cannot follow", () => {
    renderPureUi(
      <DocPageBarSurface copy={docsCopy} header={HEADER} saveState="saved" />,
    );
    expect(
      screen.queryByRole("button", { name: docsCopy.header.follow }),
    ).toBeNull();
  });

  it("shows a comment's reaction chips, toggles the viewer's own and picks from the palette (UC-COL-A11)", () => {
    const onToggle = vi.fn();
    renderPureUi(
      <DocReactionBar
        copy={docsCopy}
        reactions={[
          { emoji: "🎉", count: 2, mine: true, names: ["An", "Bình"] },
          { emoji: "👀", count: 1, mine: false, names: ["Bình"] },
        ]}
        onToggle={onToggle}
      />,
    );
    const mine = screen.getByRole("button", {
      name: "🎉 2, " + docsCopy.comments.reactionMine.split(", ")[1],
    });
    expect(mine.getAttribute("aria-pressed")).toBe("true");
    expect(mine.getAttribute("title")).toBe("An, Bình");
    fireEvent.click(mine);
    expect(onToggle).toHaveBeenLastCalledWith("🎉", false);
    fireEvent.click(screen.getByRole("button", { name: "👀 1" }));
    expect(onToggle).toHaveBeenLastCalledWith("👀", true);
    expect(
      screen.getByRole("button", { name: docsCopy.comments.addReaction }),
    ).toBeTruthy();
  });

  it("keeps a reader's chips inert and offers no palette", () => {
    renderPureUi(
      <DocReactionBar
        copy={docsCopy}
        reactions={[{ emoji: "👍", count: 1, mine: false, names: ["An"] }]}
      />,
    );
    expect(
      screen
        .getByRole("button", { name: "👍 1" })
        .getAttribute("aria-disabled"),
    ).toBe("true");
    expect(
      screen.queryByRole("button", { name: docsCopy.comments.addReaction }),
    ).toBeNull();
  });

  it("FUI[docs.page.bar:actions] routes retry and share through callbacks and states the unavailable actions", () => {
    const onSaveRetry = vi.fn();
    const onOpenShare = vi.fn();
    renderPureUi(
      <DocPageBarSurface
        copy={docsCopy}
        header={HEADER}
        saveState="error"
        canShare
        callbacks={{ onSaveRetry, onOpenShare }}
      />,
    );

    fireEvent.click(
      screen.getByRole("button", { name: docsCopy.header.retry }),
    );
    fireEvent.click(
      screen.getByRole("button", { name: docsCopy.header.share }),
    );
    expect(onSaveRetry).toHaveBeenCalledTimes(1);
    expect(onOpenShare).toHaveBeenCalledTimes(1);
    expect(
      screen
        .getByRole("button", { name: docsCopy.header.approve })
        .getAttribute("aria-disabled"),
    ).toBe("true");
  });

  it("FUI[docs.page.toolbar:offline] turns copy, move and trash off with the connection reason while offline", () => {
    renderPureUi(
      <DocPageScreenSurface
        {...docsPageScreenFileMenuScenario()}
        callbacks={{ offline: true }}
      />,
    );
    for (const name of [
      docsCopy.fileMenu.duplicate,
      docsCopy.fileMenu.move,
      docsCopy.fileMenu.trash,
      docsCopy.fileMenu.importPage,
    ]) {
      const item = screen.getByRole("menuitem", { name });
      expect(item.getAttribute("aria-disabled")).toBe("true");
      expect(item.getAttribute("title")).toBe(docsCopy.fileMenu.offline);
    }
  });

  it("FUI[docs.page.article:offline] turns Convert to task off with the connection reason while offline", () => {
    renderPureUi(
      <DocArticleSurface {...ARTICLE} callbacks={{ offline: true }} />,
    );
    const buttons = screen.getAllByRole("button", {
      name: /Chuyển .* thành việc|Chuyển thành việc/,
    });
    expect(buttons.length).toBeGreaterThan(0);
    for (const button of buttons) {
      expect(button.getAttribute("aria-disabled")).toBe("true");
      expect(button.getAttribute("title")).toBe(docsCopy.blocks.convertOffline);
    }
  });

  it("FUI[docs.page.article:rest-failed] offers a retry for the rest of a large page and keeps the blocks shown", () => {
    const onRetryBlocks = vi.fn();
    renderPureUi(
      <DocArticleSurface {...ARTICLE} callbacks={{ onRetryBlocks }} />,
    );
    expect(screen.getByRole("status").textContent).toContain(
      docsCopy.blocks.restFailed,
    );
    fireEvent.click(
      screen.getByRole("button", { name: docsCopy.blocks.restRetry }),
    );
    expect(onRetryBlocks).toHaveBeenCalledTimes(1);
    expect(screen.getByText(HEADER.title)).toBeTruthy();
  });

  it("FUI[docs.page.bar:offline] says the changes are not saved yet while the connection is gone", () => {
    renderPureUi(
      <DocPageBarSurface copy={docsCopy} header={HEADER} saveState="offline" />,
    );

    expect(
      screen.getByRole("status").textContent?.includes(docsCopy.header.offline),
    ).toBe(true);
    expect(screen.queryByText(docsCopy.header.saved)).toBeNull();
  });

  it("FUI[docs.page.bar:host-action] shows a host action before Share, and nothing extra without one", () => {
    const withAction = renderPureUi(
      <DocPageBarSurface
        copy={docsCopy}
        header={HEADER}
        saveState="saved"
        canShare
        headerAction={<button type="button">Discuss</button>}
      />,
    );
    const discuss = screen.getByRole("button", { name: "Discuss" });
    const share = screen.getByRole("button", { name: docsCopy.header.share });
    expect(
      discuss.compareDocumentPosition(share) & Node.DOCUMENT_POSITION_FOLLOWING,
    ).toBeTruthy();
    withAction.unmount();

    renderPureUi(
      <DocPageBarSurface
        copy={docsCopy}
        header={HEADER}
        saveState="saved"
        canShare
      />,
    );
    expect(screen.queryByRole("button", { name: "Discuss" })).toBeNull();
  });

  it("FUI[docs.page.bar:add-subpage] adds a subpage from the header, waits while it is added, and is absent when the viewer cannot edit", () => {
    const onNewSubpage = vi.fn();
    const ready = renderPureUi(
      <DocPageBarSurface
        copy={docsCopy}
        header={HEADER}
        saveState="saved"
        callbacks={{ onNewSubpage }}
      />,
    );
    fireEvent.click(
      screen.getByRole("button", { name: docsCopy.header.addSubpage }),
    );
    expect(onNewSubpage).toHaveBeenCalledTimes(1);
    ready.unmount();

    const busy = renderPureUi(
      <DocPageBarSurface
        copy={docsCopy}
        header={HEADER}
        saveState="saved"
        callbacks={{ onNewSubpage, subpagePending: true }}
      />,
    );
    const waiting = screen.getByRole("button", {
      name: docsCopy.header.addingSubpage,
    });
    expect(waiting.getAttribute("aria-disabled")).toBe("true");
    fireEvent.click(waiting);
    expect(onNewSubpage).toHaveBeenCalledTimes(1);
    busy.unmount();

    renderPureUi(
      <DocPageBarSurface copy={docsCopy} header={HEADER} saveState="saved" />,
    );
    expect(
      screen.queryByRole("button", { name: docsCopy.header.addSubpage }),
    ).toBeNull();
  });

  it("FUI[docs.page.bar:saving] shows a spinner while saving and a check only once saved", () => {
    const saving = renderPureUi(
      <DocPageBarSurface copy={docsCopy} header={HEADER} saveState="saving" />,
    );
    const status = screen.getByRole("status");
    expect(status.textContent).toContain(docsCopy.header.saving);
    expect(status.querySelector("svg.lucide-check")).toBeNull();
    expect(status.querySelector("svg.lucide-loader-circle")).not.toBeNull();
    saving.unmount();
    renderPureUi(
      <DocPageBarSurface copy={docsCopy} header={HEADER} saveState="saved" />,
    );
    expect(
      screen.getByRole("status").querySelector("svg.lucide-check"),
    ).not.toBeNull();
  });

  it("FUI[docs.page.toolbar:menus] opens the File menu and routes its actions through callbacks", () => {
    const onOpenFileMenu = vi.fn();
    const onNewDoc = vi.fn();
    const onDownload = vi.fn();
    const onOpenVersions = vi.fn();
    const onToggleDownload = vi.fn();
    const closed = renderPureUi(
      <DocToolbarSurface
        copy={docsCopy}
        fileMenuOpen={false}
        callbacks={{ onOpenFileMenu }}
      />,
    );
    // The File button is a menu bar item now (role menuitem inside role menubar).
    fireEvent.click(
      screen.getByRole("menuitem", { name: docsCopy.menus.file }),
    );
    expect(onOpenFileMenu).toHaveBeenCalledTimes(1);
    closed.unmount();

    renderPureUi(
      <DocToolbarSurface
        copy={docsCopy}
        fileMenuOpen
        downloadOpen
        canShare
        callbacks={{ onNewDoc, onDownload, onOpenVersions, onToggleDownload }}
      />,
    );
    fireEvent.click(screen.getByRole("menuitem", { name: /Tài liệu mới/ }));
    fireEvent.click(
      screen.getByRole("menuitem", { name: /^Markdown \(\.md\)/ }),
    );
    fireEvent.click(
      screen.getByRole("menuitem", { name: /Lịch sử phiên bản/ }),
    );
    fireEvent.click(screen.getByRole("menuitem", { name: /Tải xuống/ }));
    expect(onNewDoc).toHaveBeenCalledTimes(1);
    expect(onDownload).toHaveBeenCalledWith("markdown");
    expect(onOpenVersions).toHaveBeenCalledTimes(1);
    expect(onToggleDownload).toHaveBeenCalledTimes(1);
    expect(
      screen
        .getByRole("menuitem", { name: /^HTML \(\.html\)/ })
        .getAttribute("aria-disabled"),
    ).not.toBe("true");
  });

  it("FUI[docs.page.article:editing] commits text on blur, toggles a checklist item and picks a block from the slash menu", () => {
    const onBlockCommit = vi.fn();
    const onTodoToggle = vi.fn();
    const onSlashSelect = vi.fn();
    const onBlockTrigger = vi.fn();
    const scenario = docsPageScreenSlashScenario();
    renderPureUi(
      <DocArticleSurface
        {...ARTICLE}
        blocks={scenario.blocks}
        overlay={scenario.overlay}
        callbacks={{
          onBlockCommit,
          onTodoToggle,
          onSlashSelect,
          onBlockTrigger,
        }}
      />,
    );

    const heading = screen.getByRole("heading", { name: "Phạm vi áp dụng" });
    heading.textContent = "Phạm vi mới";
    fireEvent.input(heading);
    fireEvent.blur(heading);
    expect(onBlockCommit).toHaveBeenCalledWith("b1", "Phạm vi mới");

    fireEvent.click(
      screen.getByRole("checkbox", {
        name: "Đánh dấu hoàn thành: Đào tạo nhóm Công nợ về đối chiếu tự động",
      }),
    );
    expect(onTodoToggle).toHaveBeenCalledWith("b10", true);

    const options = screen.getAllByRole("option");
    expect(options).toHaveLength(3);
    fireEvent.keyDown(window, { key: "ArrowDown" });
    fireEvent.keyDown(window, { key: "Enter" });
    expect(onSlashSelect).toHaveBeenCalledWith("b-slash", "todo");
  });

  it("FUI[docs.page.article:mention] lists matching tasks and routes the pick through the callback", () => {
    const onMentionSelect = vi.fn();
    const scenario = docsPageScreenMentionScenario();
    renderPureUi(
      <DocArticleSurface
        {...ARTICLE}
        blocks={scenario.blocks}
        overlay={scenario.overlay}
        mentionTasks={scenario.mentionTasks}
        callbacks={{ onMentionSelect }}
      />,
    );

    const list = screen.getByRole("listbox", { name: docsCopy.mention.label });
    fireEvent.click(within(list).getByText("ERP-144"));
    expect(onMentionSelect).toHaveBeenCalledWith("b-mention", "task-erp-144");
  });

  it("FUI[docs.page.side-panel:tabs] switches tabs, selects a heading and posts a comment on Enter", () => {
    const onPanelTab = vi.fn();
    const onTocSelect = vi.fn();
    const onCommentCreate = vi.fn();
    const links = renderPureUi(
      <DocSidePanelSurface
        copy={docsCopy}
        tab="links"
        tasks={TASKS}
        relatedDocs={RELATED_DOCS}
        toc={TOC}
        comments={COMMENTS}
        callbacks={{ onPanelTab }}
      />,
    );
    expect(screen.getByText("ERP-144")).toBeTruthy();
    expect(screen.getByText(docsCopy.panel.restrictedTask)).toBeTruthy();
    fireEvent.click(screen.getByRole("tab", { name: /Bình luận/ }));
    expect(onPanelTab).toHaveBeenCalledWith("comments");
    links.unmount();

    const toc = renderPureUi(
      <DocSidePanelSurface
        copy={docsCopy}
        tab="toc"
        tasks={TASKS}
        relatedDocs={[]}
        toc={TOC}
        comments={COMMENTS}
        callbacks={{ onTocSelect }}
      />,
    );
    fireEvent.click(screen.getByRole("link", { name: "Các bước xử lý" }));
    expect(onTocSelect).toHaveBeenCalledWith("b3");
    toc.unmount();

    renderPureUi(
      <DocSidePanelSurface
        copy={docsCopy}
        tab="comments"
        tasks={[]}
        relatedDocs={[]}
        toc={TOC}
        comments={COMMENTS}
        canComment
        callbacks={{ onCommentCreate }}
      />,
    );
    const reply = screen.getByRole("textbox", {
      name: docsCopy.comments.compose,
    });
    fireEvent.change(reply, { target: { value: "Đã rà lại" } });
    fireEvent.keyDown(reply, { key: "Enter" });
    expect(onCommentCreate).toHaveBeenCalledWith("Đã rà lại");
  });

  it("FUI[docs.page.versions:select] selects a version, filters named versions and closes the panel", () => {
    const onSelectVersion = vi.fn();
    const onCloseVersions = vi.fn();
    const onNamedOnlyChange = vi.fn();
    const view = renderPureUi(
      <DocVersionPanelSurface
        copy={docsCopy}
        versions={VERSIONS}
        selectedId="v3"
        callbacks={{ onSelectVersion, onCloseVersions }}
        onNamedOnlyChange={onNamedOnlyChange}
      />,
    );

    fireEvent.click(screen.getByRole("button", { name: /15:05/ }));
    expect(onSelectVersion).toHaveBeenCalledWith("v2");
    fireEvent.click(screen.getByRole("checkbox"));
    expect(onNamedOnlyChange).toHaveBeenCalledWith(true);
    fireEvent.click(
      screen.getByRole("button", { name: docsCopy.versions.closePanel }),
    );
    expect(onCloseVersions).toHaveBeenCalledTimes(1);
    view.unmount();

    renderPureUi(
      <DocVersionPanelSurface
        copy={docsCopy}
        versions={VERSIONS}
        selectedId="v3"
        namedOnly
      />,
    );
    expect(
      screen.getAllByRole("button", { name: /Bản trình Ban giám đốc/ }),
    ).toHaveLength(1);
  });

  it("FUI[docs.page.share:dialog] closes on Escape and Done, copies the link and keeps unavailable controls disabled", () => {
    const onCloseOverlay = vi.fn();
    const onCopyLink = vi.fn();
    renderPureUi(
      <DocShareDialogSurface
        copy={docsCopy}
        pageTitle={HEADER.title}
        share={SHARE}
        callbacks={{ onCloseOverlay }}
        onCopyLink={onCopyLink}
      />,
    );

    const dialog = screen.getByRole("dialog");
    expect(
      within(dialog).getByRole("heading", {
        name: `Chia sẻ ${HEADER.title}`,
      }),
    ).toBeTruthy();
    fireEvent.click(
      within(dialog).getByRole("button", { name: docsCopy.share.copyLink }),
    );
    expect(onCopyLink).toHaveBeenCalledTimes(1);
    expect(
      within(dialog)
        .getByRole("button", { name: docsCopy.share.invite })
        .getAttribute("aria-disabled"),
    ).toBe("true");
    fireEvent.click(
      within(dialog).getByRole("button", { name: docsCopy.share.done }),
    );
    fireEvent.keyDown(dialog, { key: "Escape" });
    expect(onCloseOverlay).toHaveBeenCalledTimes(2);
  });

  it("FUI[docs.page.screen:trash] lists trashed pages with Restore and a two-step Delete permanently", () => {
    const onRestorePage = vi.fn();
    const onDeletePage = vi.fn();
    const onCloseOverlay = vi.fn();
    renderPureUi(
      <DocPageScreenSurface
        {...docsPageScreenTrashScenario()}
        callbacks={{ onRestorePage, onDeletePage, onCloseOverlay }}
      />,
    );
    const dialog = screen.getByRole("dialog", { name: docsCopy.trash.title });
    fireEvent.click(
      within(dialog).getByRole("button", {
        name: "Khôi phục: Quy trình chi tạm ứng (bản cũ)",
      }),
    );
    expect(onRestorePage).toHaveBeenCalledWith("t1");

    fireEvent.click(
      within(dialog).getByRole("button", {
        name: "Xoá vĩnh viễn: Biên bản họp kiểm kê",
      }),
    );
    expect(onDeletePage).not.toHaveBeenCalled();
    fireEvent.click(
      within(dialog).getByRole("button", {
        name: docsCopy.trash.confirmDelete,
      }),
    );
    expect(onDeletePage).toHaveBeenCalledWith("t2");

    fireEvent.keyDown(dialog, { key: "Escape" });
    expect(onCloseOverlay).toHaveBeenCalled();
  });

  it("FUI[docs.page.screen:page-reference] filters the page picker and routes the chosen page", () => {
    const onPickPage = vi.fn();
    renderPureUi(
      <DocPageScreenSurface
        {...docsPageScreenPagePickerScenario()}
        callbacks={{ onPickPage }}
      />,
    );
    const dialog = screen.getByRole("dialog", { name: docsCopy.picker.title });
    fireEvent.change(within(dialog).getByRole("searchbox"), {
      target: { value: "cong no" },
    });
    expect(within(dialog).getAllByRole("option")).toHaveLength(1);
    fireEvent.click(
      within(dialog).getByRole("option", {
        name: /Quy trình đối chiếu công nợ/,
      }),
    );
    expect(onPickPage).toHaveBeenCalledWith("ref-1", "p2");
  });

  it("FUI[docs.page.screen:convert-task] needs a board and a group before it creates the task", () => {
    const onConvertConfirm = vi.fn();
    const onConvertBoard = vi.fn();
    renderPureUi(
      <DocPageScreenSurface
        {...docsPageScreenConvertScenario()}
        callbacks={{ onConvertConfirm, onConvertBoard }}
      />,
    );
    const dialog = screen.getByRole("dialog", { name: docsCopy.convert.title });
    const create = within(dialog).getByRole("button", {
      name: docsCopy.convert.confirm,
    });
    expect((create as HTMLButtonElement).disabled).toBe(true);
    choose(
      within(dialog).getByLabelText(docsCopy.convert.group),
      "Đào tạo và vận hành",
    );
    expect((create as HTMLButtonElement).disabled).toBe(false);
    fireEvent.click(create);
    expect(onConvertConfirm).toHaveBeenCalledWith("b1", {
      boardId: "board-1",
      groupId: "g2",
    });
    choose(
      within(dialog).getByLabelText(docsCopy.convert.board),
      "Kế toán hằng tháng",
    );
    expect(onConvertBoard).toHaveBeenCalledWith("board-2");
  });
});

describe("DocPageScreenSurface after the right to edit is lost", () => {
  it("says so, keeps the unsaved text copyable and offers a way out", () => {
    const copyText = vi.fn();
    const leave = vi.fn();
    renderPureUi(
      <DocPageScreenSurface
        {...docsPageScreenReadOnlyScenario()}
        accessLost={{ text: "my unsaved line", copied: false }}
        callbacks={{ onAccessLostCopy: copyText, onLeavePage: leave }}
      />,
    );
    const alert = screen.getByRole("alert");
    expect(alert.textContent).toContain(docsCopy.notice.lostTitle);
    expect(
      screen.getByLabelText(docsCopy.notice.unsavedLabel).textContent,
    ).toBe("my unsaved line");
    fireEvent.click(
      within(alert).getByRole("button", { name: docsCopy.notice.copyUnsaved }),
    );
    fireEvent.click(
      within(alert).getByRole("button", { name: docsCopy.notice.leave }),
    );
    expect(copyText).toHaveBeenCalledTimes(1);
    expect(leave).toHaveBeenCalledTimes(1);
  });
});
