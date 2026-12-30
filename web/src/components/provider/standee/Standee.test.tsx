import { act, fireEvent, render, screen, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import ProviderLayout from "@/app/(console)/provider/layout";
import type { CategoryDetail, Lookup } from "@/lib/api";
import { BRAND_NAME } from "@/lib/brand";
import type { BranchSummary, ProviderBusiness, ProviderOutcome } from "@/lib/provider-api";
import { signedIn } from "../branch/branch-test-kit";
import { aBranch, aBusiness } from "../fixtures";
import { BusinessContext } from "../useProviderBusiness";
import { StandeeCard } from "./StandeeCard";

// ST-098 (DEC-083): the card on the branch's page and the page that makes the standee, under the
// owner's layout, which reads the server's switch.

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
  usePathname: () => "/provider/b/business-1/branches/branch-1/standee",
  useRouter: () => ({ push: vi.fn() }),
}));
const list = vi.hoisted(() => ({
  readBusinessBranches:
    vi.fn<(id: string, locale: string) => Promise<ProviderOutcome<BranchSummary[]>>>(),
  saveLanguage: vi.fn(() => Promise.resolve(true)),
}));
vi.mock("@/lib/provider-api", () => list);
const taxonomy = vi.hoisted(() => ({
  getCategory: vi.fn<(id: string, lang: string) => Promise<Lookup<CategoryDetail>>>(),
}));
vi.mock("@/lib/api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/api")>()),
  ...taxonomy,
}));

const { default: BranchStandeePage } =
  await import("@/app/(console)/provider/b/[businessId]/branches/[branchId]/standee/page");

const aCategory = (overrides: Partial<CategoryDetail> = {}): Lookup<CategoryDetail> => ({
  status: "found",
  value: {
    id: "category-1",
    slug: "tailoring-stitching",
    name: "Tailoring",
    description: null,
    kind: "SERVICE",
    cluster: "CLOTHING_TEXTILES",
    parentId: null,
    ancestors: [],
    attributes: [],
    ...overrides,
  },
});

const tree = (content: React.ReactNode, business: ProviderBusiness) => (
  <ProviderLayout>
    <BusinessContext.Provider
      value={{ business, replace: vi.fn(), reload: vi.fn(), refresh: vi.fn() }}
    >
      {content}
    </BusinessContext.Provider>
  </ProviderLayout>
);
const renderPage = (business = aBusiness()) =>
  act(async () => render(tree(<BranchStandeePage />, business)));
const drawing = () => screen.getByRole("img");
const click = (name: string) =>
  act(async () => fireEvent.click(screen.getByRole("button", { name })));

const print = vi.fn();

beforeEach(() => {
  vi.stubEnv("WEB_QR_STANDEE", "on");
  vi.stubEnv("WEB_SITE_URL", "https://www.example.com");
  vi.stubGlobal("print", print.mockReset());
  auth.session = signedIn();
  list.readBusinessBranches.mockReset().mockResolvedValue({ status: "found", value: [aBranch()] });
  taxonomy.getCategory.mockReset().mockResolvedValue(aCategory());
});
afterEach(() => {
  vi.unstubAllEnvs();
  vi.unstubAllGlobals();
});

describe("the card on the branch's page", () => {
  const renderCard = (status = "PUBLISHED", locationType = "STOREFRONT") =>
    render(tree(<StandeeCard branch={aBranch({ status, locationType })} />, aBusiness()));

  it("leads to the standee's page", () => {
    renderCard();
    expect(screen.getByRole("link", { name: "Make a QR standee" })).toHaveAttribute(
      "href",
      "/provider/b/business-1/branches/branch-1/standee",
    );
  });

  it("names a counter and a wall only where customers come (BUG-054)", () => {
    const { unmount } = renderCard();
    expect(screen.getByText(/^Print a page for your counter or wall\./)).toBeInTheDocument();
    unmount();
    renderCard("PUBLISHED", "SERVICE_AREA_ONLY");
    expect(
      screen.getByText(
        "Print a page to show or hand out. Customers scan it to see your prices and hours.",
      ),
    ).toBeInTheDocument();
  });

  it("says when it will be there, while the branch isn't shown to customers", () => {
    renderCard("DRAFT");
    expect(screen.getByText(/^You can make one once/)).toBeInTheDocument();
    expect(screen.queryByRole("link")).toBeNull();
  });

  it("isn't there while standees are switched off", () => {
    vi.stubEnv("WEB_QR_STANDEE", undefined);
    renderCard();
    expect(screen.queryByText("QR standee")).toBeNull();
  });
});

describe("the standee's page", () => {
  it("draws the name, the verified label and the words for the business", async () => {
    await renderPage();

    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("QR standee: Jayanagar");
    expect(document.title).toBe(`QR standee – Jayanagar – Meera Tailors – ${BRAND_NAME}`);
    expect(drawing()).toHaveAccessibleName(
      "Your standee: Meera Tailors. Scan for services and prices.",
    );
    for (const text of ["Meera Tailors", "Verified business", "Scan for services and prices"])
      expect(within(drawing()).getByText(text)).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Back to Jayanagar" })).toHaveAttribute(
      "href",
      "/provider/b/business-1/branches/branch-1",
    );
  });

  it("draws a long name on two lines", async () => {
    await renderPage(aBusiness({ displayName: "Raghavendra Plumbing and Electrical Works" }));
    const names = [...drawing().querySelectorAll(".standee-name")].map((line) => line.textContent);
    expect(names).toEqual(["Raghavendra Plumbing", "and Electrical Works"]);
  });

  it("prints in the size chosen, A5 at first", async () => {
    await renderPage();
    const paper = () => document.querySelector(".standee-sheet")?.className;
    const rule = () => [...document.querySelectorAll("style")].map((style) => style.textContent);
    expect(paper()).toBe("standee-sheet standee-A5");
    expect(rule()).toContain("@page{size:A5;margin:0}");

    fireEvent.click(screen.getByRole("radio", { name: "A4, for the wall" }));
    await click("Print or save as PDF");

    expect(paper()).toBe("standee-sheet standee-A4");
    expect(rule()).toContain("@page{size:A4;margin:0}");
    expect(print).toHaveBeenCalledOnce();
  });

  it("names the sizes without a counter or a wall where customers never come", async () => {
    list.readBusinessBranches.mockResolvedValue({
      status: "found",
      value: [aBranch({ locationType: "SERVICE_AREA_ONLY" })],
    });
    await renderPage();
    const sizes = screen.getAllByRole("radio").map((size) => size.closest("label")?.textContent);
    expect(sizes).toEqual(["A5, small", "A4, large"]);
  });

  it("prints a PG's own line, not a rental's (BUG-054)", async () => {
    taxonomy.getCategory.mockResolvedValue(
      aCategory({
        kind: "SERVICE",
        attributes: [{ key: "rental_min_period" }, { key: "stay_food" }],
      }),
    );
    await renderPage();
    expect(within(drawing()).getByText("Scan for rooms and rent")).toBeInTheDocument();
  });

  it("asks again for a category it couldn't read, and never guesses the words", async () => {
    taxonomy.getCategory.mockResolvedValueOnce({ status: "unavailable" });
    await renderPage();
    expect(screen.queryByRole("img")).toBeNull();

    await click("Try again");

    expect(drawing()).toHaveAccessibleName(/Scan for services and prices/);
  });

  it("offers to read again when a category comes in another shape", async () => {
    taxonomy.getCategory.mockResolvedValueOnce({
      status: "found",
      value: { slug: "tailoring-stitching" } as CategoryDetail,
    });
    await renderPage();

    await click("Try again");

    expect(drawing()).toHaveAccessibleName(/Scan for services and prices/);
  });

  it("says prices and hours when a category is hidden or there is none", async () => {
    taxonomy.getCategory.mockResolvedValue({ status: "notFound" });
    await renderPage();
    expect(drawing()).toHaveAccessibleName(/Scan for prices and hours/);
  });

  it("asks for no category when the business has none", async () => {
    await renderPage(aBusiness({ categoryIds: [] }));
    expect(taxonomy.getCategory).not.toHaveBeenCalled();
    expect(drawing()).toHaveAccessibleName(/Scan for prices and hours/);
  });

  it("drops the answer for categories the business no longer has", async () => {
    let answerFirst: (answer: Lookup<CategoryDetail>) => void = () => {};
    taxonomy.getCategory.mockReturnValueOnce(
      new Promise((resolve) => {
        answerFirst = resolve;
      }),
    );
    const { rerender } = await renderPage();
    const next = aBusiness({ categoryIds: ["category-2"] });
    await act(async () => rerender(tree(<BranchStandeePage />, next)));

    await act(async () => answerFirst(aCategory({ cluster: "FOOD_DINING" })));

    expect(drawing()).toHaveAccessibleName(/Scan for services and prices/);
  });

  it("never shows the old words while new categories are read", async () => {
    const { rerender } = await renderPage();
    taxonomy.getCategory.mockReturnValue(new Promise(() => {}));
    const next = aBusiness({ categoryIds: ["category-2"] });
    await act(async () => rerender(tree(<BranchStandeePage />, next)));
    expect(screen.queryByRole("img")).toBeNull();
  });

  it("makes none for a business that isn't verified", async () => {
    await renderPage(aBusiness({ verificationStatus: "PENDING" }));
    expect(screen.getByText(/^You can make one once/)).toBeInTheDocument();
    expect(screen.queryByRole("img")).toBeNull();
    expect(taxonomy.getCategory).not.toHaveBeenCalled();
  });

  it("isn't there while standees are switched off", async () => {
    vi.stubEnv("WEB_QR_STANDEE", undefined);
    await renderPage();
    expect(screen.getByRole("alert")).toHaveTextContent("We can't find this page");
  });

  it("isn't there for a branch of another business (S-57)", async () => {
    list.readBusinessBranches.mockResolvedValue({ status: "found", value: [aBranch({ id: "x" })] });
    await renderPage();
    expect(screen.getByRole("alert")).toHaveTextContent("We can't find this page");
  });

  it("offers to read the branches again when they couldn't be read", async () => {
    list.readBusinessBranches.mockResolvedValueOnce({ status: "unavailable" });
    await renderPage();
    await click("Try again");
    expect(drawing()).toBeInTheDocument();
  });

  it("names the branch in Kannada for a Kannada reader; the paper stays English", async () => {
    vi.stubEnv("NEXT_PUBLIC_LANGUAGES", "en,kn");
    auth.session = signedIn("kn");
    list.readBusinessBranches.mockResolvedValue({
      status: "found",
      value: [aBranch({ nameKn: "ಜಯನಗರ" })],
    });
    await renderPage();
    expect(screen.getByText("ಜಯನಗರ")).toHaveAttribute("lang", "kn");
    expect(within(drawing()).getByText("Verified business")).toBeInTheDocument();
  });
});
