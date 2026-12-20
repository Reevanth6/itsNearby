import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

// ST-053 design §30.1 item 3: a call made for one person's task sends nothing once its task is
// cancelled, or when someone else is signed in by the time the token is read.
type Auth = typeof import("./auth");

let auth: Auth;
let fetchMock: ReturnType<typeof vi.fn<typeof fetch>>;

const USER = "0193b000-0000-7000-8000-0000000000aa";

function json(status: number, body: unknown): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { "Content-Type": "application/json" },
  });
}

function signedIn(): Response {
  return json(200, {
    accessToken: "access-1",
    accessExpiresAt: new Date(Date.now() + 15 * 60_000).toISOString(),
    user: { id: USER, phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
  });
}

beforeEach(async () => {
  vi.stubGlobal("BroadcastChannel", undefined);
  fetchMock = vi.fn<typeof fetch>();
  vi.stubGlobal("fetch", fetchMock);
  vi.resetModules();
  auth = await import("./auth");
  fetchMock.mockResolvedValueOnce(signedIn());
  await auth.verifyCode("challenge-1", "123456");
  fetchMock.mockClear();
});

afterEach(() => vi.unstubAllGlobals());

describe("a guarded call", () => {
  it("goes for the person it names, with a signal that aborts with the task", async () => {
    fetchMock.mockResolvedValue(json(200, {}));
    const task = new AbortController();
    await auth.getWithSession("/v1/media/m-1", { signal: task.signal, userId: USER });
    const signal = fetchMock.mock.calls[0][1]?.signal as AbortSignal;
    expect(signal.aborted).toBe(false);
    task.abort();
    expect(signal.aborted).toBe(true);
  });

  it("sends nothing for someone who is no longer the one signed in", async () => {
    const task = new AbortController();
    await expect(
      auth.sendWithSession("/v1/media/uploads", "POST", {}, undefined, {
        signal: task.signal,
        userId: "someone-else",
      }),
    ).rejects.toMatchObject({ status: 401, code: "unauthenticated" });
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it("is a network failure, sending nothing, once its task was cancelled", async () => {
    fetchMock.mockImplementation((_, init) =>
      init?.signal?.aborted
        ? Promise.reject(new DOMException("aborted", "AbortError"))
        : Promise.resolve(json(200, {})),
    );
    const task = new AbortController();
    task.abort();
    await expect(
      auth.getWithSession("/v1/media/m-1", { signal: task.signal, userId: USER }),
    ).rejects.toMatchObject({ status: 0, code: "network" });
  });
});
