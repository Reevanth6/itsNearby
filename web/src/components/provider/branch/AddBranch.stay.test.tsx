import { act, fireEvent, render, screen, within } from "@testing-library/react";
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
import type { ShopFixOutcome } from "@/lib/shop-fix";
import { BusinessWordsContext, GENERAL_WORDS, type BusinessWords } from "../business-words";
import { aBusiness } from "../fixtures";
import { ProviderLocaleProvider } from "../ProviderLocale";
import { BusinessContext } from "../useProviderBusiness";
import { aProviderBranch } from "./branch-fixtures";
import { click, signedIn, type } from "./branch-test-kit";

// ST-114 (DEC-091 item 4): a PG is asked what customers see of its address, not how they reach a
// shop.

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

const A_STAY = { kind: "stay", isStay: true } as const;

/** The page of a PG, or before the shell has read what it is. */
const pageElement = (words: BusinessWords = A_STAY) => (
  <ProviderLocaleProvider>
    <BusinessContext.Provider
      value={{ business: aBusiness(), replace: vi.fn(), reload: vi.fn(), refresh: vi.fn() }}
    >
      <BusinessWordsContext.Provider value={words}>
        <NewBranchPage />
      </BusinessWordsContext.Provider>
    </BusinessContext.Provider>
  </ProviderLocaleProvider>
);

const renderPage = (words?: BusinessWords) => act(async () => render(pageElement(words)));

beforeEach(() => {
  auth.session = signedIn();
  router.push.mockReset();
  api.createBranch.mockReset().mockResolvedValue({ status: "found", value: aProviderBranch() });
});

describe("adding a PG's branch", () => {
  it("offers to show the address, or only the area for a women's PG", async () => {
    await renderPage();

    const choice = screen.getByRole("group", { name: "What do customers see of your address?" });
    expect(within(choice).getAllByRole("radio")).toHaveLength(2);
    expect(within(choice).getByLabelText("The address, with directions")).toBeChecked();
    expect(
      within(choice).getByText("This can't be changed. For the other choice, add a new branch."),
    ).toBeVisible();
  });

  it("sends an area-only branch with the address kept private", async () => {
    await renderPage();
    fireEvent.click(screen.getByLabelText("Only the area. Choose this for a women's PG."));
    expect(screen.getByText(/Customers see your area, not this address/)).toBeVisible();
    type("Branch name", "Koramangala");
    type("House or flat number, building and street", "12, 4th Block");
    type("Pincode", "560034");
    await click("Choose Jayanagar");
    await click("Add branch");

    const [branch] = api.createBranch.mock.calls[0]!;
    expect(branch).toMatchObject({ locationType: "SERVICE_AREA_ONLY", localityId: "loc-1" });
    expect(branch).toHaveProperty("privateAddress.line1", "12, 4th Block");
    expect(branch).not.toHaveProperty("publicLocation");
  });

  it("keeps in sight a choice made before the category was read", async () => {
    const { rerender } = await renderPage(GENERAL_WORDS);
    const both = screen.getByLabelText("Both");
    fireEvent.click(both);
    await act(async () => rerender(pageElement()));

    expect(both).toBeInTheDocument();
    expect(both).toBeChecked();
    expect(screen.queryByText("What do customers see of your address?")).toBeNull();
    expect(
      screen.getByText("This can't be changed. For another type, add a new branch."),
    ).toBeVisible();
  });
});
