import { act, render, screen } from "@testing-library/react";
import { beforeEach, expect, it, vi } from "vitest";
import BranchDetailsPage from "@/app/(console)/provider/b/[businessId]/branches/[branchId]/page";
import type { CallGuard } from "@/lib/auth";
import type { AreaInput, ServiceAreasAnswer } from "@/lib/branch-settings-api";
import type { BranchChanges, BranchOutcome, ProviderBranch } from "@/lib/branches-api";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import { aBranch, aBusiness } from "../fixtures";
import { ProviderLocaleProvider } from "../ProviderLocale";
import { BusinessContext } from "../useProviderBusiness";
import { aProviderBranch } from "./branch-fixtures";
import { found, section, signedIn } from "./branch-test-kit";

// ST-114: a PG that shows only its area is found in these, and works in none.

vi.mock("./use-is-stay", () => ({ useIsStay: () => true }));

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
      <BranchDetailsPage />
    </BusinessContext.Provider>
  </ProviderLocaleProvider>
);

async function renderPage(branch: ProviderBranch) {
  api.readBranch.mockResolvedValue(found(branch));
  return act(async () => render(page()));
}

beforeEach(() => {
  auth.session = signedIn();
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
