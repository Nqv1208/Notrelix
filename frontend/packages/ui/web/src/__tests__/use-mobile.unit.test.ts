import { describe, expect, it } from "vitest";
import { PHONE_MAX_WIDTH, PHONE_MEDIA_QUERY } from "../hooks/use-mobile";

describe("the phone breakpoint", () => {
  it("is one number: up to 767 px is a phone, so the tablet band starts at 768", () => {
    expect(PHONE_MAX_WIDTH).toBe(767);
    expect(PHONE_MEDIA_QUERY).toBe("(max-width: 767px)");
  });
});
