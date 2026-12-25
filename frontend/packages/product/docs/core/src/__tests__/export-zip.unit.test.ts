import JSZip from "jszip";
import { describe, expect, it } from "vitest";
import { buildPagesZip, safeName, type ZipPage } from "../transfer/export-zip";

/** Processor time this process has used, in microseconds; waiting for a busy machine does not count. */
function used(): number {
  const { user, system } = process.cpuUsage();
  return user + system;
}

/** The long title is this many times the short one. */
const TIMES = 32;
/** Work in one pass costs about 32 times as much on the long title, quadratic work about 1,000 times. */
const LIMIT = 180;

/**
 * How many times the short title's processor time `safeName` needs for the long one. A string cannot be counted, so
 * this is measured, with much room on both sides of the limit. The two sizes take turns and the cheapest run of each
 * is compared, so one disturbed run does not decide.
 */
function costOfLongTitle(titleOf: (length: number) => string): number {
  const titles = [titleOf(1000), titleOf(1000 * TIMES)] as const;
  const cheapest = [Infinity, Infinity] as [number, number];
  for (let round = 0; round < 15; round += 1)
    for (const which of [0, 1] as const) {
      const before = used();
      safeName(titles[which]);
      cheapest[which] = Math.min(cheapest[which], used() - before);
    }
  return cheapest[1] / Math.max(cheapest[0], 1);
}

const page = (id: string, title: string, parentId: string | null): ZipPage => ({
  id,
  title,
  parentId,
});

const read = async (bytes: Uint8Array | null) => {
  expect(bytes).not.toBeNull();
  const zip = await JSZip.loadAsync(bytes as Uint8Array);
  const entries: Record<string, string> = {};
  for (const [name, file] of Object.entries(zip.files)) {
    if (!file.dir) entries[name] = await file.async("string");
  }
  return entries;
};

const markdown = async (p: ZipPage) => `# ${p.title}\n`;

describe("buildPagesZip", () => {
  const pages = [
    page("a", "Plan", null),
    page("b", "Budget", "a"),
    page("c", "Q1", "b"),
    page("d", "Notes", null),
  ];

  it("mirrors the page tree as folders, one .md per page", async () => {
    const files = await read(await buildPagesZip({ pages, markdown }));
    expect(Object.keys(files).sort()).toEqual([
      "Notes.md",
      "Plan.md",
      "Plan/Budget.md",
      "Plan/Budget/Q1.md",
    ]);
    expect(files["Plan/Budget/Q1.md"]).toBe("# Q1\n");
  });

  it("exports a subtree from its root only", async () => {
    const files = await read(
      await buildPagesZip({ pages, rootId: "b", markdown }),
    );
    expect(Object.keys(files).sort()).toEqual(["Budget.md", "Budget/Q1.md"]);
  });

  it("leaves out a page the caller cannot read, and never reads it", async () => {
    // "b" is unreadable: it is missing from the list, so is never read or written.
    const readable = pages.filter((entry) => entry.id !== "b");
    const reads: string[] = [];
    const files = await read(
      await buildPagesZip({
        pages: readable,
        markdown: async (p) => {
          reads.push(p.id);
          return markdown(p);
        },
      }),
    );
    expect(reads).not.toContain("b");
    expect(Object.keys(files).join("|")).not.toContain("Budget");
    // A subtree rooted at an unreadable page is empty.
    expect(
      await read(
        await buildPagesZip({ pages: readable, rootId: "b", markdown }),
      ),
    ).toEqual({});
  });

  it("leaves out a page whose read answers null", async () => {
    const files = await read(
      await buildPagesZip({
        pages,
        markdown: async (p) => (p.id === "c" ? null : `# ${p.title}\n`),
      }),
    );
    expect(Object.keys(files).sort()).toEqual([
      "Notes.md",
      "Plan.md",
      "Plan/Budget.md",
    ]);
  });

  it("makes file names safe and unique among siblings", async () => {
    const files = await read(
      await buildPagesZip({
        pages: [
          page("1", "Roadmap: 2026/27?", null),
          page("2", "roadmap 2026 27", null),
          page("3", "   ", null),
          page("4", "..", null),
          page("5", "Roadmap: 2026/27?", null),
        ],
        markdown,
      }),
    );
    expect(Object.keys(files).sort()).toEqual(
      [
        "Roadmap 2026 27 (3).md",
        "Roadmap 2026 27.md",
        "Untitled (2).md",
        "Untitled.md",
        "roadmap 2026 27 (2).md",
      ].sort(),
    );
    expect(safeName("a/b\\c")).toBe("a b c");
    expect(safeName("x".repeat(200))).toHaveLength(80);
  });

  it("trims edge dots, keeps inner dots and reads a long run of dots once", () => {
    expect(safeName("..a.b..")).toBe("a.b");
    // One pass, as before: a dot that a space shielded from the edge stays.
    expect(safeName(". ..a. .")).toBe("..a.");
    expect(safeName("...")).toBe("Untitled");
    // A pattern such as /\.+$/ starts again at every inner dot.
    const inner = (dots: number) => `a${".".repeat(dots)}a`;
    const leading = (dots: number) => `${".".repeat(dots)}a`;
    for (const dots of [inner, leading])
      expect(costOfLongTitle(dots)).toBeLessThan(LIMIT);
    expect(safeName(inner(100_000))).toHaveLength(80);
    expect(safeName(leading(100_000))).toBe("a");
  });

  it("reports progress and stops when cancelled", async () => {
    const seen: string[] = [];
    await buildPagesZip({
      pages,
      markdown,
      onProgress: (done, total) => seen.push(`${done}/${total}`),
    });
    expect(seen).toEqual(["0/4", "1/4", "2/4", "3/4", "4/4"]);
    let calls = 0;
    const stopped = await buildPagesZip({
      pages,
      markdown,
      cancelled: () => calls++ >= 1,
    });
    expect(stopped).toBeNull();
  });

  it("puts a page whose parent is unreadable at the top of a workspace export", async () => {
    const files = await read(
      await buildPagesZip({
        pages: [page("c", "Q1", "b"), page("d", "Notes", null)],
        markdown,
      }),
    );
    expect(Object.keys(files).sort()).toEqual(["Notes.md", "Q1.md"]);
  });
});
