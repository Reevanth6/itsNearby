import { beforeEach, describe, expect, it, vi } from "vitest";
import { ApiError } from "@/lib/auth";
import { readZeroResultReport, type ZeroResultReport } from "./admin-api";

// DEC-020 part 4 (ST-033): the zero-result report for moderators and platform admins.

const auth = vi.hoisted(() => ({ getWithSession: vi.fn<(path: string) => Promise<Response>>() }));
vi.mock("@/lib/auth", async (importOriginal) => ({
  ApiError: (await importOriginal<typeof import("@/lib/auth")>()).ApiError,
  getWithSession: auth.getWithSession,
}));

const report: ZeroResultReport = {
  from: "2026-12-01",
  to: "2026-12-07",
  items: [
    {
      normalizedQuery: "solar inverter",
      localityId: "0193a000-0000-7000-8000-000000000002",
      localityName: "Koramangala",
      searchCount: 9,
      lastSearchedAt: "2026-12-07T10:00:00Z",
    },
  ],
};

beforeEach(() => {
  auth.getWithSession.mockReset();
});

describe("GET /v1/admin/search/zero-results", () => {
  it("asks for the API's default days in English when no day is given", async () => {
    auth.getWithSession.mockResolvedValueOnce(Response.json(report));

    expect(await readZeroResultReport({ from: "", to: "" })).toEqual({ status: "found", report });
    expect(auth.getWithSession).toHaveBeenCalledWith("/v1/admin/search/zero-results?lang=en");
  });

  it("asks for the days given", async () => {
    auth.getWithSession.mockResolvedValueOnce(Response.json(report));

    await readZeroResultReport({ from: "2026-12-01", to: "2026-12-07" });

    expect(auth.getWithSession).toHaveBeenCalledWith(
      "/v1/admin/search/zero-results?lang=en&from=2026-12-01&to=2026-12-07",
    );
  });

  it("reads a search that named no locality", async () => {
    const withoutLocality = {
      ...report,
      items: [{ ...report.items[0], localityId: null, localityName: null }],
    };
    auth.getWithSession.mockResolvedValueOnce(Response.json(withoutLocality));

    expect(await readZeroResultReport({ from: "", to: "" })).toEqual({
      status: "found",
      report: withoutLocality,
    });
  });

  const search = report.items[0];
  it.each([
    ["a text", "report"],
    ["null", null],
    ["no first day", { ...report, from: undefined }],
    ["no last day", { ...report, to: 7 }],
    ["items that aren't a list", { ...report, items: {} }],
    ["a null item", { ...report, items: [null] }],
    ["an item without its query", { ...report, items: [{ ...search, normalizedQuery: null }] }],
    ["a locality id that isn't one", { ...report, items: [{ ...search, localityId: 7 }] }],
    ["a locality name that isn't one", { ...report, items: [{ ...search, localityName: 7 }] }],
    ["a count that isn't one", { ...report, items: [{ ...search, searchCount: "9" }] }],
    ["no last search", { ...report, items: [{ ...search, lastSearchedAt: undefined }] }],
  ])("is unavailable for an answer with %s, which is warned about (CS-17)", async (_case, body) => {
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});
    auth.getWithSession.mockResolvedValueOnce(Response.json(body));

    expect(await readZeroResultReport({ from: "", to: "" })).toEqual({ status: "unavailable" });
    expect(warn).toHaveBeenCalledWith("Zero-result report answer could not be read");
    warn.mockRestore();
  });

  it.each([
    ["signed-out", new ApiError(401, "unauthenticated", null)],
    ["forbidden", new ApiError(403, "forbidden", null)],
    ["consent-required", new ApiError(403, "consent_required", null)],
    ["invalid", new ApiError(400, "validation_failed", null)],
    ["unavailable", new ApiError(0, "network", null)],
    ["unavailable", new ApiError(503, "unknown", null)],
    ["unavailable", new TypeError("not JSON")],
  ])("is %s for %s", async (status, error) => {
    auth.getWithSession.mockRejectedValueOnce(error);

    expect(await readZeroResultReport({ from: "", to: "" })).toEqual({ status });
  });
});
