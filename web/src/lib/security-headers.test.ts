import { describe, expect, it } from "vitest";
import {
  commonHeaders,
  consolePolicy,
  isConsolePath,
  isLoopback,
  sitePolicy,
  trustedOrigin,
  uploadOriginOf,
} from "./security-headers";

// ST-053 slice f (DEC-059 item 4, security S-33; design §30 item 1, §30.1): the site's headers.

const built = { apiBaseUrl: undefined, uploadOrigin: undefined, isDevelopment: false };

function directives(policy: string): Map<string, string> {
  return new Map(
    policy.split("; ").map((part) => {
      const [name, ...values] = part.split(" ");
      return [name, values.join(" ")];
    }),
  );
}

describe("the customer pages' policy", () => {
  it("names only the site, the API and the upload store; refuses framing and plugins", () => {
    const policy = directives(
      sitePolicy({
        apiBaseUrl: "https://api.itsnearby.example/v1",
        uploadOrigin: "https://evidence.blr1.digitaloceanspaces.com/",
        isDevelopment: false,
      }),
    );
    expect(policy.get("connect-src")).toBe(
      "'self' https://api.itsnearby.example https://evidence.blr1.digitaloceanspaces.com",
    );
    expect(policy.get("default-src")).toBe("'self'");
    expect(policy.get("script-src")).toBe("'self' 'unsafe-inline'");
    expect(policy.get("object-src")).toBe("'none'");
    expect(policy.get("frame-ancestors")).toBe("'none'");
    expect(policy.get("base-uri")).toBe("'self'");
    expect(policy.get("form-action")).toBe("'self'");
    expect(policy.get("img-src")).toBe("'self' data: blob:");
    expect(policy.get("frame-src")).toBe("blob:");
  });

  it("uses the local API and store when nothing is set, or a setting is blank", () => {
    const expected = "'self' http://localhost:5080 http://localhost:9000";
    expect(directives(sitePolicy(built)).get("connect-src")).toBe(expected);
    const blank = { ...built, apiBaseUrl: " ", uploadOrigin: "" };
    expect(directives(sitePolicy(blank)).get("connect-src")).toBe(expected);
  });

  it("allows eval only in development, for React's refresh", () => {
    const development = directives(sitePolicy({ ...built, isDevelopment: true }));
    expect(development.get("script-src")).toBe("'self' 'unsafe-inline' 'unsafe-eval'");
    expect(
      directives(consolePolicy({ ...built, isDevelopment: true }, "n", false)).get("script-src"),
    ).toBe("'self' 'nonce-n' 'strict-dynamic' 'unsafe-eval'");
  });
});

describe("the consoles' policy", () => {
  it("runs only scripts with the response's nonce, and the provider pages refuse framing", () => {
    const policy = directives(consolePolicy(built, "abc=", false));
    expect(policy.get("script-src")).toBe("'self' 'nonce-abc=' 'strict-dynamic'");
    expect(policy.get("object-src")).toBe("'none'");
    expect(policy.get("frame-ancestors")).toBe("'none'");
  });

  it("lets the admin viewer's blob frame show a PDF in its page", () => {
    const policy = directives(consolePolicy(built, "abc=", true));
    expect(policy.get("object-src")).toBe("blob:");
    expect(policy.get("frame-ancestors")).toBe("'self'");
  });

  it.each([
    ["/provider", true],
    ["/provider/claims/c-1", true],
    ["/admin", true],
    ["/admin/verification", true],
    ["/providers", false],
    ["/en/provider", false],
    ["/", false],
  ])("counts %s as a console path: %s", (path, expected) => {
    expect(isConsolePath(path)).toBe(expected);
  });
});

describe("trusted origins (S-41, §30.1 item 4)", () => {
  it.each([
    ["https://store.example/bucket", "https://store.example"],
    ["http://localhost:9000/x", "http://localhost:9000"],
    ["http://127.0.0.1:9000", "http://127.0.0.1:9000"],
    ["http://[::1]:9000", "http://[::1]:9000"],
  ])("reduces %s to %s", (value, origin) => {
    expect(trustedOrigin(value, "https://fallback.example", "SETTING")).toBe(origin);
  });

  it.each([
    ["http://store.example", "SETTING must be https, or http on loopback"],
    ["http://localhost.evil.example", "SETTING must be https, or http on loopback"],
    ["ftp://localhost", "SETTING must be https, or http on loopback"],
    ["javascript:alert(1)", "SETTING must be https, or http on loopback"],
    ["store.example", "SETTING must be an absolute URL"],
  ])("refuses %s, so the build fails", (value, message) => {
    expect(() => trustedOrigin(value, "https://fallback.example", "SETTING")).toThrow(message);
  });

  it("names the upload setting when it is wrong", () => {
    expect(() => uploadOriginOf({ uploadOrigin: "http://store.example" })).toThrow(
      "NEXT_PUBLIC_EVIDENCE_UPLOAD_ORIGIN must be https, or http on loopback",
    );
    expect(() => sitePolicy({ ...built, apiBaseUrl: "http://api.example" })).toThrow(
      "NEXT_PUBLIC_API_BASE_URL must be https, or http on loopback",
    );
  });

  it("counts only localhost, 127.0.0.1 and [::1] as loopback", () => {
    expect(isLoopback(new URL("http://localhost"))).toBe(true);
    expect(isLoopback(new URL("http://127.0.0.2"))).toBe(false);
    expect(isLoopback(new URL("http://example.com"))).toBe(false);
  });
});

describe("the headers every response gets", () => {
  it("refuses framing and sniffing, keeps the Referer and location to the origin", () => {
    expect(commonHeaders()).toEqual([
      { key: "Referrer-Policy", value: "strict-origin-when-cross-origin" },
      { key: "X-Frame-Options", value: "DENY" },
      { key: "X-Content-Type-Options", value: "nosniff" },
      {
        key: "Permissions-Policy",
        value: "geolocation=(self), camera=(), microphone=(), payment=(), usb=()",
      },
    ]);
  });
});
