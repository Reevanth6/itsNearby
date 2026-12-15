import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

// ST-042 (design §4, ENG-04, API-21.6; architect review §11; security review S-6, S-7):
// contact-click events.
type Clicks = typeof import("./contact-click");

const branchId = "0193b000-0000-7000-8000-0000000000aa";
const UUID_D = /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/;

let clicks: Clicks;
let token: string | null;
let fetchMock: ReturnType<typeof vi.fn<typeof fetch>>;

beforeEach(async () => {
  sessionStorage.clear();
  token = "access-1";
  fetchMock = vi.fn<typeof fetch>().mockResolvedValue(new Response(null, { status: 202 }));
  vi.stubGlobal("fetch", fetchMock);
  vi.resetModules();
  vi.doMock("@/lib/auth", () => ({ currentAccessToken: () => token }));
  clicks = await import("./contact-click");
});

afterEach(() => {
  vi.unstubAllGlobals();
  vi.doUnmock("@/lib/auth");
});

function sent(): { url: string; init: RequestInit; body: Record<string, unknown> } {
  const [url, init] = fetchMock.mock.calls[0];
  return {
    url: String(url),
    init: init!,
    body: JSON.parse(init!.body as string) as Record<string, unknown>,
  };
}

describe("contact clicks", () => {
  it("posts a profile tap at once with the held token and keepalive", () => {
    clicks.sendContactClick(branchId, "CALL");

    const { url, init, body } = sent();
    expect(url).toBe("http://localhost:5080/v1/events/contact-click");
    expect(init.method).toBe("POST");
    expect(init.keepalive).toBe(true);
    expect(init.headers).toEqual({
      "Content-Type": "application/json",
      Authorization: "Bearer access-1",
    });
    expect(body).toEqual({
      branchId,
      kind: "CALL",
      anonSessionId: sessionStorage.getItem(clicks.ANON_SESSION_KEY),
    });
  });

  it("adds a result card's kind and rank", () => {
    clicks.sendContactClick(branchId, "WHATSAPP", { resultKind: "PROVIDER", rankPosition: 3 });

    expect(sent().body).toMatchObject({
      kind: "WHATSAPP",
      resultKind: "PROVIDER",
      rankPosition: 3,
    });
  });

  it("sends nothing without a usable token: it never waits for a refresh", () => {
    token = null;

    clicks.sendContactClick(branchId, "DIRECTIONS");

    expect(fetchMock).not.toHaveBeenCalled();
  });

  it("ignores a failed post and a fetch that throws at once", async () => {
    fetchMock.mockRejectedValueOnce(new TypeError("offline"));
    expect(() => clicks.sendContactClick(branchId, "CALL")).not.toThrow();
    await Promise.resolve();

    fetchMock.mockImplementationOnce(() => {
      throw new TypeError("keepalive refused");
    });
    expect(() => clicks.sendContactClick(branchId, "CALL")).not.toThrow();
  });

  it("sends nothing and doesn't throw when the browser has no crypto", () => {
    vi.stubGlobal("crypto", undefined);

    expect(() => clicks.sendContactClick(branchId, "CALL")).not.toThrow();
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it("stores no phone and nothing but the session id (S-7)", () => {
    clicks.sendContactClick(branchId, "CALL");

    expect(Object.keys(sessionStorage)).toEqual([clicks.ANON_SESSION_KEY]);
    expect(localStorage.length).toBe(0);
  });
});

describe("the anonymous session id", () => {
  it("is one uuid per tab", () => {
    const first = clicks.anonSessionId();

    expect(first).toMatch(UUID_D);
    expect(clicks.anonSessionId()).toBe(first);
  });

  it("replaces a stored value that isn't a uuid", () => {
    sessionStorage.setItem(clicks.ANON_SESSION_KEY, "not-a-uuid");

    expect(clicks.anonSessionId()).toMatch(UUID_D);
  });

  it("stays in memory for the page when storage is refused", () => {
    vi.spyOn(Storage.prototype, "getItem").mockImplementation(() => {
      throw new DOMException("denied", "SecurityError");
    });

    const first = clicks.anonSessionId();

    expect(first).toMatch(UUID_D);
    expect(clicks.anonSessionId()).toBe(first);
  });

  it("builds a version 4 uuid where crypto.randomUUID is missing", () => {
    vi.stubGlobal("crypto", { getRandomValues: (bytes: Uint8Array) => bytes.fill(0xff) });

    expect(clicks.newUuid()).toBe("ffffffff-ffff-4fff-bfff-ffffffffffff");
  });
});
