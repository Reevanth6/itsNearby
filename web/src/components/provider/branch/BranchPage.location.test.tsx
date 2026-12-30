import { act, fireEvent, render, screen, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import BranchDetailsPage from "@/app/(console)/provider/b/[businessId]/branches/[branchId]/page";
import type { CallGuard } from "@/lib/auth";
import type {
  AddressQuestion,
  BranchChanges,
  BranchOutcome,
  GeocodedAddress,
  ProviderBranch,
} from "@/lib/branches-api";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import type { ShopFixOutcome } from "@/lib/shop-fix";
import { aBranch, aBusiness } from "../fixtures";
import { ProviderLocaleProvider } from "../ProviderLocale";
import { BusinessContext } from "../useProviderBusiness";
import { aProviderBranch } from "./branch-fixtures";
import {
  click,
  fixedAt,
  found,
  PERSON,
  section,
  serviceArea,
  signedIn,
  type,
} from "./branch-test-kit";

// ST-053 slice c1, SCR-WP-06 (design §33.3, §33.10; AC-c3, AC-c4, AC-c10; architect m8, M4;
// security S-56, S-58): a branch's location and private address. BranchPage.test.tsx has the rest.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
const route = vi.hoisted(() => ({ params: { branchId: "branch-1" }, push: vi.fn() }));
vi.mock("next/navigation", () => ({
  useParams: () => route.params,
  usePathname: () => "/provider/b/business-1/branches/branch-1",
  useRouter: () => ({ push: route.push }),
}));
const list = vi.hoisted(() => ({
  readBusinessBranches:
    vi.fn<(id: string, locale: string) => Promise<ProviderOutcome<BranchSummary[]>>>(),
  saveLanguage: vi.fn(() => Promise.resolve(true)),
}));
vi.mock("@/lib/provider-api", () => list);
const api = vi.hoisted(() => ({
  readBranch: vi.fn<(id: string, guard: CallGuard) => Promise<BranchOutcome<ProviderBranch>>>(),
  updateBranch:
    vi.fn<
      (
        branch: { id: string; version: number },
        changes: BranchChanges,
        guard: CallGuard,
      ) => Promise<BranchOutcome<ProviderBranch>>
    >(),
  lookUpAddress:
    vi.fn<
      (question: AddressQuestion, guard: CallGuard) => Promise<BranchOutcome<GeocodedAddress>>
    >(),
}));
// The preview reads on its own (BranchPage.preview.test.tsx); here it never answers.
vi.mock("@/lib/branch-preview-api", () => ({ readPreview: () => new Promise(() => {}) }));
vi.mock("@/lib/branches-api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/branches-api")>()),
  ...api,
}));
const gps = vi.hoisted(() => ({ takeShopFix: vi.fn<() => Promise<ShopFixOutcome>>() }));
vi.mock("@/lib/shop-fix", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/shop-fix")>()),
  ...gps,
}));
vi.mock("@/components/location/LocalitySearch", () => ({
  LocalitySearch: (props: { onChoose: (choice: unknown) => void }) => (
    <button
      type="button"
      onClick={() =>
        props.onChoose({ source: "LOCALITY", localityId: "loc-2", label: "Koramangala" })
      }
    >
      Choose Koramangala
    </button>
  ),
}));

const page = () => (
  <ProviderLocaleProvider>
    <BusinessContext.Provider
      value={{ business: aBusiness(), replace: vi.fn(), reload: vi.fn(), refresh: vi.fn() }}
    >
      <BranchDetailsPage />
    </BusinessContext.Provider>
  </ProviderLocaleProvider>
);

async function renderPage(
  branch: ProviderBranch | BranchOutcome<ProviderBranch> = aProviderBranch(),
) {
  api.readBranch.mockResolvedValue(
    "status" in branch && !("id" in branch) ? branch : found(branch as ProviderBranch),
  );
  return act(async () => render(page()));
}

const fixed = (accuracyM: number) => fixedAt(12.931_234_5, 77.581_234_5, accuracyM);

beforeEach(() => {
  auth.session = signedIn();
  route.params = { branchId: "branch-1" };
  route.push.mockReset();
  list.readBusinessBranches.mockReset().mockResolvedValue({ status: "found", value: [aBranch()] });
  api.readBranch.mockReset();
  api.updateBranch
    .mockReset()
    .mockImplementation(async (branch) => found(aProviderBranch({ version: branch.version + 1 })));
  api.lookUpAddress.mockReset();
  gps.takeShopFix.mockReset();
});

describe("the location", () => {
  afterEach(() => {
    window.location.hash = "";
  });

  it('takes the focus when the overview\'s "confirm its location" led here', async () => {
    window.location.hash = "#branch-location";
    await renderPage();
    expect(screen.getByRole("heading", { name: "Location" })).toHaveFocus();
  });

  it("leaves the focus alone otherwise", async () => {
    await renderPage();
    expect(document.body).toHaveFocus();
  });

  it("shows what customers see now: the address, approximate until GPS", async () => {
    await renderPage();
    expect(screen.getByText("Saved location: 12, 4th Block")).toBeVisible();
    expect(screen.getByText(/customers see distances as approximate/)).toBeVisible();
    expect(screen.getByText("Locality: Jayanagar")).toBeVisible();
  });

  it("says when there is no location yet", async () => {
    await renderPage(
      aProviderBranch({ publicLocation: null, isLocationApproximate: false, locality: null }),
    );
    expect(screen.getByText("No location saved yet.")).toBeVisible();
  });

  it("AC-c10: says a location waits for our team, with the address waiting", async () => {
    await renderPage(
      aProviderBranch({
        status: "PUBLISHED",
        locationReview: { reason: "MOVED_FAR", pending: { addressText: "40, 9th Block" } },
      }),
    );
    expect(within(section("Location")).getByRole("note")).toHaveTextContent(
      "Waiting for our team to check this location. Customers still see the previous location.",
    );
    expect(screen.getByText("Waiting to be checked: 40, 9th Block")).toBeVisible();
    expect(screen.getByText("Saved location: 12, 4th Block")).toBeVisible();
  });

  it("AC-c10: a draft's flagged location waits with no pending address", async () => {
    await renderPage(
      aProviderBranch({ locationReview: { reason: "GPS_UNCHECKED", pending: null } }),
    );
    const note = within(section("Location")).getByRole("note");
    expect(within(note).getAllByRole("paragraph")).toHaveLength(1);
    // BUG-028: a draft was never shown, so no earlier location is spoken of.
    expect(note).toHaveTextContent(
      "Waiting for our team to check this location. You can publish the branch after that.",
    );
  });

  it("AC-c2, m7: saves the fix with the address, shows the answer, drops the point", async () => {
    gps.takeShopFix.mockResolvedValue(fixed(8));
    api.updateBranch.mockResolvedValue(
      found(
        aProviderBranch({
          version: 4,
          publicLocation: { lat: 12.9312, lon: 77.5812, addressText: "12, 4th Block" },
          isLocationApproximate: false,
          locationSource: "OWNER_GPS",
        }),
      ),
    );
    await renderPage();
    await click("I'm at this branch now – use my location");
    await click("Save location");
    expect(api.updateBranch).toHaveBeenCalledWith(
      { id: "branch-1", version: 3 },
      {
        publicLocation: {
          source: "OWNER_GPS",
          addressText: "12, 4th Block",
          lat: 12.931_234_5,
          lon: 77.581_234_5,
          accuracyM: 8,
        },
        localityId: "loc-1",
        pincode: "560011",
      },
      PERSON,
    );
    expect(screen.queryByText(/customers see distances as approximate/)).toBeNull();
    expect(within(section("Location")).getAllByRole("status")[1]).toHaveTextContent("Saved");
    await click("Save location");
    expect(screen.getByRole("alert")).toHaveTextContent("Use your location or find the address");
    expect(api.updateBranch).toHaveBeenCalledOnce();
  });

  it("S-56: another person signing in mid-fix reads afresh and drops the fix", async () => {
    let answer: (outcome: ShopFixOutcome) => void = () => {};
    gps.takeShopFix.mockImplementation(() => new Promise((resolve) => (answer = resolve)));
    const view = await renderPage();
    await click("I'm at this branch now – use my location");
    auth.session = signedIn("en", "user-2");
    await act(async () => view.rerender(page()));
    expect(api.readBranch).toHaveBeenLastCalledWith(
      "branch-1",
      expect.objectContaining({ userId: "user-2" }),
    );
    await act(async () => answer(fixed(8)));
    await click("Save location");
    expect(api.updateBranch).not.toHaveBeenCalled();
    expect(screen.getByRole("alert")).toHaveTextContent("Use your location or find the address");
  });

  it("S-56: a fix that arrives after the page went is dropped, and nothing is sent", async () => {
    let answer: (outcome: ShopFixOutcome) => void = () => {};
    gps.takeShopFix.mockImplementation(() => new Promise((resolve) => (answer = resolve)));
    const view = await renderPage();
    await click("I'm at this branch now – use my location");
    view.unmount();
    await act(async () => answer(fixed(8)));
    expect(api.updateBranch).not.toHaveBeenCalled();
  });

  it("M4: counts the checks left down by each location save, never below none", async () => {
    api.lookUpAddress.mockResolvedValueOnce({
      status: "found",
      value: { point: { lat: 12.93, lon: 77.58 }, confidence: 0.9, lookupsLeft: 1 },
    });
    await renderPage();
    type("Landmark (optional)", "Near the park");
    await click("Find this address");
    expect(screen.getByText("1 address checks left today")).toBeVisible();
    await click("Save location");
    expect(api.updateBranch.mock.calls[0]![1]).toHaveProperty("publicLocation", {
      source: "GEOCODED_ADDRESS",
      addressText: "12, 4th Block, Near the park",
    });
    expect(screen.getByText("0 address checks left today")).toBeVisible();
    gps.takeShopFix.mockResolvedValue(fixed(8));
    await click("I'm at this branch now – use my location");
    await click("Save location");
    expect(screen.getByText("0 address checks left today")).toBeVisible();
  });

  it.each([
    ["coverage_outside_service_region", "Outside Bengaluru service area"],
    ["location_accuracy_too_low", "Move closer to the entrance and try again."],
  ])("AC-c4: says the API's %s", async (code, line) => {
    gps.takeShopFix.mockResolvedValue(fixed(8));
    api.updateBranch.mockResolvedValue({ status: "refused", code });
    await renderPage();
    await click("I'm at this branch now – use my location");
    await click("Save location");
    expect(within(section("Location")).getByRole("alert")).toHaveTextContent(line);
  });

  it("sends nothing when Enter is pressed in an address field", async () => {
    await renderPage();
    const form = screen.getByLabelText("Pincode").closest("form")!;
    await act(async () => fireEvent.submit(form));
    expect(api.updateBranch).not.toHaveBeenCalled();
  });

  it("puts the API's address error under line 1", async () => {
    gps.takeShopFix.mockResolvedValue(fixed(8));
    api.updateBranch.mockResolvedValue({
      status: "invalid",
      fields: [{ field: "publicLocation.addressText", code: "contact_details_not_allowed" }],
    });
    await renderPage();
    await click("I'm at this branch now – use my location");
    await click("Save location");
    expect(screen.getByLabelText("Shop or door number, building and street")).toHaveFocus();
  });

  it("moves the shop to another locality with its new pincode", async () => {
    gps.takeShopFix.mockResolvedValue(fixed(8));
    await renderPage(aProviderBranch({ locationType: "HYBRID" }));
    await click("Change locality");
    await click("Choose Koramangala", section("Location"));
    type("Pincode", "560034");
    await click("I'm at this branch now – use my location");
    await click("Save location");
    expect(api.updateBranch.mock.calls[0]![1]).toMatchObject({
      localityId: "loc-2",
      pincode: "560034",
    });
  });
});

describe("the private address", () => {
  it("S-58: shows it private, and saves it with no look-up and no point", async () => {
    await renderPage(serviceArea());
    const headings = screen.getAllByRole("heading", { level: 2 }).map((h) => h.textContent);
    expect(headings).toEqual([
      "Name",
      "Type",
      "Your address",
      "Areas you serve",
      "Contacts",
      "Before you publish",
      "What customers will see",
      "Hide or archive",
    ]);
    expect(screen.getByText("Private – never shown to customers")).toBeVisible();
    expect(screen.getByLabelText("House or flat number, building and street")).toHaveValue(
      "2nd Cross",
    );
    const save = within(section("Your address")).getByRole("button", { name: "Save" });
    expect(save).toBeDisabled();
    type("Landmark (optional)", "Near the park");
    await act(async () => fireEvent.click(save));
    expect(api.lookUpAddress).not.toHaveBeenCalled();
    const [, changes] = api.updateBranch.mock.calls[0]!;
    expect(changes).toEqual({
      privateAddress: {
        line1: "2nd Cross",
        line2: null,
        landmark: "Near the park",
        pincode: "560034",
      },
      localityId: "loc-1",
    });
    expect(JSON.stringify(changes)).not.toMatch(/"lat"|"lon"/);
  });

  it("shows its problems and why a save did nothing", async () => {
    api.updateBranch.mockResolvedValue({ status: "unavailable" });
    await renderPage(serviceArea());
    type("Pincode", "12");
    await click("Save", section("Your address"));
    expect(screen.getByLabelText("Pincode")).toHaveFocus();
    expect(api.updateBranch).not.toHaveBeenCalled();
    type("Pincode", "560035");
    const line1 = "House or flat number, building and street";
    type(line1, " ");
    await click("Save", section("Your address"));
    expect(screen.getByLabelText(line1)).toHaveAccessibleDescription(
      "Enter the house or flat number, building and street.",
    );
    type(line1, "3rd Cross");
    await click("Save", section("Your address"));
    expect(within(section("Your address")).getByRole("alert")).toHaveTextContent(/connection/i);
  });
});

describe("a refused location save", () => {
  it("is cleared by the reload it offers", async () => {
    gps.takeShopFix.mockResolvedValue(fixed(8));
    api.updateBranch.mockResolvedValue({ status: "conflict" });
    await renderPage();
    await click("I'm at this branch now – use my location");
    await click("Save location");
    await click("Reload the latest (your unsaved changes will be lost)");
    expect(within(section("Location")).queryByRole("alert")).toBeNull();
  });
});
