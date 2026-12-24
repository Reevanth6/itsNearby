import { afterEach, describe, expect, it, vi } from "vitest";
import { standeeSite } from "./standee-site";

// ST-098 (DEC-083 item 5): off until both the switch and a real address are set.

const set = (standee: string | undefined, site: string | undefined) => {
  vi.stubEnv("WEB_QR_STANDEE", standee);
  vi.stubEnv("WEB_SITE_URL", site);
};

afterEach(() => vi.unstubAllEnvs());

describe("the site a printed code leads to", () => {
  it.each([
    ["the switch is unset", undefined, "https://www.example.com"],
    ["the switch says anything but on", "true", "https://www.example.com"],
    ["no address is set, whatever the default is", "on", undefined],
    ["the address is blank", "on", "  "],
    ["the address isn't one", "on", "www.example.com"],
    ["the address isn't secure", "on", "http://www.example.com"],
  ])("is none when %s", (_, standee, site) => {
    set(standee, site);
    expect(standeeSite()).toBeNull();
  });

  it("is the address's origin when both are set", () => {
    set("on", " https://www.example.com/ ");
    expect(standeeSite()).toBe("https://www.example.com");
  });

  it("may be this computer, to try it", () => {
    set("on", "http://localhost:3000");
    expect(standeeSite()).toBe("http://localhost:3000");
  });
});
