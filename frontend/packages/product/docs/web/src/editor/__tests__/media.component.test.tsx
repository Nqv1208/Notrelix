import { afterEach, beforeAll, describe, expect, it, vi } from "vitest";
import {
  act,
  fireEvent,
  renderPureUi,
  screen,
  within,
} from "@notrelix/testing";
import {
  richText,
  type BlockDraft,
  type PageAttachment,
} from "@notrelix/docs-core";
import type { Editor } from "@tiptap/core";
import { AttachmentUploads, planBlockWrites } from "@notrelix/docs-state";
import { docsCopy } from "../../verification/docs-ui-fixtures";
import { DocEditorSurface } from "../doc-editor-surface";
import { EditorToolbar } from "../editor-toolbar";
import { docToDrafts } from "../block-mapping";
import { setBlockType } from "../editor-commands";
import { insertMediaFiles } from "../media-commands";
import type {
  DocMediaContent,
  DocMediaFiles,
  DocMediaHost,
} from "../media-host";
import { matchSlashItems } from "../slash-menu";
import { useDocRichEditor } from "../use-doc-rich-editor";
import { stubLayout } from "./headless-editor";

beforeAll(() => {
  stubLayout();
  URL.createObjectURL = vi.fn(() => "blob:local-preview");
  URL.revokeObjectURL = vi.fn();
});
afterEach(() => vi.clearAllMocks());

const STORED: PageAttachment = {
  id: "att-1",
  fileName: "anh.png",
  sizeBytes: 2048,
  contentType: "image/png",
  createdAt: "2026-10-26T00:00:00Z",
};
const REPORT: PageAttachment = {
  id: "att-2",
  fileName: "bao-cao.pdf",
  sizeBytes: 1536 * 1024,
  contentType: "application/pdf",
  createdAt: "2026-10-26T00:00:00Z",
};

const PARAGRAPH: BlockDraft = {
  id: "a",
  type: "paragraph",
  content: richText([{ text: "Mở đầu", marks: [] }]),
  properties: {},
};

function png(name = "anh.png") {
  return new File([new Uint8Array([0x89, 0x50, 0x4e, 0x47])], name, {
    type: "image/png",
  });
}

function setup(options: {
  drafts?: BlockDraft[];
  upload?: (file: File) => Promise<PageAttachment>;
  editable?: boolean;
  files?: DocMediaFiles;
  content?: (id: string | null) => DocMediaContent;
}) {
  let drafts: BlockDraft[] = [];
  const onRefused = vi.fn();
  const download = vi.fn(async () => undefined);
  const remove = vi.fn(async () => undefined);
  const retryContent = vi.fn();
  let holder: { completeUpload: (u: never, a: PageAttachment) => void } | null =
    null;
  const uploads = new AttachmentUploads({
    upload: (file) => (options.upload ?? (async () => STORED))(file),
    onUploaded: (upload, attachment) =>
      holder?.completeUpload(upload as never, attachment),
    createPreviewUrl: () => "blob:local-preview",
    revokePreviewUrl: () => undefined,
  });
  const media: DocMediaHost = {
    uploads,
    onRefused,
    download,
    remove,
    useFiles: () =>
      options.files ?? {
        files: new Map([STORED, REPORT].map((file) => [file.id, file])),
        loading: false,
      },
    useContent: (id) =>
      options.content?.(id) ?? {
        status: id === "broken" ? "error" : "ready",
        blob: id === "broken" ? null : new Blob(["x"], { type: "image/png" }),
        retry: retryContent,
      },
  };
  const context = {
    copy: docsCopy,
    readOnly: options.editable === false,
    resolveTask: (id: string) => ({ id, restricted: true as const }),
    viewOf: () => undefined,
    media,
  };
  let editorRef: ReturnType<typeof useDocRichEditor> | null = null;
  function Harness() {
    const rich = useDocRichEditor({
      pageId: "p",
      ready: true,
      initial: options.drafts ?? [PARAGRAPH],
      editable: options.editable ?? true,
      placeholder: "p",
      emptyPlaceholder: "e",
      label: "doc",
      context,
      onDrafts: (next) => {
        drafts = next;
      },
    });
    editorRef = rich;
    holder = rich as never;
    if (!rich.editor) return null;
    return (
      <>
        <EditorToolbar editor={rich.editor} copy={docsCopy} />
        <DocEditorSurface
          editor={rich.editor}
          copy={docsCopy}
          mentionTasks={[]}
        />
      </>
    );
  }
  renderPureUi(<Harness />);
  return {
    media,
    uploads,
    onRefused,
    download,
    remove,
    retryContent,
    drafts: () => drafts,
    editor: () => editorRef!.editor!,
  };
}

/** Runs the media extension's own paste handler on the editor. */
function pasteInto(editor: Editor, event: ClipboardEvent): boolean {
  const plugin = editor.view.state.plugins.find((candidate) =>
    String((candidate as unknown as { key: string }).key).startsWith(
      "docMediaPaste",
    ),
  );
  return Boolean(
    plugin?.props.handlePaste?.call(plugin, editor.view, event, null as never),
  );
}

/** Runs the media extension's own drop handler; `view` stands in for the editor view's pointer lookup. */
function dropInto(
  editor: Editor,
  files: File[],
  options: { moved?: boolean; editable?: boolean } = {},
): boolean {
  const plugin = editor.view.state.plugins.find((candidate) =>
    String((candidate as unknown as { key: string }).key).startsWith(
      "docMediaPaste",
    ),
  );
  const event = new Event("drop", { cancelable: true }) as unknown as DragEvent;
  Object.defineProperty(event, "dataTransfer", { value: { files } });
  const view =
    options.editable === false
      ? editor.view
      : ({
          editable: true,
          posAtCoords: () => ({ pos: 0, inside: -1 }),
        } as never);
  return Boolean(
    plugin?.props.handleDrop?.call(
      plugin,
      view,
      event,
      null as never,
      options.moved ?? false,
    ),
  );
}

const settle = () => act(async () => new Promise((r) => setTimeout(r, 0)));

/** The caption's own editor: TipTap leaves it on its DOM node. */
function captionEditor(textbox: HTMLElement): Editor {
  return (textbox as unknown as { editor: Editor }).editor;
}

describe("image block", () => {
  const IMAGE: BlockDraft = {
    id: "img",
    type: "image",
    content: richText(),
    properties: {
      attachmentId: "att-1",
      width: 400,
      alt: "Sơ đồ",
      caption: "Hình 1",
    },
  };

  it("shows the stored image through the content blob, never a stored address", async () => {
    setup({ drafts: [IMAGE] });
    const image = (await screen.findByRole("img", {
      name: "Sơ đồ",
    })) as HTMLImageElement;
    expect(image.getAttribute("src")).toBe("blob:local-preview");
    const caption = await screen.findByRole("textbox", {
      name: docsCopy.media.image.caption,
    });
    expect(caption.textContent).toBe("Hình 1");
  });

  it("saves a caption and an alternative text", async () => {
    const view = setup({ drafts: [IMAGE] });
    const caption = await screen.findByRole("textbox", {
      name: docsCopy.media.image.caption,
    });
    await act(async () => {
      captionEditor(caption).commands.setContent("Hình 2");
      fireEvent.blur(caption);
    });
    expect(view.drafts()[0]?.properties.caption).toBe("Hình 2");
    expect(view.drafts()[0]?.properties.captionRuns).toBeUndefined();

    await act(async () => {
      fireEvent.click(
        screen.getByRole("button", { name: docsCopy.media.image.altText }),
      );
    });
    const alt = screen
      .getAllByLabelText(docsCopy.media.image.altText)
      .find((node) => node.tagName === "INPUT")!;
    await act(async () => {
      fireEvent.change(alt, { target: { value: "Mô tả mới" } });
      fireEvent.blur(alt);
    });
    expect(view.drafts()[0]?.properties.alt).toBe("Mô tả mới");
    expect(JSON.stringify(view.drafts())).not.toMatch(/blob:|data:/);
  });

  it("edits the caption as runs with bold, italic, code and a link only", async () => {
    const view = setup({ drafts: [IMAGE] });
    const caption = await screen.findByRole("textbox", {
      name: docsCopy.media.image.caption,
    });
    const nested = captionEditor(caption);
    await act(async () => {
      nested.commands.focus();
      nested.commands.selectAll();
    });
    const tools = await screen.findByRole("toolbar", {
      name: docsCopy.media.image.captionTools,
    });
    expect(tools.querySelectorAll("button")).toHaveLength(4);
    await act(async () => {
      fireEvent.click(
        within(tools).getByRole("button", { name: docsCopy.toolbar.bold }),
      );
    });
    await act(async () => {
      fireEvent.blur(caption);
    });
    expect(view.drafts()[0]?.properties.caption).toBe("Hình 1");
    expect(view.drafts()[0]?.properties.captionRuns).toEqual([
      { text: "Hình 1", marks: [{ type: "bold" }] },
    ]);
    // Colour, underline and strike are not offered inside a caption.
    expect(nested.schema.marks.underline).toBeUndefined();
    expect(nested.schema.marks.strike).toBeUndefined();
    expect(nested.schema.marks.colorToken).toBeUndefined();
  });

  it("shows a stored marked caption read-only with its marks", async () => {
    setup({
      drafts: [
        {
          ...IMAGE,
          properties: {
            ...IMAGE.properties,
            caption: "Hình 1 xem",
            captionRuns: [
              { text: "Hình ", marks: [{ type: "bold" }] },
              {
                text: "1 xem",
                marks: [{ type: "link", href: "https://example.com/" }],
              },
            ],
          },
        },
      ],
      editable: false,
    });
    await screen.findByRole("img", { name: "Sơ đồ" });
    expect(screen.getByText("Hình").tagName).toBe("STRONG");
    expect(
      screen.getByRole("link", { name: "1 xem" }).getAttribute("href"),
    ).toBe("https://example.com/");
  });

  it("resizes with the keyboard inside the contract's 80 to 2000 range", async () => {
    const view = setup({ drafts: [IMAGE] });
    const handle = await screen.findByRole("slider", {
      name: docsCopy.media.image.resize,
    });
    expect(handle.getAttribute("aria-valuemin")).toBe("80");
    expect(handle.getAttribute("aria-valuemax")).toBe("2000");
    expect(handle.getAttribute("aria-valuenow")).toBe("400");
    await act(async () => {
      fireEvent.keyDown(handle, { key: "ArrowRight" });
    });
    expect(view.drafts()[0]?.properties.width).toBe(410);
    await act(async () => {
      fireEvent.keyDown(screen.getByRole("slider"), { key: "End" });
    });
    expect(view.drafts()[0]?.properties.width).toBe(2000);
    await act(async () => {
      fireEvent.keyDown(screen.getByRole("slider"), { key: "Home" });
    });
    expect(view.drafts()[0]?.properties.width).toBe(80);
  });

  it("offers no editing controls to a viewer", async () => {
    setup({ drafts: [IMAGE], editable: false });
    await screen.findByRole("img", { name: "Sơ đồ" });
    expect(screen.queryByRole("slider")).toBeNull();
    expect(screen.queryByLabelText(docsCopy.media.image.caption)).toBeNull();
    expect(screen.getByText("Hình 1")).toBeTruthy();
  });

  it("shows a loading skeleton while the image's bytes are read", async () => {
    setup({
      drafts: [IMAGE],
      content: () => ({ status: "loading", blob: null, retry: vi.fn() }),
    });
    expect(
      await screen.findByRole("status", { name: docsCopy.media.image.loading }),
    ).toBeTruthy();
    expect(document.querySelector("img")).toBeNull();
  });

  it("says so when an image has no attachment or cannot be read", async () => {
    const view = setup({
      drafts: [
        { ...IMAGE, id: "none", properties: {} },
        { ...IMAGE, id: "bad", properties: { attachmentId: "broken" } },
      ],
    });
    expect(
      await screen.findByText(docsCopy.media.image.unavailable),
    ).toBeTruthy();
    await act(async () => {
      fireEvent.click(
        screen.getByRole("button", { name: docsCopy.media.image.retry }),
      );
    });
    expect(view.retryContent).toHaveBeenCalled();
  });
});

describe("file block", () => {
  const FILE_BLOCK: BlockDraft = {
    id: "f",
    type: "file",
    content: richText(),
    properties: { attachmentId: "att-2" },
  };

  it("shows a loading skeleton while the page's files are read", async () => {
    setup({
      drafts: [FILE_BLOCK],
      files: { files: new Map(), loading: true },
    });
    expect(
      await screen.findByRole("status", { name: docsCopy.media.file.loading }),
    ).toBeTruthy();
    expect(screen.queryByText(docsCopy.media.file.unavailable)).toBeNull();
  });

  it("says the file list could not be read, with Retry, and not that the file is gone", async () => {
    const retry = vi.fn();
    setup({
      drafts: [FILE_BLOCK],
      files: { files: new Map(), loading: false, failed: true, retry },
    });
    const alert = await screen.findByRole("alert");
    expect(alert.textContent).toContain(docsCopy.media.file.listFailed);
    expect(screen.queryByText(docsCopy.media.file.unavailable)).toBeNull();
    await act(async () => {
      fireEvent.click(
        screen.getByRole("button", { name: docsCopy.media.file.retry }),
      );
    });
    expect(retry).toHaveBeenCalledTimes(1);
  });

  it("says a file that is no longer on the page is gone", async () => {
    setup({
      drafts: [FILE_BLOCK],
      files: { files: new Map(), loading: false },
    });
    expect(
      await screen.findByText(docsCopy.media.file.unavailable),
    ).toBeTruthy();
  });

  it("shows the file's name, size and type and downloads it", async () => {
    const view = setup({
      drafts: [
        {
          id: "f",
          type: "file",
          content: richText(),
          properties: { attachmentId: "att-2" },
        },
      ],
    });
    expect(await screen.findByText("bao-cao.pdf")).toBeTruthy();
    expect(screen.getByText(/1,5 MB · PDF/)).toBeTruthy();
    await act(async () => {
      fireEvent.click(
        screen.getByRole("button", { name: "Tải xuống bao-cao.pdf" }),
      );
    });
    expect(view.download).toHaveBeenCalledWith(REPORT);
  });

  it("offers Delete on a stored file to an editor, and only an editor", async () => {
    const FILE: BlockDraft = {
      id: "f",
      type: "file",
      content: richText(),
      properties: { attachmentId: "att-2" },
    };
    const editor = setup({ drafts: [FILE] });
    await screen.findByText("bao-cao.pdf");
    await act(async () => {
      fireEvent.click(
        screen.getByRole("button", { name: "Xoá bao-cao.pdf khỏi trang" }),
      );
    });
    // The row asks in place first; nothing is deleted until the member confirms.
    expect(screen.getByText("Xoá bao-cao.pdf khỏi trang?")).toBeTruthy();
    expect(editor.remove).not.toHaveBeenCalled();
    await act(async () => {
      fireEvent.click(screen.getByRole("button", { name: "Giữ lại" }));
    });
    expect(screen.queryByText("Xoá bao-cao.pdf khỏi trang?")).toBeNull();
    expect(editor.remove).not.toHaveBeenCalled();
    await act(async () => {
      fireEvent.click(
        screen.getByRole("button", { name: "Xoá bao-cao.pdf khỏi trang" }),
      );
    });
    await act(async () => {
      fireEvent.click(screen.getByRole("button", { name: "Xoá" }));
    });
    expect(editor.remove).toHaveBeenCalledWith(REPORT);
  });

  it("offers no Delete on a stored file to a viewer", async () => {
    setup({
      drafts: [
        {
          id: "f",
          type: "file",
          content: richText(),
          properties: { attachmentId: "att-2" },
        },
      ],
      editable: false,
    });
    await screen.findByText("bao-cao.pdf");
    expect(
      screen.queryByRole("button", { name: "Xoá bao-cao.pdf khỏi trang" }),
    ).toBeNull();
    expect(
      screen.getByRole("button", { name: "Tải xuống bao-cao.pdf" }),
    ).toBeTruthy();
  });
});

describe("uploading", () => {
  it("puts a placeholder in the page, then an image block that points at the attachment", async () => {
    let finish!: (file: PageAttachment) => void;
    const view = setup({
      upload: () =>
        new Promise<PageAttachment>((resolve) => (finish = resolve)),
    });
    await screen.findByText("Mở đầu");
    await act(async () => {
      insertMediaFiles(view.editor(), [png()]);
    });
    expect(
      await screen.findByRole("progressbar", { name: "Đang tải lên anh.png" }),
    ).toBeTruthy();
    // A placeholder is never a stored block, and no preview address is stored.
    expect(view.drafts().map((draft) => draft.type)).not.toContain("image");
    expect(JSON.stringify(view.drafts())).not.toMatch(/blob:|data:/);

    await act(async () => finish(STORED));
    await settle();
    expect(screen.queryByRole("progressbar")).toBeNull();
    const image = docToDrafts(view.editor().getJSON()).find(
      (draft) => draft.type === "image",
    );
    expect(image?.properties).toEqual({ attachmentId: "att-1" });
    expect(JSON.stringify(view.drafts())).not.toMatch(/blob:|data:/);
  });

  it("makes a file block of anything that is not an image", async () => {
    const view = setup({ upload: async () => REPORT });
    await screen.findByText("Mở đầu");
    await act(async () => {
      insertMediaFiles(view.editor(), [
        new File(["x"], "bao-cao.pdf", { type: "application/pdf" }),
      ]);
    });
    await settle();
    const file = view.drafts().find((draft) => draft.type === "file");
    expect(file?.properties).toEqual({ attachmentId: "att-2" });
  });

  it("keeps a failed upload with Retry and Remove, and Retry stores it", async () => {
    const upload = vi
      .fn<(file: File) => Promise<PageAttachment>>()
      .mockRejectedValueOnce({ kind: "network" })
      .mockResolvedValueOnce(STORED);
    const view = setup({ upload });
    await screen.findByText("Mở đầu");
    await act(async () => {
      insertMediaFiles(view.editor(), [png()]);
    });
    await settle();
    // A dropped connection is the "failed" reason; there is no separate offline state.
    expect((await screen.findByRole("alert")).textContent).toContain(
      docsCopy.media.upload.reasons.failed,
    );
    expect(view.drafts().some((draft) => draft.type === "image")).toBe(false);

    await act(async () => {
      fireEvent.click(
        screen.getByRole("button", { name: docsCopy.media.upload.retry }),
      );
    });
    await settle();
    expect(upload).toHaveBeenCalledTimes(2);
    expect(view.drafts().some((draft) => draft.type === "image")).toBe(true);
  });

  it("removes a failed upload without leaving a block", async () => {
    const view = setup({ upload: async () => Promise.reject({ status: 415 }) });
    await screen.findByText("Mở đầu");
    await act(async () => {
      insertMediaFiles(view.editor(), [png()]);
    });
    await settle();
    // A refused type cannot be retried: only Remove is offered.
    expect(
      screen.queryByRole("button", { name: docsCopy.media.upload.retry }),
    ).toBeNull();
    await act(async () => {
      fireEvent.click(
        screen.getByRole("button", { name: docsCopy.media.upload.remove }),
      );
    });
    expect(
      view
        .editor()
        .getJSON()
        .content?.map((n) => n.type)
        .filter((type) => type !== "paragraph"),
    ).toEqual([]);
    expect(view.uploads.snapshot()).toEqual([]);
  });

  it("refuses a blocked or oversized file before sending and starts nothing", async () => {
    const upload = vi.fn(async () => STORED);
    const view = setup({ upload });
    await screen.findByText("Mở đầu");
    await act(async () => {
      insertMediaFiles(view.editor(), [new File(["x"], "run.exe")]);
    });
    expect(view.onRefused).toHaveBeenCalledWith(
      expect.objectContaining({ name: "run.exe" }),
      "blockedType",
    );
    expect(upload).not.toHaveBeenCalled();
    expect(view.editor().getJSON().content).toHaveLength(1);
  });

  it("uploads an image pasted without text", async () => {
    const view = setup({ upload: () => new Promise(() => undefined) });
    await screen.findByText("Mở đầu");
    const event = new Event("paste", { cancelable: true }) as ClipboardEvent;
    Object.defineProperty(event, "clipboardData", {
      value: { files: [png("dan.png")], getData: () => "" },
    });
    const handled = pasteInto(view.editor(), event);
    expect(handled).toBe(true);
    expect(view.uploads.snapshot().map((u) => u.fileName)).toEqual(["dan.png"]);
  });

  it("keeps the normal paste when text comes with the file", async () => {
    const view = setup({ upload: () => new Promise(() => undefined) });
    await screen.findByText("Mở đầu");
    const event = new Event("paste", { cancelable: true }) as ClipboardEvent;
    Object.defineProperty(event, "clipboardData", {
      value: { files: [png()], getData: () => "dòng chữ" },
    });
    const handled = pasteInto(view.editor(), event);
    expect(handled).toBe(false);
    expect(view.uploads.snapshot()).toEqual([]);
  });

  it("uploads a file dropped on the page where it is dropped", async () => {
    const view = setup({ upload: () => new Promise(() => undefined) });
    await screen.findByText("Mở đầu");
    expect(dropInto(view.editor(), [png("tha.png")])).toBe(true);
    expect(view.uploads.snapshot().map((u) => u.fileName)).toEqual(["tha.png"]);
  });

  it("leaves a block dragged inside the page, and a drop with no file, to the editor", async () => {
    const view = setup({ upload: () => new Promise(() => undefined) });
    await screen.findByText("Mở đầu");
    expect(dropInto(view.editor(), [png()], { moved: true })).toBe(false);
    expect(dropInto(view.editor(), [])).toBe(false);
    expect(view.uploads.snapshot()).toEqual([]);
  });

  it("ignores a file dropped or pasted by a viewer", async () => {
    const view = setup({ editable: false });
    await screen.findByText("Mở đầu");
    expect(dropInto(view.editor(), [png()], { editable: false })).toBe(false);
    const event = new Event("paste", { cancelable: true }) as ClipboardEvent;
    Object.defineProperty(event, "clipboardData", {
      value: { files: [png()], getData: () => "" },
    });
    expect(pasteInto(view.editor(), event)).toBe(false);
    expect(insertMediaFiles(view.editor(), [png()])).toBe(0);
    expect(view.uploads.snapshot()).toEqual([]);
  });

  it("offers image and file in the slash menu and the toolbar", async () => {
    setup({});
    expect(matchSlashItems(docsCopy, "anh").map((item) => item.type)).toContain(
      "image",
    );
    expect(matchSlashItems(docsCopy, "tep").map((item) => item.type)).toContain(
      "file",
    );
    expect(
      await screen.findByRole("button", { name: docsCopy.toolbar.image }),
    ).toBeTruthy();
    expect(
      screen.getByRole("button", { name: docsCopy.toolbar.file }),
    ).toBeTruthy();
  });
});

describe("video block", () => {
  const VIDEO: BlockDraft = {
    id: "vid",
    type: "video",
    content: richText(),
    properties: { attachmentId: "att-3", caption: "Demo" },
  };
  const CLIP: PageAttachment = {
    id: "att-3",
    fileName: "demo.mp4",
    sizeBytes: 4096,
    contentType: "video/mp4",
    createdAt: "2026-12-01T00:00:00Z",
  };
  const clip = () =>
    new File([new Uint8Array([0, 0, 0, 0x18])], "demo.mp4", {
      type: "video/mp4",
    });

  it("plays the stored video through the content blob with controls, never a stored address", async () => {
    setup({ drafts: [VIDEO] });
    const caption = await screen.findByRole("textbox", {
      name: docsCopy.media.video.caption,
    });
    expect(caption.textContent).toBe("Demo");
    const video = document.querySelector("video") as HTMLVideoElement;
    expect(video.controls).toBe(true);
    expect(video.getAttribute("src")).toBe("blob:local-preview");
  });

  it("saves its caption and removes the block", async () => {
    const view = setup({ drafts: [VIDEO, PARAGRAPH] });
    const caption = await screen.findByRole("textbox", {
      name: docsCopy.media.video.caption,
    });
    await act(async () => {
      captionEditor(caption).commands.setContent("Bản demo");
      fireEvent.blur(caption);
    });
    expect(view.drafts()[0]?.properties.caption).toBe("Bản demo");
    expect(JSON.stringify(view.drafts())).not.toMatch(/blob:|data:/);
    await act(async () => {
      fireEvent.click(
        screen.getByRole("button", { name: docsCopy.media.video.remove }),
      );
    });
    expect(view.drafts().map((draft) => draft.type)).toEqual(["paragraph"]);
  });

  it("is read-only for a viewer: the caption shows as text and nothing edits", async () => {
    setup({ drafts: [VIDEO], editable: false });
    await screen.findByText("Demo");
    expect(document.querySelector("video")).not.toBeNull();
    expect(screen.queryByLabelText(docsCopy.media.video.caption)).toBeNull();
    expect(
      screen.queryByRole("button", { name: docsCopy.media.video.remove }),
    ).toBeNull();
  });

  it("draws its loading, unreadable (with Try again) and missing states", async () => {
    const view = setup({
      drafts: [
        { ...VIDEO, id: "none", properties: {} },
        { ...VIDEO, id: "bad", properties: { attachmentId: "broken" } },
      ],
    });
    expect(
      await screen.findByText(docsCopy.media.video.unavailable),
    ).toBeTruthy();
    await act(async () => {
      fireEvent.click(
        screen.getByRole("button", { name: docsCopy.media.video.retry }),
      );
    });
    expect(view.retryContent).toHaveBeenCalled();
  });

  it("shows a skeleton while the bytes are read", async () => {
    setup({
      drafts: [VIDEO],
      content: () => ({ status: "loading", blob: null, retry: vi.fn() }),
    });
    expect(
      await screen.findByRole("status", { name: docsCopy.media.video.loading }),
    ).toBeTruthy();
    expect(document.querySelector("video")).toBeNull();
  });

  it("turns an uploaded mp4 into a video block that points at the attachment", async () => {
    const view = setup({ upload: async () => CLIP });
    await screen.findByText("Mở đầu");
    await act(async () => {
      insertMediaFiles(view.editor(), [clip()]);
    });
    await settle();
    const video = view.drafts().find((draft) => draft.type === "video");
    expect(video?.properties).toEqual({ attachmentId: "att-3" });
  });

  it("offers Video in the slash menu", () => {
    setup({});
    expect(
      matchSlashItems(docsCopy, "video").map((item) => item.type),
    ).toContain("video");
  });

  it("says a refused upload is not allowed (permission denied) and offers no retry", async () => {
    const view = setup({ upload: async () => Promise.reject({ status: 403 }) });
    await screen.findByText("Mở đầu");
    await act(async () => {
      insertMediaFiles(view.editor(), [clip()]);
    });
    await settle();
    expect((await screen.findByRole("alert")).textContent).toContain(
      docsCopy.media.upload.reasons.forbidden,
    );
    expect(
      screen.queryByRole("button", { name: docsCopy.media.upload.retry }),
    ).toBeNull();
  });
});

describe("a block type this client does not know", () => {
  const WHITEBOARD: BlockDraft = {
    id: "wb",
    type: "unsupported",
    content: richText(),
    properties: {
      unsupported: {
        type: "Whiteboard",
        content: { shapes: [1] },
        properties: { zoom: 2 },
      },
    },
    version: 5,
  };
  const FIRST: BlockDraft = { ...PARAGRAPH, id: "first", version: 1 };
  const LAST: BlockDraft = {
    ...PARAGRAPH,
    id: "last",
    content: richText([{ text: "Cuối", marks: [] }]),
    version: 2,
  };

  it("shows a read-only placeholder that cannot be edited", async () => {
    setup({ drafts: [FIRST, WHITEBOARD, LAST] });
    const note = await screen.findByText(docsCopy.blocks.unsupportedType);
    const wrapper = note.closest("[data-unsupported-block]") as HTMLElement;
    expect(wrapper.getAttribute("contenteditable")).toBe("false");
    expect(
      wrapper.querySelector("input, textarea, [contenteditable=true]"),
    ).toBeNull();
  });

  it("is never turned into a paragraph: the editor hands back the same wire payload", async () => {
    const view = setup({ drafts: [FIRST, WHITEBOARD, LAST] });
    await screen.findByText(docsCopy.blocks.unsupportedType);
    const roundTrip = docToDrafts(view.editor().getJSON());
    expect(roundTrip.map((draft) => draft.type)).toEqual([
      "paragraph",
      "unsupported",
      "paragraph",
    ]);
    expect(roundTrip[1]?.properties).toEqual(WHITEBOARD.properties);
  });

  it("is not retyped by a block-type command", async () => {
    const view = setup({ drafts: [FIRST, WHITEBOARD, LAST] });
    await screen.findByText(docsCopy.blocks.unsupportedType);
    await act(async () => {
      view
        .editor()
        .commands.setNodeSelection(view.editor().state.doc.child(0).nodeSize);
    });
    expect(setBlockType(view.editor(), "heading_1")).toBe(false);
    expect(
      docToDrafts(view.editor().getJSON()).map((draft) => draft.type),
    ).toEqual(["paragraph", "unsupported", "paragraph"]);
  });

  it("sends no write for it when a neighbour is saved, and it keeps its place", async () => {
    const view = setup({ drafts: [FIRST, WHITEBOARD, LAST] });
    await screen.findByText(docsCopy.blocks.unsupportedType);
    await act(async () => {
      view.editor().commands.insertContentAt(1, "Mới ");
    });
    const ops = planBlockWrites([FIRST, WHITEBOARD, LAST], view.drafts());
    expect(ops.map((op) => op.id)).toEqual(["first"]);
    expect(view.drafts().map((draft) => draft.id)).toEqual([
      "first",
      "wb",
      "last",
    ]);
  });
});
