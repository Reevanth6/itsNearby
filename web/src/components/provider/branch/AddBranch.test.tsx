import { act, fireEvent, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import NewBranchPage from "@/app/(console)/provider/b/[businessId]/branches/new/page";
import type { CallGuard } from "@/lib/auth";
import type {
  AddressQuestion,
  BranchOutcome,
  GeocodedAddress,
  NewBranch,
  ProviderBranch,
} from "@/lib/branches-api";
import { BRAND_NAME } from "@/lib/brand";
import type { ShopFixOutcome } from "@/lib/shop-fix";
import { aBusiness } from "../fixtures";
import { ProviderLocaleProvider } from "../ProviderLocale";
import { BusinessContext } from "../useProviderBusiness";
import { aProviderBranch } from "./branch-fixtures";
import { click, fixedAt, PERSON, signedIn, type } from "./branch-test-kit";

// ST-053 slice c1, "Add branch" (design §33.2, §33.10; AC-c1, AC-c2, AC-c3, AC-c4; S-56, S-58).

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
const router = vi.hoisted(() => ({ push: vi.fn(), refresh: vi.fn() }));
vi.mock("next/navigation", () => ({
  usePathname: () => "/provider/b/business-1/branches/new",
  useRouter: () => router,
}));
vi.mock("@/lib/provider-api", () => ({ saveLanguage: vi.fn(() => Promise.resolve(true)) }));
const api = vi.hoisted(() => ({
  createBranch:
    vi.fn<
      (branch: NewBranch, key: string, guard: CallGuard) => Promise<BranchOutcome<ProviderBranch>>
    >(),
  lookUpAddress:
    vi.fn<
      (question: AddressQuestion, guard: CallGuard) => Promise<BranchOutcome<GeocodedAddress>>
    >(),
}));
vi.mock("@/lib/branches-api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/branches-api")>()),
  ...api,
}));
const gps = vi.hoisted(() => ({ takeShopFix: vi.fn<() => Promise<ShopFixOutcome>>() }));
vi.mock("@/lib/shop-fix", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/shop-fix")>()),
  ...gps,
}));
// The customer site's search has its own tests; here it is a choice of one locality.
vi.mock("@/components/location/LocalitySearch", () => ({
  LocalitySearch: (props: { problem?: string; onChoose: (choice: unknown) => void }) => (
    <>
      <input
        aria-label="Locality search"
        aria-invalid={props.problem === undefined ? undefined : true}
        aria-describedby={props.problem === undefined ? undefined : "locality-error"}
      />
      {props.problem !== undefined && (
        <span id="locality-error" className="field-error">
          {props.problem}
        </span>
      )}
      <button
        type="button"
        onClick={() =>
          props.onChoose({ source: "LOCALITY", localityId: "loc-1", label: "Jayanagar" })
        }
      >
        Choose Jayanagar
      </button>
    </>
  ),
}));

const pageElement = (business = aBusiness()) => (
  <ProviderLocaleProvider>
    <BusinessContext.Provider
      value={{ business, replace: vi.fn(), reload: vi.fn(), refresh: vi.fn() }}
    >
      <NewBranchPage />
    </BusinessContext.Provider>
  </ProviderLocaleProvider>
);

async function renderPage(business = aBusiness()) {
  return act(async () => render(pageElement(business)));
}

async function fillShop() {
  type("Branch name", " Jayanagar ");
  type("Shop or door number, building and street", "12, 4th Block");
  type("Landmark (optional)", "Near the temple");
  type("Pincode", "560011");
  await click("Choose Jayanagar");
}

const fixed = (accuracyM: number) => fixedAt(12.971_598_7, 77.594_562_3, accuracyM);
const geocoded = (confidence: number, lookupsLeft: number | null = 5) => ({
  status: "found" as const,
  value: { point: { lat: 12.93, lon: 77.58 }, confidence, lookupsLeft },
});

beforeEach(() => {
  auth.session = signedIn();
  router.push.mockReset();
  api.createBranch.mockReset().mockResolvedValue({ status: "found", value: aProviderBranch() });
  api.lookUpAddress.mockReset();
  gps.takeShopFix.mockReset();
});

describe("AddBranch", () => {
  it("S-57: is not found for someone who may not add branches", async () => {
    await renderPage(aBusiness({ permissions: ["branch.profile.edit"] }));
    expect(
      screen.getByText("We can't find this page, or you don't have access to it."),
    ).toBeVisible();
    expect(screen.queryByLabelText("Branch name")).toBeNull();
  });

  it("AC-c2: adds a shop from the GPS fix taken on the tap, at full precision", async () => {
    gps.takeShopFix.mockResolvedValue(fixed(12));
    await renderPage();
    expect(document.title).toBe(`Add branch – Meera Tailors – ${BRAND_NAME}`);
    await fillShop();
    expect(gps.takeShopFix).not.toHaveBeenCalled();
    await click("I'm at this branch now – use my location");
    expect(screen.getByText("Accurate to about 12 m")).toBeVisible();
    await click("Add branch");
    expect(api.createBranch).toHaveBeenCalledWith(
      {
        businessId: "business-1",
        name: "Jayanagar",
        nameKn: null,
        locationType: "STOREFRONT",
        publicLocation: {
          source: "OWNER_GPS",
          addressText: "12, 4th Block, Near the temple",
          lat: 12.971_598_7,
          lon: 77.594_562_3,
          accuracyM: 12,
        },
        localityId: "loc-1",
        pincode: "560011",
      },
      expect.any(String),
      PERSON,
    );
    expect(router.push).toHaveBeenCalledWith("/provider/b/business-1/branches/branch-1");
  });

  it("adds one branch for two quick taps", async () => {
    gps.takeShopFix.mockResolvedValue(fixed(12));
    await renderPage();
    await fillShop();
    await click("I'm at this branch now – use my location");
    const add = screen.getByRole("button", { name: "Add branch" });
    await act(async () => {
      fireEvent.click(add);
      fireEvent.click(add);
    });
    expect(api.createBranch).toHaveBeenCalledOnce();
  });

  it("S-56: a fix that arrives after another person signed in is dropped", async () => {
    let answer: (outcome: ShopFixOutcome) => void = () => {};
    gps.takeShopFix.mockImplementation(() => new Promise((resolve) => (answer = resolve)));
    const view = await renderPage();
    await fillShop();
    await click("I'm at this branch now – use my location");
    // Another person signs in while the phone looks for the fix: the page starts again for them.
    auth.session = signedIn("en", "user-2");
    await act(async () => view.rerender(pageElement()));
    await act(async () => answer(fixed(12)));
    expect(screen.getByLabelText("Branch name")).toHaveValue("");
    expect(screen.queryByText("Accurate to about 12 m")).toBeNull();
    expect(api.createBranch).not.toHaveBeenCalled();
  });

  it("AC-c2: a fix worse than 100 m says to move closer and keeps nothing to save", async () => {
    gps.takeShopFix.mockResolvedValue(fixed(101));
    await renderPage();
    await fillShop();
    await click("I'm at this branch now – use my location");
    expect(screen.getByRole("alert")).toHaveTextContent(
      "Move closer to the entrance and try again.",
    );
    await click("Add branch");
    expect(screen.getByRole("alert")).toHaveTextContent(
      "Use your location or find the address before saving.",
    );
    expect(api.createBranch).not.toHaveBeenCalled();
  });

  it("a blocked or failed fix offers the address instead, which takes the focus", async () => {
    gps.takeShopFix.mockResolvedValueOnce({ status: "blocked" });
    await renderPage();
    await click("I'm at this branch now – use my location");
    expect(screen.getByRole("alert")).toHaveTextContent(
      "Location is blocked in your browser. Use your address instead.",
    );
    await click("Use my address instead");
    expect(screen.getByRole("button", { name: "Find this address" })).toHaveFocus();
    gps.takeShopFix.mockResolvedValueOnce({ status: "failed" });
    await click("I'm at this branch now – use my location");
    expect(screen.getByRole("alert")).toHaveTextContent("We couldn't find your location.");
  });

  it("m6: a second tap while a fix is on its way asks nothing more", async () => {
    let answer: (outcome: ShopFixOutcome) => void = () => {};
    gps.takeShopFix.mockImplementation(() => new Promise((resolve) => (answer = resolve)));
    await renderPage();
    const button = screen.getByRole("button", { name: "I'm at this branch now – use my location" });
    await act(async () => {
      fireEvent.click(button);
      fireEvent.click(button);
    });
    expect(gps.takeShopFix).toHaveBeenCalledOnce();
    expect(screen.getByRole("status")).toHaveTextContent("Finding your location…");
    await act(async () => answer(fixed(20)));
    expect(screen.getByText("Accurate to about 20 m")).toBeVisible();
  });

  it("AC-c3: adds a shop from its address, looked up and confirmed, with checks left", async () => {
    api.lookUpAddress.mockResolvedValue(geocoded(0.8, 19));
    await renderPage();
    await fillShop();
    await click("Find this address");
    expect(api.lookUpAddress).toHaveBeenCalledWith(
      {
        line1: "12, 4th Block",
        landmark: "Near the temple",
        localityId: "loc-1",
        pincode: "560011",
      },
      PERSON,
    );
    expect(screen.getByRole("heading", { name: "Confirm this branch's location" })).toBeVisible();
    expect(screen.getByText(/We found 12, 4th Block, Near the temple\./)).toBeVisible();
    expect(screen.getByText("19 address checks left today")).toBeVisible();
    await click("Add branch");
    expect(api.createBranch.mock.calls[0]![0]).toHaveProperty("publicLocation", {
      source: "GEOCODED_ADDRESS",
      addressText: "12, 4th Block, Near the temple",
    });
  });

  it("drops a look-up when the address changes; hides a count the API didn't send", async () => {
    api.lookUpAddress.mockResolvedValue(geocoded(0.8, null));
    await renderPage();
    await fillShop();
    await click("Find this address");
    expect(screen.queryByText(/address checks left today/)).toBeNull();
    type("Pincode", "560012");
    expect(screen.queryByRole("heading", { name: "Confirm this branch's location" })).toBeNull();
    await click("Add branch");
    expect(api.createBranch).not.toHaveBeenCalled();
  });

  it("asks for GPS when the look-up found only the locality", async () => {
    api.lookUpAddress.mockResolvedValue(geocoded(0));
    await renderPage();
    await fillShop();
    await click("Find this address");
    expect(screen.getByText(/We could find only the locality/)).toBeVisible();
    await click("Add branch");
    expect(api.createBranch).not.toHaveBeenCalled();
  });

  it.each([
    [{ status: "rate-limited", retryAfterSeconds: null }, "You've used today's address checks."],
    [{ status: "lookup-down" }, "Addresses can't be checked right now."],
  ] as const)("AC-c3: a refused look-up says why (%o)", async (refusal, line) => {
    api.lookUpAddress.mockResolvedValue(refusal);
    await renderPage();
    await fillShop();
    await click("Find this address");
    expect(screen.getByRole("alert")).toHaveTextContent(line);
  });

  it("U51: shows each problem under its field, focuses the first, and sends nothing", async () => {
    await renderPage();
    await click("Find this address");
    expect(screen.getByLabelText("Branch name")).toHaveFocus();
    expect(screen.getByText("Use 2 to 120 characters.")).toBeVisible();
    expect(screen.getByText("Enter the shop or door number, building and street.")).toBeVisible();
    expect(screen.getByLabelText("Locality search")).toHaveAttribute("aria-invalid", "true");
    expect(screen.getByLabelText("Locality search")).toHaveAccessibleDescription(
      "Type your area, then choose it from the list.",
    );
    gps.takeShopFix.mockResolvedValue(fixed(5));
    await click("I'm at this branch now – use my location");
    await click("Add branch");
    expect(api.lookUpAddress).not.toHaveBeenCalled();
    expect(api.createBranch).not.toHaveBeenCalled();
  });

  it.each([
    ["coverage_outside_service_region", "Outside Bengaluru service area"],
    ["branch_limit_reached", "This business has as many branches as it can."],
    ["location_accuracy_too_low", "Move closer to the entrance and try again."],
  ])("AC-c4: says the API's %s beside the button", async (code, line) => {
    gps.takeShopFix.mockResolvedValue(fixed(12));
    api.createBranch.mockResolvedValue({ status: "refused", code });
    await renderPage();
    await fillShop();
    await click("I'm at this branch now – use my location");
    await click("Add branch");
    expect(screen.getByRole("alert")).toHaveTextContent(line);
    expect(router.push).not.toHaveBeenCalled();
  });

  it("puts the API's field errors under their fields, and retries with the same key", async () => {
    gps.takeShopFix.mockResolvedValue(fixed(12));
    api.createBranch.mockResolvedValue({
      status: "invalid",
      fields: [{ field: "name", code: "contact_details_not_allowed" }],
    });
    await renderPage();
    await fillShop();
    await click("I'm at this branch now – use my location");
    await click("Add branch");
    expect(screen.getByLabelText("Branch name")).toHaveFocus();
    expect(screen.getByText(/Remove phone numbers/)).toBeVisible();
    await click("Add branch");
    const keys = api.createBranch.mock.calls.map((call) => call[1]);
    expect(keys[1]).toBe(keys[0]);
    gps.takeShopFix.mockResolvedValue(fixed(9));
    await click("I'm at this branch now – use my location");
    await click("Add branch");
    expect(api.createBranch.mock.calls[2]![1]).not.toBe(keys[0]);
  });

  it("S-61: a private address typed for a service area never becomes the shop's", async () => {
    await renderPage();
    fireEvent.click(screen.getByLabelText("Service at the customer's place"));
    type("House or flat number, building and street", "2nd Cross, my home");
    fireEvent.click(screen.getByLabelText("Shop – customers visit"));
    expect(screen.getByLabelText("Shop or door number, building and street")).toHaveValue("");
    fireEvent.click(screen.getByLabelText("Service at the customer's place"));
    expect(screen.getByLabelText("House or flat number, building and street")).toHaveValue(
      "2nd Cross, my home",
    );
  });

  it("S-58: adds a service-area branch by its private address: no look-up, no point", async () => {
    await renderPage();
    fireEvent.click(screen.getByLabelText("Service at the customer's place"));
    expect(screen.getByText("Private – never shown to customers")).toBeVisible();
    expect(screen.queryByRole("button", { name: "Find this address" })).toBeNull();
    type("Branch name", "Ravi Plumbing");
    type("Branch name in Kannada (optional)", " ರವಿ ");
    type("House or flat number, building and street", "2nd Cross");
    type("Floor, block or more (optional)", "Flat 4");
    type("Pincode", "560034");
    await click("Choose Jayanagar");
    await click("Add branch");
    expect(api.lookUpAddress).not.toHaveBeenCalled();
    const sent = api.createBranch.mock.calls[0]![0];
    expect(sent).toEqual({
      businessId: "business-1",
      name: "Ravi Plumbing",
      nameKn: "ರವಿ",
      locationType: "SERVICE_AREA_ONLY",
      privateAddress: { line1: "2nd Cross", line2: "Flat 4", landmark: null, pincode: "560034" },
      localityId: "loc-1",
    });
    expect(JSON.stringify(sent)).not.toMatch(/"lat"|"lon"/);
  });

  it("says why a service-area branch wasn't added, and checks its fields first", async () => {
    api.createBranch.mockResolvedValue({ status: "unavailable" });
    await renderPage();
    fireEvent.click(screen.getByLabelText("Service at the customer's place"));
    await click("Add branch");
    expect(api.createBranch).not.toHaveBeenCalled();
    const home = screen.getByLabelText("House or flat number, building and street");
    expect(home).toHaveAccessibleDescription(
      "Enter the house or flat number, building and street.",
    );
    fireEvent.click(screen.getByLabelText("Shop – customers visit"));
    expect(screen.getByText("Enter the shop or door number, building and street.")).toBeVisible();
    fireEvent.click(screen.getByLabelText("Service at the customer's place"));
    type("Branch name", "Ravi Plumbing");
    type("House or flat number, building and street", "2nd Cross");
    type("Pincode", "560034");
    await click("Choose Jayanagar");
    await click("Add branch");
    expect(screen.getByRole("alert")).toHaveTextContent(/connection/i);
  });

  it("lets the locality be changed once chosen", async () => {
    await renderPage();
    await click("Choose Jayanagar");
    expect(screen.getByText("Locality: Jayanagar")).toBeVisible();
    await click("Change locality");
    expect(screen.getByRole("button", { name: "Choose Jayanagar" })).toBeVisible();
    await click("Choose Jayanagar");
    expect(screen.getByText("Locality: Jayanagar")).toBeVisible();
  });

  it("AC-c11: says the location buttons and the accuracy in Kannada", async () => {
    auth.session = signedIn("kn");
    gps.takeShopFix.mockResolvedValue(fixed(12));
    await renderPage();
    await click("ನಾನು ಈಗ ನನ್ನ ಅಂಗಡಿಯಲ್ಲಿದ್ದೇನೆ – ನನ್ನ ಸ್ಥಳ ಬಳಸಿ");
    expect(screen.getByText("ಸುಮಾರು 12 ಮೀ. ನಿಖರತೆ")).toBeVisible();
    expect(screen.getByLabelText("ಗ್ರಾಹಕರ ಸ್ಥಳಕ್ಕೆ ಸೇವೆ")).toBeVisible();
  });
});

it("has no form while the business is suspended (ST-081, J04)", async () => {
  await act(async () => render(pageElement(aBusiness({ operationalStatus: "SUSPENDED" }))));
  expect(screen.getByText("It can't be changed while it is suspended.")).toBeVisible();
  expect(screen.queryByRole("textbox")).toBeNull();
});
