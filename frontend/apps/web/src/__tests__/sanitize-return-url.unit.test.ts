import { describe, it, expect } from "vitest";
import {
  isSignedOutRoute,
  sanitizeInternalReturnUrl,
} from "../routing/sanitize-return-url";

describe("sanitizeInternalReturnUrl", () => {
  it("preserves valid internal paths with search params and hash", () => {
    expect(
      sanitizeInternalReturnUrl(
        "/workspaces/123/dashboard?tab=active#section-1",
      ),
    ).toBe("/workspaces/123/dashboard?tab=active#section-1");
  });

  it("rejects external URLs starting with http/https", () => {
    expect(sanitizeInternalReturnUrl("https://malicious.com")).toBe("/");
  });

  it("rejects protocol relative URLs starting with //", () => {
    expect(sanitizeInternalReturnUrl("//malicious.com")).toBe("/");
  });

  it("rejects backslashes and control characters that browsers read as slashes", () => {
    expect(sanitizeInternalReturnUrl("/\\evil.com")).toBe("/");
    expect(sanitizeInternalReturnUrl("/\t/evil.com")).toBe("/");
    expect(sanitizeInternalReturnUrl("/a\nb")).toBe("/");
  });

  it("keeps the place of a person whose session ended on a page with a link in its query", () => {
    const path = "/workspaces/w1/boards/b1?source=https://example.com/a";
    expect(sanitizeInternalReturnUrl(path)).toBe(path);
  });

  it("rejects percent-encoded variants of a protocol-relative path", () => {
    expect(sanitizeInternalReturnUrl("/%2Fevil.com")).toBe("/");
    expect(sanitizeInternalReturnUrl("/%5Cevil.com")).toBe("/");
  });

  it("rejects invalid inputs", () => {
    expect(sanitizeInternalReturnUrl("")).toBe("/");
    expect(sanitizeInternalReturnUrl("javascript:alert(1)")).toBe("/");
  });
});

describe("isSignedOutRoute", () => {
  it("keeps session-expiry navigation from rewriting public auth routes", () => {
    expect(isSignedOutRoute("/sign-in")).toBe(true);
    expect(isSignedOutRoute("/sign-up")).toBe(true);
    expect(isSignedOutRoute("/invite")).toBe(true);
    expect(isSignedOutRoute("/invite/abc")).toBe(true);
    expect(isSignedOutRoute("/f/some-public-key")).toBe(true);
    expect(isSignedOutRoute("/p/some-link-token")).toBe(true);
    expect(isSignedOutRoute("/forgot-password")).toBe(true);
    expect(isSignedOutRoute("/reset-password")).toBe(true);
    expect(isSignedOutRoute("/verify-email")).toBe(true);
    expect(isSignedOutRoute("/auth/callback")).toBe(true);
    expect(isSignedOutRoute("/sign-in-evil")).toBe(false);
    expect(isSignedOutRoute("/reset-password-evil")).toBe(false);
    expect(isSignedOutRoute("/auth")).toBe(false);
    expect(isSignedOutRoute("/workspaces/1/invite")).toBe(false);
    expect(isSignedOutRoute("/invitations")).toBe(false);
    expect(isSignedOutRoute("/forms")).toBe(false);
    expect(isSignedOutRoute("/pages")).toBe(false);
    expect(isSignedOutRoute("/home")).toBe(false);
  });
});
