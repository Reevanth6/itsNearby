import { act, cleanup, render, screen } from "@testing-library/react";
import { beforeEach, expect, it, vi } from "vitest";
import BranchDetailsPage from "@/app/(console)/provider/b/[businessId]/branches/[branchId]/page";
import type { CallGuard } from "@/lib/auth";
import type { BranchPreview } from "@/lib/branch-preview-api";
import type { AreaInput, ServiceAreasAnswer } from "@/lib/branch-settings-api";
import type { BranchChanges, BranchOutcome, ProviderBranch } from "@/lib/branches-api";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import { BusinessWordsContext } from "../business-words";
import { aBranch, aBusiness } from "../fixtures";
import { ProviderLocaleProvider } from "../ProviderLocale";
import { BusinessContext } from "../useProviderBusiness";
import { aProviderBranch } from "./branch-fixtures";
import { found, section, signedIn } from "./branch-test-kit";
import { aServiceAreaBody } from "./preview-fixtures";

// ST-114: a PG that shows only its area is found in these, and works in none. DEC-112: its page
// says what customers see of the address, never how they reach a shop.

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
const preview = vi.hoisted(() => ({
  readPreview: vi.fn<() => Promise<BranchOutcome<BranchPreview>>>(),
}));
vi.mock("@/lib/branch-preview-api", () => preview);
vi.mock("@/components/location/LocalitySearch", () => ({
  // As the real one: its box is marked invalid with the form's error (c1's errorId).
  LocalitySearch: (props: { onChoose: (choice: unknown) => void; errorId?: string }) => (
    <>
      <input
        aria-label="Search for a locality"
        aria-invalid={props.errorId === undefined ? undefined : true}
        aria-describedby={props.errorId}
      />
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
      <BusinessWordsContext.Provider value={{ kind: "stay", isStay: true }}>
        <BranchDetailsPage />
      </BusinessWordsContext.Provider>
    </BusinessContext.Provider>
  </ProviderLocaleProvider>
);

async function renderPage(branch: ProviderBranch) {
  api.readBranch.mockResolvedValue(found(branch));
  return act(async () => render(page()));
}

beforeEach(() => {
  auth.session = signedIn();
  preview.readPreview.mockReset().mockReturnValue(new Promise(() => {}));
  list.readBusinessBranches.mockReset().mockResolvedValue({
    status: "found",
    value: [aBranch({ locationType: "SERVICE_AREA_ONLY" })],
  });
});

it("a PG's areas are where people find it, never where it works", async () => {
  await renderPage(aProviderBranch({ locationType: "SERVICE_AREA_ONLY" }));

  const area = section("Where people find you");
  expect(area).toHaveTextContent("They see your locality, never your address.");
  expect(screen.queryByText("Areas you serve")).toBeNull();
});

it.each([
  ["STOREFRONT", "The address, with directions"],
  ["SERVICE_AREA_ONLY", "Only the area"],
])("a PG's %s branch says what customers see of its address (BUG-054)", async (type, words) => {
  await renderPage(aProviderBranch({ locationType: type }));

  const address = section("What customers see of your address");
  expect(address).toHaveTextContent(words);
  expect(address).toHaveTextContent(
    "This can't be changed. For the other choice, add a new branch.",
  );
  expect(screen.queryByText("Shop – customers visit")).toBeNull();
  expect(screen.getByRole("link", { name: "Rooms" })).toBeInTheDocument();
});

it("a PG's branch of both kinds, which it isn't offered now, keeps the words of any", async () => {
  await renderPage(aProviderBranch({ locationType: "HYBRID" }));

  expect(section("Type")).toHaveTextContent("Both");
});

it("a PG that shows only its area is told so of its address, and what is missing", async () => {
  list.readBusinessBranches.mockResolvedValue({
    status: "found",
    value: [
      aBranch({ locationType: "SERVICE_AREA_ONLY", publishBlockers: ["service_area_missing"] }),
    ],
  });
  await renderPage(aProviderBranch({ locationType: "SERVICE_AREA_ONLY" }));

  expect(section("Your address")).toHaveTextContent(
    "Customers see your area, not this address, and call you for it.",
  );
  expect(screen.getByRole("link", { name: "Choose where people find you." })).toHaveAttribute(
    "href",
    "#branch-area",
  );
});

it("one it can't open leads a catalog editor to its rooms", async () => {
  api.readBranch.mockResolvedValue({ status: "not-found" });
  await act(async () => render(page()));

  expect(screen.getByRole("link", { name: "Manage this branch's rooms" })).toBeInTheDocument();
  expect(screen.getByText(/^You can manage this branch's rooms; its other/)).toBeInTheDocument();
});

it("asks for hours to call in, not to come in, where only the area is shown", async () => {
  const says = async (locationType: string) => {
    list.readBusinessBranches.mockResolvedValue({
      status: "found",
      value: [aBranch({ locationType, status: "DRAFT", hasHours: false })],
    });
    await renderPage(aProviderBranch({ locationType, status: "DRAFT" }));
    const note = screen.getByRole("note").textContent;
    cleanup();
    return note;
  };

  expect(await says("SERVICE_AREA_ONLY")).toBe(
    "Add opening hours so customers know when to call. You can publish without them.",
  );
  expect(await says("STOREFRONT")).toBe(
    "Add opening hours so customers know when to come. You can publish without them.",
  );
});

it("its preview says it as the customer's page does", async () => {
  const seenByAll = { ...aServiceAreaBody(), isStay: true, hasPhone: true } as unknown;
  preview.readPreview.mockResolvedValue({ status: "found", value: seenByAll as BranchPreview });
  await renderPage(aProviderBranch({ locationType: "SERVICE_AREA_ONLY" }));

  const seen = section("What customers will see");
  expect(seen).toHaveTextContent("Customers never see your address: only your area.");
  expect(seen).toHaveTextContent("In Koramangala. Call for the address.");
  expect(seen).not.toHaveTextContent("Serves:");
});
