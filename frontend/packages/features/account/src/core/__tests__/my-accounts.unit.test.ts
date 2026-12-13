import { describe, expect, it } from "vitest";
import { parseMyAccountPage } from "../my-accounts";

describe("parseMyAccountPage", () => {
  it("reads the rows, the role and the cursor", () => {
    const page = parseMyAccountPage({
      items: [
        {
          id: "a1",
          name: "Alpha",
          slug: "alpha",
          type: "Team",
          status: "Suspended",
          myRole: "Admin",
        },
      ],
      nextCursor: "50",
    });
    expect(page.items).toEqual([
      {
        id: "a1",
        name: "Alpha",
        slug: "alpha",
        type: "Team",
        status: "Suspended",
        myRole: "Admin",
      },
    ]);
    expect(page.nextCursor).toBe("50");
  });

  it("treats an unknown status as Active, an unknown role as Member and a missing cursor as the last page", () => {
    const page = parseMyAccountPage({
      items: [
        {
          id: "a1",
          name: "A",
          slug: "a",
          type: "Team",
          status: "?",
          myRole: "?",
        },
      ],
    });
    expect(page.items[0]?.status).toBe("Active");
    expect(page.items[0]?.myRole).toBe("Member");
    expect(page.nextCursor).toBeNull();
  });

  it("refuses a body that is not a page", () => {
    expect(() => parseMyAccountPage(null)).toThrow("accounts.malformed");
    expect(() => parseMyAccountPage([])).toThrow("accounts.malformed");
  });
});
