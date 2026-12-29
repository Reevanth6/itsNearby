import { act, cleanup, render, screen, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import BranchDetailsPage from "@/app/(console)/provider/b/[businessId]/branches/[branchId]/page";
import type { CallGuard } from "@/lib/auth";
import type { AreaInput, ServiceAreasAnswer } from "@/lib/branch-settings-api";
import type { BranchChanges, BranchOutcome, ProviderBranch, ServiceArea } from "@/lib/branches-api";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import { fieldErrors } from "@/test/field-errors";
import { aBranch, aBusiness } from "../fixtures";
import { ProviderLocaleProvider } from "../ProviderLocale";
import { BusinessContext } from "../useProviderBusiness";
import { aProviderBranch } from "./branch-fixtures";
import {
  click,
  found,
  PERSON,
  section,
  serviceArea,
  signedIn,
  standInForDialogs,
  type,
} from "./branch-test-kit";

// ST-053 slice c2, the service area (AC-c5; design §33.3, §33.10 item 6; architect M1, m1):
// a distance, localities, or both; a drawn area kept until the owner confirms replacing it.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
vi.mock("next/navigation", () => ({
  useParams: () => ({ branchId: "branch-1" }),
  usePathname: () => "/provider/b/business-1/branches/branch-1",
  useRouter: () => ({ push: vi.fn() }),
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
}));
vi.mock("@/lib/branches-api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/branches-api")>()),
  ...api,
}));
const settings = vi.hoisted(() => ({
  setServiceAreas:
    vi.fn<
      (
        branch: { id: string; version: number },
        areas: AreaInput[],
        guard: CallGuard,
      ) => Promise<BranchOutcome<ServiceAreasAnswer>>
    >(),
}));
vi.mock("@/lib/branch-settings-api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/branch-settings-api")>()),
  ...settings,
}));
vi.mock("@/lib/branch-preview-api", () => ({ readPreview: () => new Promise(() => {}) }));
vi.mock("@/components/location/LocalitySearch", () => ({
  // As the real one: its box is marked invalid with what the form says is wrong (c1).
  LocalitySearch: (props: { onChoose: (choice: unknown) => void; problem?: string }) => (
    <>
      <input
        aria-label="Search for a locality"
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
          props.onChoose({ source: "LOCALITY", localityId: "loc-2", label: "Koramangala" })
        }
      >
        Choose Koramangala
      </button>
    </>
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

async function renderPage(branch: ProviderBranch) {
  api.readBranch.mockResolvedValue(found(branch));
  return act(async () => render(page()));
}

const radius = (km: number, around: ServiceArea["aroundLocality"] = null): ServiceArea => ({
  kind: "RADIUS",
  radiusKm: km,
  localityIds: null,
  aroundLocalityId: around?.id ?? null,
  aroundLocality: around,
});
const drawn: ServiceArea = {
  kind: "POLYGON",
  radiusKm: null,
  localityIds: null,
  aroundLocalityId: null,
};
const jayanagar = { id: "loc-1", name: "Jayanagar", nameKn: "ಜಯನಗರ" };
const area = () => section("Areas you serve");
const distance = () => within(area()).getByLabelText("Distance around your locality (km)");
let dropDialogs: () => void;

beforeEach(() => {
  auth.session = signedIn();
  dropDialogs = standInForDialogs();
  list.readBusinessBranches.mockReset().mockResolvedValue({ status: "found", value: [aBranch()] });
  api.readBranch.mockReset();
  api.updateBranch
    .mockReset()
    .mockImplementation(async (branch) => found(aProviderBranch({ version: branch.version + 1 })));
  settings.setServiceAreas.mockReset().mockImplementation(async (branch, areas) => ({
    status: "found",
    value: {
      areas: areas.map((sent) => ({ ...radius(0), ...sent }) as ServiceArea),
      isTrimmed: false,
      version: branch.version + 1,
    },
  }));
});

afterEach(() => {
  // A sheet still open closes as the page unmounts, so the stand-ins go after it.
  cleanup();
  dropDialogs();
});

describe("the service area", () => {
  const listing: ServiceArea = {
    kind: "LOCALITIES",
    radiusKm: null,
    localityIds: ["loc-9"],
    aroundLocalityId: null,
    localities: [{ id: "loc-9", name: "Indiranagar", nameKn: null }],
  };
  it("AC-c5: says what customers see now, with no address", async () => {
    await renderPage(aProviderBranch({ ...serviceArea(), serviceAreas: [radius(5, jayanagar)] }));
    expect(within(area()).getByText("About 5 km around Jayanagar")).toBeVisible();
    expect(distance()).toHaveValue("5");
    expect(distance()).toHaveAccessibleDescription("From 2 to 25 km.");
    expect(within(area()).queryByText(/2nd Cross/)).toBeNull();
  });

  it.each([
    ["in Kannada", jayanagar, "ಜಯನಗರ ಸುತ್ತ ಸುಮಾರು 5 ಕಿ.ಮೀ."],
    [
      "in English when it has no Kannada name",
      { ...jayanagar, nameKn: null },
      "Jayanagar ಸುತ್ತ ಸುಮಾರು 5 ಕಿ.ಮೀ.",
    ],
  ])("names the centre %s on a Kannada page", async (_, around, says) => {
    auth.session = signedIn("kn");
    await renderPage(aProviderBranch({ ...serviceArea(), serviceAreas: [radius(5, around)] }));
    expect(screen.getByText(says)).toBeVisible();
  });

  it.each([
    ["no names", radius(4), "About 4 km around your locality"],
    [
      "a centre named in English only",
      radius(4, { ...jayanagar, nameKn: null }),
      "About 4 km around Jayanagar",
    ],
  ])("with %s, says the distance", async (_, saved, says) => {
    await renderPage(aProviderBranch({ locationType: "HYBRID", serviceAreas: [saved] }));
    expect(within(area()).getByText(says)).toBeVisible();
    // A hybrid's radius may be 1 km: its shop is public anyway (DB-02.2).
    expect(distance()).toHaveAccessibleDescription(/^From 1 to 25 km/);
  });

  it("BUG-025: says none is set, and offers a distance but no localities", async () => {
    await renderPage(aProviderBranch({ ...serviceArea(), version: 4 }));
    expect(within(area()).getByText("No areas set yet.")).toBeVisible();
    expect(area()).toHaveTextContent("Customers see your locality and this distance");
    expect(within(area()).queryByRole("group", { name: "Localities you serve" })).toBeNull();
    expect(within(area()).queryByLabelText("Search for a locality")).toBeNull();
    type("Distance around your locality (km)", "6");
    await click("Save", area());
    expect(settings.setServiceAreas.mock.calls[0]![1]).toEqual([{ kind: "RADIUS", radiusKm: 6 }]);
  });

  it("saves a radius with the localities it lists, at the page's version", async () => {
    await renderPage(aProviderBranch({ ...serviceArea(), version: 4, serviceAreas: [listing] }));
    expect(area()).toHaveTextContent("Customers see these localities and the distance");
    expect(distance()).toHaveAccessibleDescription(/Leave it empty to list localities only/);
    type("Distance around your locality (km)", "6");
    await click("Choose Koramangala", area());
    await click("Choose Koramangala", area());
    expect(
      within(area())
        .getAllByRole("listitem")
        .map((item) => item.textContent),
    ).toEqual(["Indiranagar ×", "Koramangala ×"]);
    await click("Save", area());
    expect(settings.setServiceAreas).toHaveBeenCalledWith(
      { id: "branch-1", version: 4 },
      [
        { kind: "RADIUS", radiusKm: 6 },
        { kind: "LOCALITIES", localityIds: ["loc-9", "loc-2"] },
      ],
      PERSON,
    );
    expect(within(area()).getByRole("status")).toHaveTextContent("Saved");
    expect(within(area()).getByText("About 6 km around your locality")).toBeVisible();
    // m1: the next section's save sends the version the area's save answered.
    type("Branch name", "Jayanagar East");
    await click("Save", section("Name"));
    expect(api.updateBranch.mock.calls[0]![0]).toEqual({ id: "branch-1", version: 5 });
  });

  it("removes a locality, and names one the API sent unnamed", async () => {
    const listed: ServiceArea = {
      kind: "LOCALITIES",
      radiusKm: null,
      localityIds: ["loc-2", "loc-3"],
      aroundLocalityId: null,
      localities: [{ id: "loc-2", name: "Koramangala", nameKn: null }],
    };
    await renderPage(aProviderBranch({ ...serviceArea(), serviceAreas: [listed] }));
    expect(within(area()).getByText(/A locality you chose/)).toBeVisible();
    await click("Remove Koramangala", area());
    await click("Save", area());
    expect(settings.setServiceAreas.mock.calls[0]![1]).toEqual([
      { kind: "LOCALITIES", localityIds: ["loc-3"] },
    ]);
  });

  it("AC-c5: refuses a radius out of range or nothing at all, and focuses it", async () => {
    await renderPage(aProviderBranch({ ...serviceArea(), serviceAreas: [radius(5)] }));
    type("Distance around your locality (km)", "1");
    await click("Save", area());
    expect(settings.setServiceAreas).not.toHaveBeenCalled();
    expect(distance()).toHaveFocus();
    expect(distance()).toHaveAccessibleDescription(/Enter a distance from 2 to 25 km\./);
    type("Distance around your locality (km)", "");
    await click("Save", area());
    expect(distance()).toHaveAccessibleDescription(/Enter a distance from 2 to 25 km\./);
    type("Distance around your locality (km)", "5");
    expect(fieldErrors()).toEqual([]);
  });

  it("refuses more than 30 localities under the list", async () => {
    const ids = Array.from({ length: 31 }, (_, at) => `loc-${at + 10}`);
    const listed: ServiceArea = {
      kind: "LOCALITIES",
      radiusKm: null,
      localityIds: ids,
      aroundLocalityId: null,
      localities: ids.map((id) => ({ id, name: id, nameKn: null })),
    };
    await renderPage(aProviderBranch({ ...serviceArea(), serviceAreas: [listed] }));
    await click("Remove loc-10", area());
    await click("Choose Koramangala", area());
    await click("Save", area());
    expect(within(area()).getByText("Choose up to 30 localities.")).toBeVisible();
    expect(within(area()).getByLabelText("Search for a locality")).toHaveFocus();
    expect(within(area()).getByLabelText("Search for a locality")).toHaveAccessibleDescription(
      "Choose up to 30 localities.",
    );
  });

  it("says Bengaluru's edge cut the area", async () => {
    settings.setServiceAreas.mockResolvedValue({
      status: "found",
      value: { areas: [radius(25)], isTrimmed: true, version: 4 },
    });
    await renderPage(aProviderBranch({ ...serviceArea(), serviceAreas: [radius(5)] }));
    type("Distance around your locality (km)", "25");
    await click("Save", area());
    expect(within(area()).getByRole("note")).toHaveTextContent(
      "Part of your area is outside Bengaluru, so customers see only the part inside it.",
    );
  });

  it.each([
    [
      "a locality with no boundary",
      { status: "refused" as const, code: "locality_boundary_missing" },
      "One of these localities can't be used as an area yet.",
    ],
    [
      "an area outside Bengaluru",
      { status: "refused" as const, code: "coverage_outside_service_region" },
      "Outside Bengaluru service area",
    ],
    [
      "a change by someone else",
      { status: "conflict" as const },
      "This was changed by someone else",
    ],
  ])("says the save was refused for %s, keeping what was typed", async (_, refusal, says) => {
    settings.setServiceAreas.mockResolvedValue(refusal);
    await renderPage(aProviderBranch({ ...serviceArea(), serviceAreas: [radius(5)] }));
    type("Distance around your locality (km)", "7");
    await click("Save", area());
    expect(within(area()).getByRole("alert")).toHaveTextContent(says);
    expect(distance()).toHaveValue("7");
  });
});

describe("a drawn area (M1)", () => {
  const withDrawn = () => aProviderBranch({ ...serviceArea(), serviceAreas: [drawn], version: 6 });

  it("says it was drawn, and keeps it when the owner says keep", async () => {
    await renderPage(withDrawn());
    expect(within(area()).getByRole("note")).toHaveTextContent("You drew an area in the app.");
    type("Distance around your locality (km)", "3");
    await click("Save", area());
    const sheet = screen.getByRole("dialog", { name: "Replace your drawn area?" });
    await click("Keep the drawn area", sheet);
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(settings.setServiceAreas).not.toHaveBeenCalled();
  });

  it("replaces it only once confirmed, sending no polygon", async () => {
    await renderPage(withDrawn());
    type("Distance around your locality (km)", "3");
    await click("Save", area());
    await click("Replace it", screen.getByRole("dialog"));
    expect(settings.setServiceAreas).toHaveBeenCalledWith(
      { id: "branch-1", version: 6 },
      [{ kind: "RADIUS", radiusKm: 3 }],
      PERSON,
    );
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(within(area()).queryByText(/You drew an area/)).toBeNull();
  });

  it("keeps the sheet open on a refusal, said there; after Keep, under the form", async () => {
    settings.setServiceAreas.mockResolvedValue({ status: "offline" });
    await renderPage(withDrawn());
    type("Distance around your locality (km)", "3");
    await click("Save", area());
    await click("Replace it", screen.getByRole("dialog"));
    expect(within(screen.getByRole("dialog")).getByRole("alert")).toBeVisible();
    expect(within(area()).queryAllByRole("alert")).toHaveLength(1);
    await click("Keep the drawn area", screen.getByRole("dialog"));
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(within(area()).getByRole("alert")).toBeVisible();
  });

  it("closes the sheet when a conflict's reload is asked for from it", async () => {
    settings.setServiceAreas.mockResolvedValue({ status: "conflict" });
    await renderPage(withDrawn());
    type("Distance around your locality (km)", "3");
    await click("Save", area());
    await click("Replace it", screen.getByRole("dialog"));
    await click(
      "Reload the latest (your unsaved changes will be lost)",
      screen.getByRole("dialog"),
    );
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(api.readBranch).toHaveBeenCalledTimes(2);
  });
});
