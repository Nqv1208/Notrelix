import { describe, expect, it } from "vitest";
import { loadConfig } from "./config";

const base = {
  COLLAB_API_URL: "http://api:8080/",
  COLLAB_SERVICE_TOKEN: "t",
  COLLAB_REDIS_URL: "redis://r:6379",
};

describe("loadConfig", () => {
  it("applies defaults and normalises the api url", () => {
    expect(loadConfig(base, 1)).toMatchObject({
      port: 1234,
      metricsPort: 9464,
      apiUrl: "http://api:8080",
      schemaVersion: 1,
    });
  });
  it("refuses to start without the service token, api url or redis url", () => {
    for (const key of Object.keys(base)) {
      expect(() => loadConfig({ ...base, [key]: "" }, 1)).toThrow(key);
    }
  });
  it("rejects a non numeric port", () => {
    expect(() => loadConfig({ ...base, COLLAB_PORT: "abc" }, 1)).toThrow(
      "COLLAB_PORT",
    );
  });
});
