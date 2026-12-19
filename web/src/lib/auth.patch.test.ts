import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

// ST-053 slice b (API-40.4): a signed-in PATCH with its If-Match. Apart from auth.test.ts, which
// is past the file size limit.
type Auth = typeof import("./auth");

let auth: Auth;
let fetchMock: ReturnType<typeof vi.fn<typeof fetch>>;

function json(status: number, body: unknown): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { "Content-Type": "application/json" },
  });
}

function signedIn(accessToken: string): Response {
  return json(200, {
    accessToken,
    accessExpiresAt: new Date(Date.now() + 15 * 60_000).toISOString(),
    refreshToken: null,
    refreshExpiresAt: new Date(Date.now() + 30 * 24 * 60 * 60_000).toISOString(),
    user: {
      id: "0193b000-0000-7000-8000-0000000000aa",
      phoneMasked: "+91******0001",
      displayName: null,
      preferredLocale: "en",
      roles: [],
      hasProviderAccess: false,
    },
    isNewUser: false,
  });
}

beforeEach(async () => {
  vi.stubGlobal("BroadcastChannel", undefined);
  fetchMock = vi.fn<typeof fetch>();
  vi.stubGlobal("fetch", fetchMock);
  vi.resetModules();
  auth = await import("./auth");
});

afterEach(() => {
  vi.unstubAllGlobals();
});

describe("a signed-in PATCH", () => {
  it("sends its body and headers, such as If-Match, with the token", async () => {
    fetchMock.mockResolvedValueOnce(signedIn("access-1"));
    await auth.verifyCode("challenge-1", "123456");
    fetchMock.mockResolvedValueOnce(json(200, { id: "b-1" }));

    await auth.sendWithSession(
      "/v1/provider/businesses/b-1",
      "PATCH",
      { website: "" },
      {
        "If-Match": '"3"',
      },
    );

    const [url, init] = fetchMock.mock.calls[1];
    expect(String(url)).toContain("/v1/provider/businesses/b-1");
    expect(init?.method).toBe("PATCH");
    expect(Object.fromEntries(new Headers(init?.headers))).toMatchObject({
      authorization: "Bearer access-1",
      "content-type": "application/json",
      "if-match": '"3"',
    });
    expect(JSON.parse(String(init?.body))).toEqual({ website: "" });
  });
});
