import { describe, expect, it } from "vitest";
import {
  CLOSED_POLICY,
  commonHeaders,
  isEvidenceViewerPath,
  isFile,
  isLoopback,
  pagePolicy,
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

describe("a page's policy", () => {
  it("names only the site, the API and the upload store; refuses framing and plugins", () => {
    const settings = {
      apiBaseUrl: "https://api.itsnearby.example/v1",
      uploadOrigin: "https://evidence.blr1.digitaloceanspaces.com/",
      isDevelopment: false,
    };
    const policy = directives(pagePolicy(settings, "abc=", false));
    expect(policy.get("connect-src")).toBe(
      "'self' https://api.itsnearby.example https://evidence.blr1.digitaloceanspaces.com",
    );
    expect(policy.get("default-src")).toBe("'self'");
    expect(policy.get("object-src")).toBe("'none'");
    expect(policy.get("frame-ancestors")).toBe("'none'");
    expect(policy.get("base-uri")).toBe("'self'");
    expect(policy.get("form-action")).toBe("'self'");
    expect(policy.get("img-src")).toBe("'self' data: blob:");
    expect(policy.get("frame-src")).toBe("blob:");
  });

  it("ST-092: runs only scripts with the response's nonce", () => {
    const policy = directives(pagePolicy(built, "abc=", false));
    expect(policy.get("script-src")).toBe("'self' 'nonce-abc=' 'strict-dynamic'");
  });

  it("uses the local API and store when nothing is set, or a setting is blank", () => {
    const expected = "'self' http://localhost:5080 http://localhost:9000";
    expect(directives(pagePolicy(built, "n", false)).get("connect-src")).toBe(expected);
    const blank = { ...built, apiBaseUrl: " ", uploadOrigin: "" };
    expect(directives(pagePolicy(blank, "n", false)).get("connect-src")).toBe(expected);
  });

  it("allows eval only in development, for React's refresh", () => {
    const development = pagePolicy({ ...built, isDevelopment: true }, "n", false);
    expect(directives(development).get("script-src")).toBe(
      "'self' 'nonce-n' 'strict-dynamic' 'unsafe-eval'",
    );
  });

  it("S-46: lets the admin viewer's blob frame show a PDF in its page", () => {
    const policy = directives(pagePolicy(built, "abc=", true));
    expect(policy.get("object-src")).toBe("blob:");
    expect(policy.get("frame-ancestors")).toBe("'self'");
  });

  it.each([
    ["/admin/verification/case-1", true],
    ["/ADMIN/Verification/case-1/", true],
    ["/admin/verification", false],
    ["/en/admin/verification/case-1", false],
  ])("counts %s as the page that shows evidence: %s", (path, expected) => {
    expect(isEvidenceViewerPath(path)).toBe(expected);
  });
});

describe("the policy of what isn't a page (ST-092)", () => {
  it("lets nothing load, run, frame or be framed", () => {
    expect(directives(CLOSED_POLICY)).toEqual(
      new Map([
        ["default-src", "'none'"],
        ["style-src", "'unsafe-inline'"],
        ["base-uri", "'none'"],
        ["form-action", "'none'"],
        ["frame-ancestors", "'none'"],
      ]),
    );
  });

  it.each([
    ["/robots.txt", true],
    ["/sitemaps/1.xml", true],
    ["/api/revalidate", true],
    ["/api/other", false],
    ["/Robots.txt", false],
    ["/sitemaps", false],
    ["/sitemaps/1/2", false],
    ["/en/robots.txt", false],
    ["/", false],
  ])("counts %s as a file, by its exact name: %s", (path, expected) => {
    expect(isFile(path)).toBe(expected);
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
    expect(() => pagePolicy({ ...built, apiBaseUrl: "http://api.example" }, "", false)).toThrow(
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
    expect(commonHeaders({ isDevelopment: true })).toEqual([
      { key: "Referrer-Policy", value: "strict-origin-when-cross-origin" },
      { key: "X-Frame-Options", value: "DENY" },
      { key: "X-Content-Type-Options", value: "nosniff" },
      {
        key: "Permissions-Policy",
        value: "geolocation=(self), camera=(), microphone=(), payment=(), usb=()",
      },
    ]);
  });

  it("keeps a built site on https for a year, subdomains too (NFR-08)", () => {
    const built = commonHeaders({ isDevelopment: false });

    expect(built[0]).toEqual({
      key: "Strict-Transport-Security",
      value: "max-age=31536000; includeSubDomains",
    });
    expect(built.slice(1)).toEqual(commonHeaders({ isDevelopment: true }));
  });
});
