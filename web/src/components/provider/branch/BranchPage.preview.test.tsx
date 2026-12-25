import { act, render, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import BranchDetailsPage from "@/app/(console)/provider/b/[businessId]/branches/[branchId]/page";
import { ApiError, type CallGuard } from "@/lib/auth";
import type { BranchOutcome, ProviderBranch } from "@/lib/branches-api";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import { aBranch, aBusiness } from "../fixtures";
import { ProviderLocaleProvider } from "../ProviderLocale";
import { BusinessContext } from "../useProviderBusiness";
import { aProviderBranch } from "./branch-fixtures";
import { click, found, PERSON, section, serviceArea, signedIn, type } from "./branch-test-kit";
import { aPublicBody, aServiceAreaBody } from "./preview-fixtures";

// ST-053 slice c2, "What customers will see" (AC-c6; design §33.3, §33.10 item 8; security S-54,
// S-55, architect M3): the real preview read over a stand-in for the session's GET, so AC-c6's
// scan runs on the raw body, and the page is checked for what it must never show or send.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
  getWithSession: vi.fn<(path: string, guard?: CallGuard) => Promise<Response>>(),
}));
vi.mock("@/lib/auth", async (importOriginal) => ({
  ApiError: (await importOriginal<typeof import("@/lib/auth")>()).ApiError,
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
  getWithSession: auth.getWithSession,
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
  updateBranch: vi.fn<() => Promise<BranchOutcome<ProviderBranch>>>(),
}));
vi.mock("@/lib/branches-api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/branches-api")>()),
  ...api,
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

const json = (body: unknown) =>
  new Response(JSON.stringify(body), { headers: { "Content-Type": "application/json" } });

async function renderPage(branch: ProviderBranch, body: unknown = aPublicBody()) {
  api.readBranch.mockResolvedValue(found(branch));
  auth.getWithSession.mockImplementation(async () => json(body));
  return act(async () => render(page()));
}

const preview = () => section("What customers will see");
let fetchSpy: ReturnType<typeof vi.spyOn>;

beforeEach(() => {
  auth.session = signedIn();
  auth.getWithSession.mockReset();
  list.readBusinessBranches.mockReset().mockResolvedValue({ status: "found", value: [aBranch()] });
  api.readBranch.mockReset();
  fetchSpy = vi.spyOn(globalThis, "fetch");
  vi.spyOn(console, "warn").mockImplementation(() => {});
});

afterEach(() => vi.restoreAllMocks());

describe("the preview", () => {
  it("S-54, S-56: reads its own preview only; a draft's profile with plain contacts", async () => {
    await renderPage(aProviderBranch());
    expect(auth.getWithSession).toHaveBeenCalledTimes(1);
    expect(auth.getWithSession).toHaveBeenCalledWith(
      "/v1/provider/branches/branch-1/public-preview?lang=en",
      PERSON,
    );
    expect(fetchSpy).not.toHaveBeenCalled();
    expect(
      within(preview()).getByText(
        "Customers can't see this branch yet. This is how it will look once it is published.",
      ),
    ).toBeVisible();
    expect(within(preview()).getByRole("heading", { name: "Meera Tailors" })).toBeVisible();
    expect(within(preview()).getByText("Jayanagar")).toBeVisible();
    expect(within(preview()).getByText("12, 4th Block")).toBeVisible();
    expect(within(preview()).getByText("Phone: +919876543210")).toBeVisible();
    expect(within(preview()).getByRole("heading", { name: "Opening hours" })).toBeVisible();
    // No call, chat or map link: the preview only shows (S-54).
    expect(within(preview()).queryAllByRole("link")).toEqual([]);
  });

  it("names the branch and business in Kannada on a Kannada page, published", async () => {
    auth.session = signedIn("kn");
    await renderPage(aProviderBranch({ status: "PUBLISHED" }));
    expect(auth.getWithSession.mock.calls[0]![0]).toMatch(/\?lang=kn$/);
    const kannada = section("ಗ್ರಾಹಕರಿಗೆ ಕಾಣಿಸುವುದು");
    expect(within(kannada).getByText("ಮೀರಾ ಟೈಲರ್ಸ್")).toBeVisible();
    expect(within(kannada).queryByText(/ಪ್ರಕಟಿಸಿದ ನಂತರ/)).toBeNull();
  });

  it("AC-c6: a service-area branch shows its localities, never an address or a point", async () => {
    const branch = serviceArea();
    const body = aServiceAreaBody();
    await renderPage(branch, body);
    // What the API answered, as sent: no private key and no point anywhere in it (M3).
    expect(JSON.stringify(body)).not.toMatch(/privateAddress|line1|landmark|pincode|"lat"|"lon"/);
    expect(
      within(preview()).getByText("Customers never see your address: only the areas you serve."),
    ).toBeVisible();
    expect(within(preview()).getByText("Serves: Koramangala")).toBeVisible();
    expect(preview()).not.toHaveTextContent(branch.privateAddress!.line1);
    expect(preview()).not.toHaveTextContent(branch.privateAddress!.pincode);
  });

  it("AC-c6, M3: a body that leaks the private address is never shown", async () => {
    const branch = serviceArea();
    const leaked = { ...aServiceAreaBody(), privateAddress: branch.privateAddress };
    await renderPage(branch, leaked);
    expect(within(preview()).getByRole("alert")).toBeVisible();
    expect(preview()).not.toHaveTextContent("2nd Cross");
    expect(preview()).not.toHaveTextContent("560034");
  });

  it("S-66: a service-area body labelled HYBRID is not shown, nor its address", async () => {
    const body = aPublicBody({ locationType: "HYBRID" });
    await renderPage(serviceArea(), body);
    expect(within(preview()).getByRole("alert")).toBeVisible();
    expect(preview()).not.toHaveTextContent("12, 4th Block");
  });

  it("S-55: says a location waits from the review alone, never its pending address", async () => {
    const waiting = { reason: "MOVED_FAR", pending: { addressText: "40, 9th Block" } };
    await renderPage(aProviderBranch({ status: "PUBLISHED", locationReview: waiting }));
    expect(within(preview()).getByRole("note")).toHaveTextContent(
      "Your new location is waiting for a check by our team.",
    );
    expect(preview()).not.toHaveTextContent("40, 9th Block");
  });

  it("BUG-028: doesn't say what customers see meanwhile of a draft, which is nothing", async () => {
    const waiting = { reason: "GPS_UNCHECKED", pending: null };
    await renderPage(aProviderBranch({ status: "DRAFT", locationReview: waiting }));
    expect(within(preview()).queryByRole("note")).toBeNull();
  });

  it("says when customers see no contact", async () => {
    await renderPage(aProviderBranch(), aPublicBody({ contacts: [] }));
    expect(within(preview()).getByText("No contacts customers can see yet.")).toBeVisible();
  });

  it("m6: reads each new version, showing the last meanwhile; a late one is dropped", async () => {
    const answers: ((body: unknown) => void)[] = [];
    api.readBranch.mockResolvedValue(found(aProviderBranch({ version: 3 })));
    api.updateBranch.mockResolvedValue(found(aProviderBranch({ version: 4 })));
    auth.getWithSession.mockImplementation(
      () => new Promise((resolve) => answers.push((body) => resolve(json(body)))),
    );
    await act(async () => render(page()));
    await act(async () => answers[0]!(aPublicBody({ name: "First" })));
    expect(within(preview()).getByText("First")).toBeVisible();
    type("Branch name", "Jayanagar East");
    await click("Save", section("Name"));
    expect(auth.getWithSession).toHaveBeenCalledTimes(2);
    expect(within(preview()).getByText("First")).toBeVisible();
    api.updateBranch.mockResolvedValue(found(aProviderBranch({ version: 5 })));
    type("Branch name", "Jayanagar West");
    await click("Save", section("Name"));
    // The answer for version 4 comes after version 5's read began: it is never shown.
    await act(async () => answers[1]!(aPublicBody({ name: "Late" })));
    expect(within(preview()).queryByText("Late")).toBeNull();
    await act(async () => answers[2]!(aPublicBody({ name: "Latest" })));
    expect(within(preview()).getByText("Latest")).toBeVisible();
  });

  it("is loading until the read answers, and reads again on 'Try again' when slow", async () => {
    vi.useFakeTimers();
    api.readBranch.mockResolvedValue(found(aProviderBranch()));
    auth.getWithSession.mockImplementation(() => new Promise(() => {}));
    await act(async () => render(page()));
    expect(preview().querySelector('[aria-busy="true"]')).not.toBeNull();
    await act(async () => vi.advanceTimersByTime(8_000));
    await act(async () => within(preview()).getByRole("button", { name: "Try again" }).click());
    expect(auth.getWithSession).toHaveBeenCalledTimes(2);
    vi.useRealTimers();
  });

  it("says a refused preview", async () => {
    api.readBranch.mockResolvedValue(found(aProviderBranch()));
    auth.getWithSession.mockRejectedValue(new ApiError(404, "not_found", null));
    await act(async () => render(page()));
    expect(within(preview()).getByRole("alert")).toHaveTextContent(
      "We can't find this page, or you don't have access to it.",
    );
  });
});
