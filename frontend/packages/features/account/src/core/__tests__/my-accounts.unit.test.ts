import { describe, expect, it } from "vitest";
import {
  createAccountFailureOf,
  isAccountSlug,
  parseMyAccountPage,
  slugFromName,
} from "../my-accounts";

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

describe("slugFromName", () => {
  it("drops accents, lower-cases and joins words with single hyphens", () => {
    expect(slugFromName("Tập đoàn An Phát")).toBe("tap-doan-an-phat");
    expect(slugFromName("  Acme & Co. -- 2026 ")).toBe("acme-co-2026");
  });

  it("is empty for a name with no letters or digits and never longer than 63", () => {
    expect(slugFromName("日本 !!")).toBe("");
    expect(slugFromName("a".repeat(80)).length).toBe(63);
    expect(slugFromName(`${"a".repeat(62)} b`)).toBe("a".repeat(62));
  });
});

describe("isAccountSlug", () => {
  it("accepts 3 to 63 lowercase letters, digits and single hyphens", () => {
    expect(isAccountSlug("acme")).toBe(true);
    expect(isAccountSlug("a-b-c")).toBe(true);
    expect(isAccountSlug("ab")).toBe(false);
    expect(isAccountSlug("a".repeat(64))).toBe(false);
    expect(isAccountSlug("Acme")).toBe(false);
    expect(isAccountSlug("a--b")).toBe(false);
    expect(isAccountSlug("-ab")).toBe(false);
  });
});

describe("createAccountFailureOf", () => {
  it("tells a taken address, the limit, a refused person and a bad body apart", () => {
    expect(
      createAccountFailureOf({
        status: 409,
        code: "accounts.account.slug-taken",
      }),
    ).toBe("slug-taken");
    expect(
      createAccountFailureOf({
        status: 409,
        details: { errorCode: "accounts.account.limit-reached" },
      }),
    ).toBe("limit");
    expect(createAccountFailureOf({ status: 403 })).toBe("denied");
    expect(createAccountFailureOf({ status: 400 })).toBe("invalid");
    expect(createAccountFailureOf({ status: 500 })).toBe("failed");
    expect(createAccountFailureOf(null)).toBe("failed");
  });
});
