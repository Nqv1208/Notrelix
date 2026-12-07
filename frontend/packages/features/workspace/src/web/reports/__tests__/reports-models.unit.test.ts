import { describe, expect, it } from "vitest";
import { personInitials } from "../reports-models";

describe("personInitials", () => {
  it("takes the last two words of a name", () => {
    expect(personInitials("Nguyễn Thu Hà")).toBe("TH");
    expect(personInitials("Vũ Thanh")).toBe("VT");
    expect(personInitials("Alex")).toBe("A");
  });

  it("ignores a trailing role in brackets", () => {
    expect(personInitials("Alex Rivera (Admin)")).toBe("AR");
  });
});
