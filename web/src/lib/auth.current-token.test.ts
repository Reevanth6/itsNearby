import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

// ST-042 (architect review §11): a contact click's event reads the token held now and never
// refreshes, so the dialer never waits. Apart from auth.test.ts, which is past the file size limit.
type Auth = typeof import("./auth");

const MINUTE = 60_000;

let auth: Auth;
let fetchMock: ReturnType<typeof vi.fn<typeof fetch>>;

function signedIn(accessToken: string, expiresInMs: number): Response {
  return new Response(
    JSON.stringify({
      accessToken,
      accessExpiresAt: new Date(Date.now() + expiresInMs).toISOString(),
      refreshToken: null,
      refreshExpiresAt: new Date(Date.now() + 30 * 24 * 60 * MINUTE).toISOString(),
      user: {
        id: "0193b000-0000-7000-8000-0000000000aa",
        phoneMasked: "+91******0001",
        displayName: null,
        preferredLocale: "en",
        roles: [],
        hasProviderAccess: false,
      },
      isNewUser: false,
    }),
    { status: 200, headers: { "Content-Type": "application/json" } },
  );
}

beforeEach(async () => {
  vi.stubGlobal("BroadcastChannel", undefined);
  fetchMock = vi.fn<typeof fetch>();
  vi.stubGlobal("fetch", fetchMock);
  vi.resetModules();
  auth = await import("./auth");
});

afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

describe("the access token held now", () => {
  it("is null before sign-in", () => {
    expect(auth.currentAccessToken()).toBeNull();
  });

  it("is the token until it expires, without calling the API", async () => {
    vi.useFakeTimers({ toFake: ["Date"] });
    fetchMock.mockResolvedValueOnce(signedIn("access-1", MINUTE));
    await auth.verifyCode("challenge-1", "123456");

    expect(auth.currentAccessToken()).toBe("access-1");
    vi.advanceTimersByTime(MINUTE);
    expect(auth.currentAccessToken()).toBeNull();
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });
});
