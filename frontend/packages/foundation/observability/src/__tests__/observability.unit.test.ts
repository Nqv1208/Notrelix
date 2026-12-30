import { describe, expect, test, vi } from "vitest";
import {
  initObservability,
  trackEvent,
  getObservabilityConfig,
  RecordingTelemetryAdapter,
  redactTelemetryProperties,
} from "../index";

describe("Observability", () => {
  test("initializes with custom configuration", () => {
    initObservability({ enabled: true, environment: "staging" });
    const config = getObservabilityConfig();
    expect(config.environment).toBe("staging");
    expect(config.enabled).toBe(true);
  });

  test("does not report when disabled", () => {
    initObservability({ enabled: false });
    const consoleSpy = vi.spyOn(console, "log").mockImplementation(() => {});

    trackEvent("user_login", { method: "oauth" });
    expect(consoleSpy).not.toHaveBeenCalled();

    consoleSpy.mockRestore();
  });

  test("redacts sensitive telemetry properties", () => {
    expect(
      redactTelemetryProperties({
        email: "person@example.com",
        accessToken: "secret",
        workspaceId: "workspace-1",
      }),
    ).toEqual({
      email: "[redacted]",
      accessToken: "[redacted]",
      workspaceId: "workspace-1",
    });
  });

  test("records events and merges context immutably", () => {
    const root = new RecordingTelemetryAdapter({ releaseSha: "abc" });
    const scoped = root.withContext({ workspaceId: "workspace-1" });

    scoped.track("route.navigation", { route: "/workspaces/a" });
    scoped.reportError(new Error("boom"), { token: "secret" });

    expect(root.events).toHaveLength(0);
    expect((scoped as RecordingTelemetryAdapter).events[0]).toMatchObject({
      name: "route.navigation",
      context: {
        releaseSha: "abc",
        workspaceId: "workspace-1",
      },
    });
    expect(
      (scoped as RecordingTelemetryAdapter).errors[0]?.context,
    ).toMatchObject({
      token: "[redacted]",
    });
  });
});

describe("Telemetry value redaction", () => {
  test("masks a bearer credential and a JWT inside an error message and stack", () => {
    // Assembled at runtime so secret scanners do not flag a JWT-shaped literal; the parts are not a real token.
    const jwt = ["eyJ" + "fakeheader", "fakepayload1", "fakesignature"].join(
      ".",
    );
    const error = new Error(
      `Request failed: Authorization: Bearer abc.DEF-123 and ${jwt}`,
    );
    const root = new RecordingTelemetryAdapter();

    root.reportError(error);

    const reported = root.errors[0]?.error as {
      name: string;
      message: string;
      stack?: string;
    };
    expect(reported.name).toBe("Error");
    expect(reported.message).not.toContain("abc.DEF-123");
    expect(reported.message).not.toContain(jwt);
    expect(reported.message).toContain("[redacted]");
    expect(reported.stack ?? "").not.toContain(jwt);
  });

  test("masks emails and key=value secrets inside string properties, keeps the key name", () => {
    expect(
      redactTelemetryProperties({
        route: "/sign-in?client_secret=shh&next=/home",
        detail: "sent to person@example.com failed",
        workspaceId: "workspace-1",
      }),
    ).toEqual({
      route: "/sign-in?client_secret=[redacted]&next=/home",
      detail: "sent to [redacted] failed",
      workspaceId: "workspace-1",
    });
  });

  test("masks nested sensitive keys and values and bounds the depth", () => {
    const deep = { a: { b: { c: { d: { e: { f: "token=zzz" } } } } } };
    const out = redactTelemetryProperties({
      request: { headers: { authorization: "Bearer xyz" }, note: "token=abc" },
      list: ["password=hunter2", "fine"],
      deep,
    }) as Record<string, Record<string, unknown>>;

    expect(out.request).toEqual({
      headers: { authorization: "[redacted]" },
      note: "token=[redacted]",
    });
    expect(out.list).toEqual(["password=[redacted]", "fine"]);
    expect(JSON.stringify(out.deep)).not.toContain("zzz");
  });
});
