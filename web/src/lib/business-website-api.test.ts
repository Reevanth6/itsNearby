import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { aWebsite } from "@/components/admin/websites/fixtures";
import { decideWebsite, findWebsite, listWebsites } from "./business-website-api";

// ST-121 (design §5): the console's client for the staff review of websites. What it shares with
// the review of names is in business-rename-api.test.ts.

const auth = vi.hoisted(() => ({
  getWithSession: vi.fn<(path: string) => Promise<Response>>(),
  sendWithSession: vi.fn<(...request: unknown[]) => Promise<Response>>(),
}));
vi.mock("@/lib/auth", async (importOriginal) => ({
  ApiError: (await importOriginal<typeof import("@/lib/auth")>()).ApiError,
  getWithSession: auth.getWithSession,
  sendWithSession: auth.sendWithSession,
}));

const json = (body: unknown) => new Response(JSON.stringify(body));
let warn: ReturnType<typeof vi.spyOn>;

beforeEach(() => {
  auth.getWithSession.mockReset();
  auth.sendWithSession.mockReset();
  warn = vi.spyOn(console, "warn").mockImplementation(() => {});
});

afterEach(() => vi.restoreAllMocks());

describe("the websites to check", () => {
  it("reads the list, and one business of it, with the link customers get now", async () => {
    const item = aWebsite({ current: { url: "https://old.example.in", host: null } });
    auth.getWithSession.mockImplementation(async (path) =>
      json(path.endsWith("business-1") ? item : { items: [item], nextCursor: null }),
    );

    expect(await listWebsites(null)).toEqual({
      status: "done",
      value: { items: [item], nextCursor: null },
    });
    expect(await findWebsite("business-1")).toEqual({ status: "done", value: item });
    expect(auth.getWithSession.mock.calls).toEqual([
      ["/v1/admin/business-websites"],
      ["/v1/admin/business-websites/business-1"],
    ]);
  });

  it.each([
    ["no pending link", { ...aWebsite(), pending: null }],
    ["a link without its address", { ...aWebsite(), pending: { host: "meera.example.in" } }],
    ["a host that is not text", { ...aWebsite(), pending: { url: "https://a.example", host: 1 } }],
    ["a current link that is not one", { ...aWebsite(), current: "https://a.example" }],
    ["no name", { ...aWebsite(), displayName: undefined }],
    ["a Kannada name that is not text", { ...aWebsite(), displayNameKn: 1 }],
    ["no operational status", { ...aWebsite(), operationalStatus: null }],
    ["no request time", { ...aWebsite(), requestedAt: null }],
  ])("shows an answer with %s as unavailable, and warns", async (_, item) => {
    auth.getWithSession.mockResolvedValue(json(item));

    expect(await findWebsite("business-1")).toEqual({ status: "refused", refusal: "unavailable" });
    expect(warn).toHaveBeenCalledWith("Business website answer could not be read");
  });

  it("decides on the link and the time that were read, with the key", async () => {
    auth.sendWithSession.mockResolvedValue(json({ businessId: "business-1", version: 7 }));

    const outcome = await decideWebsite(aWebsite(), "key-1", {
      decision: "REJECT",
      reasonCode: "OTHER_BUSINESS",
      note: " Another shop's page. ",
    });

    expect(outcome).toEqual({ status: "done", value: { businessId: "business-1", version: 7 } });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      "/v1/admin/business-websites/business-1/decision",
      "POST",
      {
        decision: "REJECT",
        reasonCode: "OTHER_BUSINESS",
        note: "Another shop's page.",
        requestedAt: "2026-12-29T04:30:00.123456+00:00",
        website: "https://meera.example.in/shop",
      },
      { "Idempotency-Key": "key-1" },
    );
  });
});
