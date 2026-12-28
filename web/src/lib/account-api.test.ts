import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { accountRequests, askFor, closingBusinesses, downloadFile } from "./account-api";
import { ApiError } from "./auth";

// ST-115, API-10.10: the person's requests, their file, and what closing the account does.

const auth = vi.hoisted(() => ({
  getWithSession: vi.fn<(path: string, guard?: unknown, options?: unknown) => Promise<Response>>(),
  sendWithSession:
    vi.fn<
      (
        path: string,
        method: string,
        body?: unknown,
        headers?: Record<string, string>,
      ) => Promise<Response>
    >(),
}));
vi.mock("@/lib/auth", async (importOriginal) => ({
  ApiError: (await importOriginal<typeof import("@/lib/auth")>()).ApiError,
  ...auth,
}));
const reportUnreadable = vi.hoisted(() => vi.fn());
vi.mock("@/lib/faults/unreadable", () => ({ reportUnreadable }));

const json = (body: unknown) => new Response(JSON.stringify(body));
const FILE = {
  kind: "DATA_EXPORT",
  status: "COMPLETED",
  requestedAt: "2026-12-26T06:00:00Z",
  fileId: "file-1",
  readyUntil: "2027-01-02T06:00:00Z",
};
const SHOP = { id: "b1", name: "Kaveri Fans", outcome: "STAYS_UNMANAGED", hasPublicPlace: true };
const requested = (kind: string) => ({
  kind,
  status: "REQUESTED",
  requestedAt: "2026-12-26T06:00:00Z",
  fileId: null,
  readyUntil: null,
});
const lost = () => new ApiError(0, "network", null);

beforeEach(() => {
  auth.getWithSession.mockReset();
  auth.sendWithSession.mockReset().mockResolvedValue(json({}));
  reportUnreadable.mockClear();
});

describe("what the page reads", () => {
  it("lists the person's requests and their shops", async () => {
    auth.getWithSession.mockResolvedValueOnce(json({ items: [FILE] }));
    auth.getWithSession.mockResolvedValueOnce(json({ businesses: [SHOP] }));

    expect(await accountRequests()).toEqual([FILE]);
    expect(await closingBusinesses()).toEqual([SHOP]);
    expect(auth.getWithSession.mock.calls.map(([path]) => path)).toEqual([
      "/v1/me/deletion-requests",
      "/v1/me/account-closure",
    ]);
  });

  it.each([
    null,
    {},
    { items: [null] },
    { items: [{ ...FILE, kind: 1 }] },
    { items: [{ ...FILE, status: null }] },
    { items: [{ ...FILE, requestedAt: undefined }] },
    { items: [{ ...FILE, fileId: 7 }] },
    { items: [{ ...FILE, readyUntil: 7 }] },
  ])("says when a list of requests can't be read (%j)", async (body) => {
    auth.getWithSession.mockResolvedValue(json(body));

    await expect(accountRequests()).rejects.toMatchObject({ code: "unreadable" });
    expect(reportUnreadable).toHaveBeenCalledExactlyOnceWith("sign-in");
  });

  it.each([
    null,
    { ...SHOP, id: 1 },
    { ...SHOP, name: null },
    { ...SHOP, outcome: "SOLD" }, // nothing on the page says what this would do
    { ...SHOP, hasPublicPlace: "no" },
  ])("never guesses what happens to a shop (%j)", async (business) => {
    auth.getWithSession.mockResolvedValue(json({ businesses: [business] }));

    await expect(closingBusinesses()).rejects.toMatchObject({ code: "unreadable" });
  });
});

describe("asking for a file or for the deletion", () => {
  it("sends the code's token once, under its own key", async () => {
    await askFor("DATA_EXPORT", "token-1");

    const [path, method, body, headers] = auth.sendWithSession.mock.calls[0];
    expect([path, method, body]).toEqual([
      "/v1/me/deletion-requests",
      "POST",
      { kind: "DATA_EXPORT" },
    ]);
    expect(headers).toMatchObject({ "X-Step-Up-Token": "token-1" });
    expect(headers!["Idempotency-Key"]).toMatch(/^[0-9a-f-]{36}$/);
    expect(auth.getWithSession).not.toHaveBeenCalled();
  });

  it.each([
    ["DATA_EXPORT", () => Promise.resolve(json({ items: [requested("DATA_EXPORT")] }))],
    ["DATA_EXPORT", () => Promise.resolve(json({ items: [FILE] }))],
    ["ACCOUNT_DELETION", () => Promise.resolve(json({ items: [requested("ACCOUNT_DELETION")] }))],
    // The worker was quicker than the page: the account is gone.
    ["ACCOUNT_DELETION", () => Promise.reject(new ApiError(401, "unauthenticated", null))],
  ] as const)("finds a %s that arrived although its answer was lost", async (kind, latest) => {
    auth.sendWithSession.mockRejectedValue(lost());
    auth.getWithSession.mockImplementation(latest);

    await expect(askFor(kind, "token-1")).resolves.toBeUndefined();
  });

  it.each([
    ["DATA_EXPORT", () => Promise.resolve(json({ items: [requested("ACCOUNT_DELETION")] }))],
    ["DATA_EXPORT", () => Promise.reject(new ApiError(401, "unauthenticated", null))],
    ["ACCOUNT_DELETION", () => Promise.resolve(json({ items: [FILE] }))],
    // The file that was here before, still in the list for a moment.
    ["DATA_EXPORT", () => Promise.resolve(json({ items: [{ ...FILE, fileId: "old-file" }] }))],
    ["ACCOUNT_DELETION", () => Promise.reject(lost())],
    ["ACCOUNT_DELETION", () => Promise.reject(new Error("a bug"))],
  ] as const)("says that a %s didn't arrive", async (kind, latest) => {
    auth.sendWithSession.mockRejectedValue(lost());
    auth.getWithSession.mockImplementation(latest);

    await expect(askFor(kind, "token-1", { oldFileId: "old-file" })).rejects.toMatchObject({
      code: "network",
    });
  });

  it("can't tell whether a repeat arrived: the request it repeats is in the list", async () => {
    auth.sendWithSession.mockRejectedValue(lost());
    auth.getWithSession.mockResolvedValue(json({ items: [requested("DATA_EXPORT")] }));

    await expect(askFor("DATA_EXPORT", "token-1", { isRepeat: true })).rejects.toMatchObject({
      code: "network",
    });
  });

  it.each([new ApiError(409, "last_platform_admin", null), new Error("a bug")])(
    "passes a refusal on without asking again (%s)",
    async (refusal) => {
      auth.sendWithSession.mockRejectedValue(refusal);

      await expect(askFor("ACCOUNT_DELETION", "token-1")).rejects.toBe(refusal);
      expect(auth.getWithSession).not.toHaveBeenCalled();
    },
  );
});

describe("the download", () => {
  const createObjectURL = vi.fn<(blob: Blob) => string>(() => "blob:file");
  const revokeObjectURL = vi.fn();
  let saved: { href: string; download: string }[] = [];

  beforeEach(() => {
    vi.useFakeTimers();
    saved = [];
    createObjectURL.mockClear().mockReturnValue("blob:file");
    revokeObjectURL.mockClear();
    vi.stubGlobal("URL", Object.assign(URL, { createObjectURL, revokeObjectURL }));
    vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(function (
      this: HTMLAnchorElement,
    ) {
      saved.push({ href: this.href, download: this.download });
    });
    auth.getWithSession.mockResolvedValue(new Response("{}"));
  });
  afterEach(() => {
    vi.useRealTimers();
    vi.unstubAllGlobals();
  });

  it("saves the file under our name and takes its address back", async () => {
    await downloadFile("file/1");

    expect(auth.getWithSession).toHaveBeenCalledExactlyOnceWith(
      "/v1/me/data-exports/file%2F1",
      undefined,
      { headers: {}, timeoutMs: 120_000 },
    );
    expect(saved).toEqual([{ href: "blob:file", download: "peeknear-your-data.json" }]);
    expect(revokeObjectURL).not.toHaveBeenCalled();
    vi.advanceTimersByTime(10_000);
    expect(revokeObjectURL).toHaveBeenCalledExactlyOnceWith("blob:file");
  });

  it("brings a new code's token when the API asked for one", async () => {
    await downloadFile("file-1", "token-2");

    expect(auth.getWithSession.mock.calls[0][2]).toMatchObject({
      headers: { "X-Step-Up-Token": "token-2" },
    });
  });
});
