import { describe, expect, it } from "vitest";
import { randomId } from "./random-id";

describe("a random id", () => {
  it("is a UUID where the browser makes one", () => {
    expect(randomId()).toMatch(/^[0-9a-f-]{36}$/);
  });

  it("is 32 random hex digits where it doesn't (iOS 15.3 and older, plain http)", () => {
    Object.defineProperty(crypto, "randomUUID", { value: undefined, configurable: true });
    try {
      expect(randomId()).toMatch(/^[0-9a-f]{32}$/);
    } finally {
      Reflect.deleteProperty(crypto, "randomUUID");
    }
  });
});
