import { act, fireEvent, render, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { BranchSchedule } from "@/lib/branch-hours-api";
import type { BranchOutcome } from "@/lib/branches-api";
import type { ProviderOffer } from "@/lib/offers-api";
import type { ProviderBusiness } from "@/lib/provider-api";
import { TodayBranch } from "./TodayBranch";
import { signedIn } from "../branch/branch-test-kit";
import { aSchedule, OPTIONS } from "../branch/hours/status-test-kit";
import { BusinessWordsContext, GENERAL_WORDS } from "../business-words";
import { anOffer } from "../catalog/catalog-fixtures";
import { aBranch, aBusiness } from "../fixtures";
import { ProviderLocaleProvider } from "../ProviderLocale";
import { BusinessContext } from "../useProviderBusiness";

// ST-097a (SCR-MP-01, DEC-082): a branch's live status and products on the overview. The status's
// own rules are tested on its page (StatusPage.test.tsx), which shows the same controls.

const auth = vi.hoisted(() => ({ session: { status: "unknown", user: null } as unknown }));
vi.mock("@/lib/auth", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/auth")>()),
  useSession: () => auth.session,
  restoreSession: () => Promise.resolve(),
}));
vi.mock("next/navigation", () => ({ usePathname: () => "/provider/b/business-1" }));
const hours = vi.hoisted(() => ({
  readSchedule: vi.fn<() => Promise<BranchOutcome<BranchSchedule>>>(),
  readLiveStatusOptions: vi.fn(),
}));
vi.mock("@/lib/branch-hours-api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/branch-hours-api")>()),
  ...hours,
}));
const readOffers = vi.hoisted(() => vi.fn());
vi.mock("@/lib/offers-api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/offers-api")>()),
  readOffers,
}));

const found = <T,>(value: T) => ({ status: "found" as const, value });
const offers = (items: ProviderOffer[]) => found({ items, nextCursor: null });
const numbered = (count: number) =>
  Array.from({ length: count }, (_, index) =>
    anOffer({ id: `offer-${index + 1}`, title: `Fan ${index + 1}` }),
  );

async function show(business: ProviderBusiness = aBusiness(), words = GENERAL_WORDS) {
  await act(async () =>
    render(
      <ProviderLocaleProvider>
        <BusinessContext.Provider
          value={{ business, replace: vi.fn(), reload: vi.fn(), refresh: vi.fn() }}
        >
          <BusinessWordsContext.Provider value={words}>
            <TodayBranch summary={aBranch({ id: "branch-1", name: "Jayanagar" })}>
              <p>attention</p>
            </TodayBranch>
          </BusinessWordsContext.Provider>
        </BusinessContext.Provider>
      </ProviderLocaleProvider>,
    ),
  );
}
const status = () => screen.queryByRole("region", { name: "Live status: Jayanagar" });
const products = () => screen.getByRole("region", { name: "Products and services" });
const rows = () => within(products()).queryAllByRole("listitem");

beforeEach(() => {
  auth.session = signedIn();
  hours.readSchedule.mockReset().mockResolvedValue(found(aSchedule()));
  hours.readLiveStatusOptions.mockReset().mockResolvedValue(found(OPTIONS));
  readOffers.mockReset().mockResolvedValue(offers(numbered(2)));
});

describe("the live status", () => {
  it("can be set from here, for the branch it names", async () => {
    await show();

    const buttons = within(status()!).getAllByRole("button", { name: /vailable|Busy/ });
    expect(buttons.map((button) => button.textContent)).toEqual([
      "Available",
      "Busy",
      "Unavailable",
    ]);
    expect(within(status()!).getByText(/^4 hours/, { selector: "strong" })).toBeInTheDocument();
  });

  it("S-77: isn't read or shown for a catalog editor", async () => {
    await show(aBusiness({ roles: ["CATALOG_EDITOR"] }));

    expect(status()).toBeNull();
    expect(hours.readSchedule).not.toHaveBeenCalled();
    expect(rows()).toHaveLength(2);
  });

  it("says it couldn't be read, and reads it again", async () => {
    hours.readSchedule.mockResolvedValueOnce({ status: "unavailable" });
    await show();
    expect(within(status()!).queryByRole("button", { name: "Busy" })).toBeNull();

    await act(async () =>
      fireEvent.click(within(status()!).getByRole("button", { name: "Try again" })),
    );

    expect(within(status()!).getByRole("button", { name: "Busy" })).toBeInTheDocument();
  });

  it("waits without words until it is read", async () => {
    hours.readSchedule.mockReturnValue(new Promise(() => {}));
    await show();

    expect(status()!.querySelector("[aria-busy=true]")).not.toBeNull();
  });
});

describe("the products", () => {
  it("are the first five, each to its editor, with its price, status and stock", async () => {
    readOffers.mockResolvedValue(offers(numbered(6)));
    await show();

    expect(rows()).toHaveLength(5);
    expect(within(rows()[0]).getByRole("link", { name: "Fan 1" })).toHaveAttribute(
      "href",
      "/provider/b/business-1/branches/branch-1/catalog/offer-1",
    );
    expect(rows()[0]).toHaveTextContent(/₹[\d,]+ · Published/);
    expect(within(rows()[0]).getByText("In stock")).toHaveClass("state", "good");
    expect(
      within(products()).getByRole("link", { name: "See all products and services" }),
    ).toHaveAttribute("href", "/provider/b/business-1/branches/branch-1/catalog");
  });

  it("have no stock to show for a service, and no colour for one never set", async () => {
    const service = anOffer({ id: "s", title: "Repair", stock: null });
    const unset = anOffer({ id: "u", title: "Tap" });
    readOffers.mockResolvedValue(
      offers([service, { ...unset, stock: { ...unset.stock!, status: null } }]),
    );
    await show();

    expect(rows()[0].querySelector(".state")).toBeNull();
    expect(rows()[1].querySelector(".state")).toHaveClass("plain");
  });

  it("can be added by those who may create", async () => {
    await show();
    expect(
      within(products()).getByRole("link", { name: "Add a product or service" }),
    ).toHaveAttribute("href", "/provider/b/business-1/branches/branch-1/catalog/new");
  });

  it("can't be added while the business isn't verified", async () => {
    await show(aBusiness({ verificationStatus: "PENDING" }));

    expect(screen.queryByRole("link", { name: "Add a product or service" })).toBeNull();
  });

  it("say when there are none, and stand after what needs attention", async () => {
    readOffers.mockResolvedValue(offers([]));
    await show();

    expect(products()).toHaveTextContent("No products or services here yet.");
    const attention = screen.getByText("attention");
    expect(attention.compareDocumentPosition(products())).toBe(Node.DOCUMENT_POSITION_FOLLOWING);
  });

  it("are a PG's rooms, in its own words (BUG-054)", async () => {
    readOffers.mockResolvedValue(offers([]));
    await show(aBusiness(), { kind: "stay", isStay: true });

    const rooms = within(screen.getByRole("region", { name: "Rooms" }));
    expect(rooms.getByText("No rooms here yet.")).toBeVisible();
    expect(rooms.getByRole("link", { name: "Add a room type" })).toBeVisible();
    expect(rooms.getByRole("link", { name: "See all rooms" })).toBeVisible();
  });

  it("say they couldn't be read, and are read again", async () => {
    readOffers.mockResolvedValueOnce({ status: "unavailable" });
    await show();
    expect(rows()).toHaveLength(0);

    await act(async () =>
      fireEvent.click(within(products()).getByRole("button", { name: "Try again" })),
    );

    expect(rows()).toHaveLength(2);
  });

  it("ask to sign in again when the session is refused, back to this page", async () => {
    readOffers.mockResolvedValue({ status: "signed-out" });
    await show();

    expect(within(products()).getByRole("link", { name: /sign in/i })).toHaveAttribute(
      "href",
      `/en/signin?returnTo=${encodeURIComponent("/provider/b/business-1")}`,
    );
  });
});
