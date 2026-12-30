import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { aPublicBody, aServiceAreaBody } from "@/components/provider/branch/preview-fixtures";
import type { CallGuard } from "@/lib/auth";
import { onUnreadable } from "@/lib/faults/unreadable";
import { privateFieldsOf, readPreview } from "./branch-preview-api";

// ST-053 slice c2 (design §33.10 item 8; AC-c6; security S-55, architect M3): the preview read,
// with the session and the page's guard, its allowlist, and the scan over the raw body that keeps
// a private field from ever being shown.

const auth = vi.hoisted(() => ({
  getWithSession: vi.fn<(path: string, guard?: unknown) => Promise<Response>>(),
}));
vi.mock("@/lib/auth", async (importOriginal) => ({
  ApiError: (await importOriginal<typeof import("@/lib/auth")>()).ApiError,
  getWithSession: auth.getWithSession,
}));

function json(body: unknown): Response {
  return new Response(JSON.stringify(body), { headers: { "Content-Type": "application/json" } });
}

const shop = (id = "b") => ({ id, locationType: "STOREFRONT" });
const serviceArea = { id: "b", locationType: "SERVICE_AREA_ONLY" };

const guard: CallGuard = { signal: new AbortController().signal, userId: "user-1" };

let warn: ReturnType<typeof vi.spyOn>;

beforeEach(() => {
  auth.getWithSession.mockReset();
  warn = vi.spyOn(console, "warn").mockImplementation(() => {});
});

afterEach(() => vi.restoreAllMocks());

describe("the preview read", () => {
  it("S-55, S-56: reads with the session and the guard, in the page's language", async () => {
    auth.getWithSession.mockResolvedValue(json(aPublicBody()));
    await readPreview(shop("a/b"), "kn", guard);
    expect(auth.getWithSession).toHaveBeenCalledWith(
      "/v1/provider/branches/a%2Fb/public-preview?lang=kn",
      guard,
    );
  });

  it("S-55: keeps only the fields the preview shows", async () => {
    auth.getWithSession.mockResolvedValue(json(aPublicBody()));
    const read = await readPreview(shop(), "en", guard);
    expect(read).toEqual({
      status: "found",
      value: {
        id: "branch-1",
        name: "Jayanagar",
        nameKn: null,
        businessName: "Meera Tailors",
        businessNameKn: "ಮೀರಾ ಟೈಲರ್ಸ್",
        locationType: "STOREFRONT",
        isStay: false,
        hasPhone: true,
        publicLocation: { lat: 12.93, lon: 77.58, addressText: "12, 4th Block" },
        serviceArea: undefined,
        contacts: [{ kind: "PHONE", value: "+919876543210", isPrimary: true }],
        hours: aPublicBody().hours,
        liveStatus: aPublicBody().liveStatus,
        operationalStatus: "ACTIVE",
      },
    });
  });

  it("DEC-112: says that a branch is a place to stay, and that it has no phone", async () => {
    auth.getWithSession.mockResolvedValue(json(aPublicBody({ isStay: true, hasPhone: false })));
    expect(await readPreview(shop(), "en", guard)).toMatchObject({
      status: "found",
      value: { isStay: true, hasPhone: false },
    });
  });

  it("reads a service-area branch's area, and a branch with no status or next change", async () => {
    const body = aServiceAreaBody();
    Reflect.deleteProperty(body, "liveStatus");
    body.hours = { regular: [], special: [], openNow: null, nextChange: null };
    auth.getWithSession.mockResolvedValue(json(body));
    const read = await readPreview(serviceArea, "en", guard);
    expect(read).toMatchObject({
      status: "found",
      value: {
        publicLocation: undefined,
        serviceArea: {
          summary: "Koramangala, about 5 km",
          localityNames: ["Koramangala"],
          approxRadiusKm: 5,
        },
        liveStatus: undefined,
        hours: { regular: [], special: [], openNow: null, nextChange: null },
      },
    });
  });

  it.each([
    ["a private address", { privateAddress: { line1: "2nd Cross" } }],
    ["a pincode", { pincode: "560034" }],
    [
      "a line 1 inside the location",
      { publicLocation: { lat: 1, lon: 2, addressText: "x", line1: "y" } },
    ],
    [
      "a landmark in a contact",
      { contacts: [{ kind: "PHONE", value: "+919876543210", isPrimary: true, landmark: "z" }] },
    ],
  ])("AC-c6, M3: refuses a body that holds %s, and logs only the paths", async (_, leak) => {
    auth.getWithSession.mockResolvedValue(json(aPublicBody(leak)));
    const heard = vi.fn();
    onUnreadable(heard);
    expect(await readPreview(shop(), "en", guard)).toEqual({ status: "unavailable" });
    onUnreadable(null);
    expect(heard).toHaveBeenCalledExactlyOnceWith("provider");
    const logged = JSON.stringify(warn.mock.calls);
    expect(logged).toContain("Branch preview held private fields");
    expect(logged).not.toMatch(/2nd Cross|560034|"y"|"z"/);
  });

  it("LOC-05: refuses a service-area branch's point, wherever it is", async () => {
    const body = aServiceAreaBody();
    body.serviceArea = { summary: "s", localityNames: [], centre: { lat: 12.9, lon: 77.6 } };
    auth.getWithSession.mockResolvedValue(json(body));
    expect(await readPreview(serviceArea, "en", guard)).toEqual({ status: "unavailable" });
    expect(privateFieldsOf(body, "SERVICE_AREA_ONLY")).toEqual([
      "serviceArea.centre.lat",
      "serviceArea.centre.lon",
    ]);
  });

  it("S-66: refuses a service-area branch's body labelled a shop, with an address", async () => {
    const body = aPublicBody({ locationType: "HYBRID" });
    auth.getWithSession.mockResolvedValue(json(body));
    expect(await readPreview(serviceArea, "en", guard)).toEqual({ status: "unavailable" });
    expect(warn).toHaveBeenCalledWith("Branch preview named another location type");
    expect(privateFieldsOf(body, "SERVICE_AREA_ONLY")).toEqual([
      "publicLocation",
      "publicLocation.lat",
      "publicLocation.lon",
    ]);
  });

  it("S-66: refuses a shop's body that says it is a service area", async () => {
    auth.getWithSession.mockResolvedValue(json(aServiceAreaBody()));
    expect(await readPreview(shop(), "en", guard)).toEqual({ status: "unavailable" });
  });

  it.each([
    ["serviceArea.centre.latitude", { serviceArea: { centre: { latitude: 1 } } }],
    ["contacts.0.AddressLine1", { contacts: [{ AddressLine1: "x" }] }],
    ["geometry", { geometry: {} }],
    ["serviceArea.LON", { serviceArea: { LON: 1 } }],
  ])("S-66: finds %s in a shop's body", (path, body) => {
    expect(privateFieldsOf(body, "STOREFRONT")).toEqual([path]);
  });

  it("finds nothing private in a shop's public body", () => {
    expect(privateFieldsOf(aPublicBody(), "STOREFRONT")).toEqual([]);
    expect(privateFieldsOf(null, "STOREFRONT")).toEqual([]);
  });

  it.each([
    ["not an object", null],
    ["no name", aPublicBody({ name: 1 })],
    ["a numeric Kannada name", aPublicBody({ nameKn: 1 })],
    ["a numeric business Kannada name", aPublicBody({ businessNameKn: 1 })],
    [
      "a point that isn't one",
      aPublicBody({ publicLocation: { lat: "1", lon: 2, addressText: null } }),
    ],
    ["an area without a summary", aPublicBody({ serviceArea: { localityNames: [] } })],
    [
      "an area's names of numbers",
      aPublicBody({ serviceArea: { summary: "s", localityNames: [1] } }),
    ],
    [
      "an area's radius of text",
      aPublicBody({ serviceArea: { summary: "s", localityNames: [], approxRadiusKm: "5" } }),
    ],
    ["no contacts", aPublicBody({ contacts: undefined })],
    [
      "a contact of another kind",
      aPublicBody({ contacts: [{ kind: "FAX", value: "1", isPrimary: true }] }),
    ],
    [
      "a contact's value of a number",
      aPublicBody({ contacts: [{ kind: "EMAIL", value: 1, isPrimary: true }] }),
    ],
    [
      "a contact without its primary flag",
      aPublicBody({ contacts: [{ kind: "EMAIL", value: "a@b.in" }] }),
    ],
    ["no hours", aPublicBody({ hours: null })],
    ["weekly hours that aren't a list", aPublicBody({ hours: { ...hours(), regular: {} } })],
    [
      "a weekly row without a day",
      aPublicBody({
        hours: { ...hours(), regular: [{ scheduleKind: "OPEN", opensAt: "a", closesAt: "b" }] },
      }),
    ],
    ["special hours that aren't a list", aPublicBody({ hours: { ...hours(), special: null } })],
    [
      "a special row without its kind",
      aPublicBody({
        hours: {
          ...hours(),
          special: [{ dateFrom: "a", dateTo: "b", opensAt: null, closesAt: null, note: null }],
        },
      }),
    ],
    [
      "a special row's numeric note",
      aPublicBody({
        hours: {
          ...hours(),
          special: [
            { dateFrom: "a", dateTo: "b", kind: "CLOSED", opensAt: null, closesAt: null, note: 1 },
          ],
        },
      }),
    ],
    ["open now of text", aPublicBody({ hours: { ...hours(), openNow: "yes" } })],
    [
      "a next change without its flag",
      aPublicBody({ hours: { ...hours(), nextChange: { at: "a" } } }),
    ],
    [
      "a live status without its expiry",
      aPublicBody({ liveStatus: { status: "BUSY", isCurrent: true, setAt: "a" } }),
    ],
  ])("warns of and refuses a preview with %s", async (_, body) => {
    auth.getWithSession.mockResolvedValue(json(body));
    expect(await readPreview(shop(), "en", guard)).toEqual({ status: "unavailable" });
    expect(warn).toHaveBeenCalledWith("Branch answer could not be read");
  });
});

function hours() {
  return aPublicBody().hours as Record<string, unknown>;
}
