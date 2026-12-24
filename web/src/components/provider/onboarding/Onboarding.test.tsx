import { act, fireEvent, render, screen, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import OnboardingPage from "@/app/(console)/provider/onboarding/page";
import type { Category, Lookup } from "@/lib/api";
import type { Session } from "@/lib/auth";
import { BRAND_NAME } from "@/lib/brand";
import type {
  Claim,
  ClaimsOutcome,
  CreatedBusiness,
  DuplicateCandidate,
  NewBusiness,
  NewClaim,
} from "@/lib/claims-api";
import type { MyBusiness, ProviderOutcome } from "@/lib/provider-api";
import { aClaim } from "../claim-fixtures";
import { aMyBusiness } from "../fixtures";
import { ProviderLocaleProvider } from "../ProviderLocale";

// Every write names the signed-in person (security S-48).
const PERSON = expect.objectContaining({ userId: "user-1" });

// ST-053 slice f, SCR-WP-02 (design §27.2, §28.3 U34, §30.1 item 7; S-36, S-37; AC-f1, AC-f2):
// the wizard's steps, driven by `?step=`, and what each step hands the next.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));

// The URL's query, as the router would change it: a push re-renders every reader.
const nav = vi.hoisted(() => {
  const listeners = new Set<() => void>();
  let query = "";
  return {
    get query() {
      return query;
    },
    go(url: string) {
      query = url.includes("?") ? url.slice(url.indexOf("?") + 1) : "";
      for (const listener of listeners) listener();
    },
    subscribe(listener: () => void) {
      listeners.add(listener);
      return () => {
        listeners.delete(listener);
      };
    },
  };
});
const router = vi.hoisted(() => ({ push: vi.fn<(path: string) => void>() }));
vi.mock("next/navigation", async () => {
  const { useMemo, useSyncExternalStore } = await import("react");
  return {
    useRouter: () => router,
    usePathname: () => "/provider/onboarding",
    useSearchParams: () => {
      const query = useSyncExternalStore(nav.subscribe, () => nav.query);
      return useMemo(() => new URLSearchParams(query), [query]);
    },
  };
});

const claimsApi = vi.hoisted(() => ({
  checkDuplicates:
    vi.fn<(name: string, phone: string | null) => Promise<ClaimsOutcome<DuplicateCandidate[]>>>(),
  createBusiness:
    vi.fn<
      (
        business: NewBusiness,
        acknowledge: boolean,
        key: string,
      ) => Promise<ClaimsOutcome<CreatedBusiness>>
    >(),
  createClaim: vi.fn<(claim: NewClaim, key: string) => Promise<ClaimsOutcome<Claim>>>(),
}));
vi.mock("@/lib/claims-api", () => claimsApi);
const providerApi = vi.hoisted(() => ({
  readMyBusinesses: vi.fn<() => Promise<ProviderOutcome<MyBusiness[]>>>(),
  saveLanguage: vi.fn(() => Promise.resolve(true)),
}));
vi.mock("@/lib/provider-api", () => providerApi);
const taxonomy = vi.hoisted(() => ({
  getCategories: vi.fn<(lang: string, filter?: { q?: string }) => Promise<Lookup<Category[]>>>(),
  MAX_CATEGORY_QUERY_LENGTH: 60,
}));
vi.mock("@/lib/api", () => taxonomy);

function signedIn(id = "user-1", preferredLocale = "en"): Session {
  return {
    status: "signed-in",
    user: { id, phoneMasked: "+91******0001", displayName: null, preferredLocale },
  };
}

const page = () => (
  <ProviderLocaleProvider>
    <OnboardingPage />
  </ProviderLocaleProvider>
);

async function renderAt(query = "") {
  nav.go(`/provider/onboarding${query === "" ? "" : `?${query}`}`);
  return act(async () => render(page()));
}

const tailoring: Category = {
  id: "category-1",
  slug: "tailoring",
  name: "Tailoring",
  kind: "SERVICE",
  cluster: null,
  hasChildren: false,
} as Category;

const stepHeading = () => screen.getByRole("heading", { level: 2 });
const currentStep = () =>
  within(screen.getByRole("list", { name: "Steps" }))
    .getAllByRole("listitem")
    .filter((item) => item.getAttribute("aria-current") === "step")
    .map((item) => item.textContent);

async function type(label: string, value: string) {
  await act(async () => fireEvent.change(screen.getByLabelText(label), { target: { value } }));
}

async function click(name: string | RegExp) {
  await act(async () => fireEvent.click(screen.getByRole("button", { name })));
}

async function searchFor(name: string, candidates: DuplicateCandidate[]) {
  claimsApi.checkDuplicates.mockResolvedValueOnce({ status: "found", value: candidates });
  await type("Business name", name);
  await click("Search");
}

beforeEach(() => {
  auth.session = signedIn();
  router.push.mockReset().mockImplementation((path) => nav.go(path));
  for (const call of Object.values(claimsApi)) call.mockReset();
  providerApi.readMyBusinesses
    .mockReset()
    .mockResolvedValue({ status: "found", value: [aMyBusiness()] });
  taxonomy.getCategories.mockReset().mockResolvedValue({ status: "found", value: [tailoring] });
});

afterEach(() => {
  vi.useRealTimers();
});

describe("the wizard's steps", () => {
  it("asks a guest to sign in and come back here, reading nothing", async () => {
    auth.session = { status: "guest", user: null };
    await renderAt();
    expect(screen.getByRole("link", { name: "Sign in to manage your business" })).toHaveAttribute(
      "href",
      "/en/signin?returnTo=%2Fprovider%2Fonboarding",
    );
    expect(providerApi.readMyBusinesses).not.toHaveBeenCalled();
  });

  it("U34: starts at step 1, marked current, heading focused and in the title", async () => {
    await renderAt();
    expect(
      screen.getByRole("heading", { level: 1, name: "Create or claim your business" }),
    ).toBeVisible();
    expect(stepHeading()).toHaveTextContent("Step 1 of 3 Find your business");
    expect(stepHeading()).toHaveFocus();
    // U54: a list of steps, not a landmark; U59: the header leads back home.
    expect(screen.queryByRole("navigation")).toBeNull();
    expect(screen.getByRole("link", { name: "Your businesses and claims" })).toHaveAttribute(
      "href",
      "/provider",
    );
    expect(currentStep()).toEqual(["Find your business"]);
    expect(document.title).toBe(
      `Find your business – Create or claim your business – ${BRAND_NAME}`,
    );
    expect(providerApi.readMyBusinesses).not.toHaveBeenCalled();
  });

  it.each(["step=basics", "step=relationship", "step=elsewhere"])(
    "U34, S-37: %s without its state is step 1",
    async (query) => {
      await renderAt(query);
      expect(stepHeading()).toHaveTextContent("Find your business");
    },
  );

  it("AC-f1: a claimable candidate goes to step 3 for it, then the claim's page", async () => {
    await renderAt();
    await searchFor("Lakshmi", [
      { businessId: "business-9", name: "Lakshmi Stores", claimable: true },
    ]);
    expect(claimsApi.checkDuplicates).toHaveBeenCalledWith("Lakshmi", null, PERSON);
    await click("Claim Lakshmi Stores");
    expect(router.push).toHaveBeenLastCalledWith("/provider/onboarding?step=relationship");
    expect(stepHeading()).toHaveTextContent("Step 3 of 3 Your relationship");
    expect(stepHeading()).toHaveFocus();
    expect(currentStep()).toEqual(["Your relationship"]);
    expect(screen.getByText("Claiming: Lakshmi Stores")).toBeVisible();

    claimsApi.createClaim.mockResolvedValue({ status: "found", value: aClaim({ id: "claim-7" }) });
    await act(async () => fireEvent.click(screen.getByLabelText("I own this business")));
    await click("Start verification");
    expect(claimsApi.createClaim).toHaveBeenCalledWith(
      { businessId: "business-9", relationship: "OWNER", note: null },
      expect.any(String),
      PERSON,
    );
    expect(router.push).toHaveBeenLastCalledWith("/provider/claims/claim-7");
    // S-52: what was typed stays in the page's state: no storage, and the URL names only the step.
    expect([localStorage.length, sessionStorage.length]).toEqual([0, 0]);
    const queryKeys = router.push.mock.calls.flatMap(([path]) => [
      ...new URL(path, "https://itsnearby.test").searchParams.keys(),
    ]);
    expect(queryKeys.every((key) => key === "step" || key === "business")).toBe(true);
  });

  it("§27.2: Change in step 3 goes back to step 1 and forgets the chosen business", async () => {
    await renderAt();
    await searchFor("Lakshmi", [
      { businessId: "business-9", name: "Lakshmi Stores", claimable: true },
    ]);
    await click("Claim Lakshmi Stores");
    await click("Change");
    expect(router.push).toHaveBeenLastCalledWith("/provider/onboarding?step=find");
    expect(stepHeading()).toHaveTextContent("Find your business");
    expect(screen.getByLabelText("Business name")).toHaveValue("Lakshmi");
    await act(async () => nav.go("/provider/onboarding?step=relationship"));
    expect(stepHeading()).toHaveTextContent("Find your business");
  });

  it("AC-f2: none found goes to step 2 with the name; Back keeps the typing", async () => {
    await renderAt();
    await searchFor("Meera Tailors", []);
    await click("Add your business");
    expect(router.push).toHaveBeenLastCalledWith("/provider/onboarding?step=basics");
    expect(stepHeading()).toHaveTextContent("Basics");
    expect(currentStep()).toEqual(["Basics"]);
    expect(screen.getByLabelText("Business name")).toHaveValue("Meera Tailors");
    await type("Business name", "Meera Tailors & Co");
    await click("Back");
    expect(stepHeading()).toHaveTextContent("Find your business");
    expect(screen.getByLabelText("Business name")).toHaveValue("Meera Tailors");
    // A name typed in step 2 is kept when step 2 comes again.
    await searchFor("Meera Tailors", []);
    await click("Add your business");
    expect(screen.getByLabelText("Business name")).toHaveValue("Meera Tailors & Co");

    claimsApi.createBusiness.mockResolvedValue({
      status: "found",
      value: { id: "business-5", displayName: "Meera Tailors & Co" },
    });
    await act(async () => fireEvent.click(screen.getByLabelText("Main category: Tailoring")));
    await click("Continue");
    expect(claimsApi.createBusiness).toHaveBeenCalledWith(
      expect.anything(),
      false,
      expect.any(String),
      PERSON,
    );
    expect(stepHeading()).toHaveTextContent("Your relationship");
    expect(screen.getByText("Claiming: Meera Tailors & Co")).toBeVisible();
  });

  it("AC-f2: None of these goes to step 2 acknowledged, which the create sends", async () => {
    await renderAt();
    await searchFor("Lakshmi", [
      { businessId: "business-9", name: "Lakshmi Stores", claimable: true },
    ]);
    await click("None of these – create new");
    expect(stepHeading()).toHaveTextContent("Basics");
    claimsApi.createBusiness.mockResolvedValue({
      status: "found",
      value: { id: "b-5", displayName: "Lakshmi" },
    });
    await act(async () => fireEvent.click(screen.getByLabelText("Main category: Tailoring")));
    await click("Continue");
    expect(claimsApi.createBusiness).toHaveBeenCalledWith(
      expect.anything(),
      true,
      expect.any(String),
      PERSON,
    );
  });

  it("U34: a candidate found by step 2's create can be claimed from there", async () => {
    await renderAt();
    await searchFor("Lakshmi", []);
    await click("Add your business");
    claimsApi.createBusiness.mockResolvedValue({
      status: "duplicates",
      candidates: [{ businessId: "business-9", name: "Lakshmi Stores", claimable: true }],
    });
    await act(async () => fireEvent.click(screen.getByLabelText("Main category: Tailoring")));
    await click("Continue");
    await click("Claim Lakshmi Stores");
    expect(stepHeading()).toHaveTextContent("Your relationship");
    expect(screen.getByText("Claiming: Lakshmi Stores")).toBeVisible();
  });
});

describe("§30.1 item 7: a business from home's Start verification", () => {
  it("goes to step 3 for a business in the person's own list", async () => {
    providerApi.readMyBusinesses.mockResolvedValue({
      status: "found",
      value: [aMyBusiness({ id: "other", name: "Other" }), aMyBusiness()],
    });
    await renderAt("step=relationship&business=business-1");
    expect(stepHeading()).toHaveTextContent("Your relationship");
    expect(screen.getByText("Claiming: Meera Tailors")).toBeVisible();
  });

  it("names it in Kannada on a Kannada page when it has a Kannada name", async () => {
    auth.session = signedIn("user-1", "kn");
    providerApi.readMyBusinesses.mockResolvedValue({
      status: "found",
      value: [aMyBusiness({ nameKn: "ಮೀರಾ ಟೈಲರ್ಸ್" }), aMyBusiness({ id: "b-2", name: "Ravi" })],
    });
    await renderAt("step=relationship&business=business-1");
    expect(screen.getByText("ಕ್ಲೇಮ್ ಮಾಡುತ್ತಿರುವುದು: ಮೀರಾ ಟೈಲರ್ಸ್")).toBeVisible();
    await act(async () => nav.go("/provider/onboarding?step=relationship&business=b-2"));
    expect(screen.getByText("ಕ್ಲೇಮ್ ಮಾಡುತ್ತಿರುವುದು: Ravi")).toBeVisible();
  });

  it.each<[string, ProviderOutcome<MyBusiness[]>]>([
    ["not in the person's list", { status: "found", value: [aMyBusiness({ id: "mine" })] }],
    ["unreadable", { status: "unavailable" }],
  ])("is step 1 when the business is %s", async (_, outcome) => {
    providerApi.readMyBusinesses.mockResolvedValue(outcome);
    await renderAt("step=relationship&business=business-1");
    expect(stepHeading()).toHaveTextContent("Find your business");
  });

  it("U17: shows the skeleton while reading, and reads again from the slow line", async () => {
    vi.useFakeTimers();
    providerApi.readMyBusinesses.mockReturnValue(new Promise(() => {}));
    await renderAt("step=relationship&business=business-1");
    expect(screen.queryByRole("heading", { level: 2 })).toBeNull();
    await act(async () => vi.advanceTimersByTime(8_000));
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Try again" })));
    expect(providerApi.readMyBusinesses).toHaveBeenCalledTimes(2);
  });

  it("drops a late list once the link no longer names a business", async () => {
    let late: (outcome: ProviderOutcome<MyBusiness[]>) => void = () => {};
    providerApi.readMyBusinesses.mockReturnValue(new Promise((resolve) => (late = resolve)));
    await renderAt("step=relationship&business=business-1");
    await act(async () => nav.go("/provider/onboarding?step=relationship"));
    expect(stepHeading()).toHaveTextContent("Find your business");
    await act(async () => late({ status: "found", value: [aMyBusiness()] }));
    expect(stepHeading()).toHaveTextContent("Find your business");
  });
});

describe("S-36: another person", () => {
  it("starts again with nothing of the last person's typing", async () => {
    const view = await renderAt();
    await type("Business name", "Lakshmi");
    auth.session = signedIn("user-2");
    await act(async () => view.rerender(page()));
    expect(screen.getByLabelText("Business name")).toHaveValue("");
  });

  it("drops a late search answer, so it never shows on the next person's page", async () => {
    let late: (outcome: ClaimsOutcome<DuplicateCandidate[]>) => void = () => {};
    claimsApi.checkDuplicates.mockReturnValue(new Promise((resolve) => (late = resolve)));
    const view = await renderAt();
    await type("Business name", "Lakshmi");
    await click("Search");
    auth.session = signedIn("user-2");
    await act(async () => view.rerender(page()));
    await act(async () => late({ status: "found", value: [] }));
    expect(screen.queryByText("We didn't find your business. You can add it now.")).toBeNull();
  });

  it("drops a late create of the business after a sign-out", async () => {
    let late: (outcome: ClaimsOutcome<CreatedBusiness>) => void = () => {};
    claimsApi.createBusiness.mockReturnValue(new Promise((resolve) => (late = resolve)));
    const view = await renderAt();
    await searchFor("Lakshmi", []);
    await click("Add your business");
    await act(async () => fireEvent.click(screen.getByLabelText("Main category: Tailoring")));
    await click("Continue");
    auth.session = { status: "guest", user: null };
    await act(async () => view.rerender(page()));
    router.push.mockClear();
    await act(async () => late({ status: "found", value: { id: "b-5", displayName: "Lakshmi" } }));
    expect(router.push).not.toHaveBeenCalled();
  });

  it("drops a late claim create after a sign-out", async () => {
    let late: (outcome: ClaimsOutcome<Claim>) => void = () => {};
    claimsApi.createClaim.mockReturnValue(new Promise((resolve) => (late = resolve)));
    const view = await renderAt("step=relationship&business=business-1");
    await act(async () => fireEvent.click(screen.getByLabelText("I own this business")));
    await click("Start verification");
    auth.session = { status: "guest", user: null };
    await act(async () => view.rerender(page()));
    router.push.mockClear();
    await act(async () => late({ status: "found", value: aClaim() }));
    expect(router.push).not.toHaveBeenCalled();
  });
});
