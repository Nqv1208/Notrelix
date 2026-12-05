import { describe, expect, it } from "vitest";

import { customPageIcon } from "../doc-page-icon-surface";

describe("customPageIcon", () => {
  it("keeps an emoji the picker set", () => {
    expect(customPageIcon("🧾")).toBe("🧾");
  });

  it("reads the default and named icon tokens as no icon, so the head keeps its drawn layout", () => {
    expect(customPageIcon("📄")).toBeNull();
    expect(customPageIcon("FileText")).toBeNull();
    expect(customPageIcon("Folder")).toBeNull();
    expect(customPageIcon("")).toBeNull();
    expect(customPageIcon(null)).toBeNull();
  });
});
