import { act, fireEvent, render, screen } from "@testing-library/react";
import { useState } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { ClaimsOutcome } from "@/lib/claims-api";
import type { BusinessChanges, ProviderBusiness, ProviderOutcome } from "@/lib/provider-api";
import { BusinessProfileForm } from "./BusinessProfileForm";
import { aBusiness, aClaimDraft } from "./fixtures";
import { ProviderLocaleProvider } from "./ProviderLocale";
import { BusinessContext } from "./useProviderBusiness";

// ST-119 slice 7 (PROV-02.1, INV-04, DEC-105; design §4.3): once verified, the owner finds what
// they wrote while the claim was checked in the profile's form. Only their Save publishes it.

const auth = vi.hoisted(() => ({
  session: {
    status: "signed-in",
    user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
  },
}));
vi.mock("@/lib/auth", () => ({ useSession: () => auth.session, restoreSession: vi.fn() }));
vi.mock("next/navigation", () => ({ usePathname: () => "/provider/b/business-1/profile" }));

type Update = (
  business: ProviderBusiness,
  changes: BusinessChanges,
) => Promise<ProviderOutcome<ProviderBusiness>>;
const provider = vi.hoisted(() => ({ updateBusiness: vi.fn<Update>(), saveLanguage: vi.fn() }));
vi.mock("@/lib/provider-api", () => provider);
const claims = vi.hoisted(() => ({
  deleteListingDraft: vi.fn<(id: string, guard: unknown) => Promise<ClaimsOutcome<true>>>(),
}));
vi.mock("@/lib/claims-api", () => claims);

const WEBSITE = "Website (starts with https://)";
const OWN_WORDS = "Use the listing's own words";
const guard = expect.objectContaining({ userId: "user-1" });

const drafted = (overrides: Partial<ProviderBusiness> = {}) =>
  aBusiness({ website: "https://meera.in", claimDraft: aClaimDraft(), ...overrides });

function Shell({ first }: { first: ProviderBusiness }) {
  const [business, setBusiness] = useState(first);
  return (
    <BusinessContext.Provider
      value={{ business, replace: setBusiness, reload: vi.fn(), refresh: vi.fn() }}
    >
      <BusinessProfileForm categoryNames={[]} />
    </BusinessContext.Provider>
  );
}

const open = (business: ProviderBusiness) =>
  act(async () =>
    render(
      <ProviderLocaleProvider>
        <Shell first={business} />
      </ProviderLocaleProvider>,
    ),
  );

const card = () =>
  screen.queryByRole("region", { name: "You wrote this while we checked your claim" });
const box = (name: string) => screen.getByLabelText<HTMLInputElement>(name);
const type = (name: string, value: string) => fireEvent.change(box(name), { target: { value } });
const button = (name: string) => screen.getByRole("button", { name });
const press = (name: string) => act(async () => fireEvent.click(button(name)));

let isOnline: boolean;

beforeEach(() => {
  isOnline = true;
  vi.spyOn(navigator, "onLine", "get").mockImplementation(() => isOnline);
  claims.deleteListingDraft.mockReset().mockResolvedValue({ status: "found", value: true });
  // As the API answers: the draft is still there until it is deleted.
  provider.updateBusiness.mockReset().mockImplementation(async (business, changes) => ({
    status: "found",
    value: { ...business, ...changes, version: business.version + 1 },
  }));
});

describe("the owner's own words, after the approval", () => {
  it("stand in the form under the card, and nothing is sent before the Save", async () => {
    await open(drafted());
    expect(card()).toHaveTextContent("Customers don't see it yet. Check it below and press Save.");
    expect(card()!.compareDocumentPosition(screen.getByRole("form"))).toBe(
      Node.DOCUMENT_POSITION_FOLLOWING,
    );
    expect(box("Business name")).toHaveValue("Meera Boutique");
    expect(box("Description")).toHaveValue("Blouses, alterations and pickup");
    // They were never told that the listing has a website, so it isn't taken off.
    expect(box(WEBSITE)).toHaveValue("https://meera.in");
    expect(button("Save")).toBeEnabled();
    expect(provider.updateBusiness).not.toHaveBeenCalled();
    expect(claims.deleteListingDraft).not.toHaveBeenCalled();
  });

  it("go with the Save as they stand then, and are deleted after it, once", async () => {
    await open(drafted());
    type("Description", "Blouses and pickup");
    await press("Save");
    expect(provider.updateBusiness).toHaveBeenCalledExactlyOnceWith(
      expect.objectContaining({ version: 4 }),
      { displayName: "Meera Boutique", description: "Blouses and pickup" },
    );
    expect(claims.deleteListingDraft).toHaveBeenCalledExactlyOnceWith("claim-1", guard);
    expect(screen.getByText("Saved")).toBeVisible();
    expect(card()).toBeNull();

    type("Description", "Blouses");
    await press("Save");
    expect(claims.deleteListingDraft).toHaveBeenCalledOnce();
  });

  it("are saved all the same when the delete fails, and nobody is asked again now", async () => {
    claims.deleteListingDraft.mockResolvedValue({ status: "unavailable" });
    await open(drafted());
    await press("Save");
    expect(screen.getByText("Saved")).toBeVisible();
    expect(card()).toBeNull();
    expect(screen.queryByRole("alert")).toBeNull();
  });

  it("stay for the next try when the Save is refused", async () => {
    provider.updateBusiness.mockResolvedValue({ status: "unavailable" });
    await open(drafted());
    await press("Save");
    expect(card()).not.toBeNull();
    expect(box("Business name")).toHaveValue("Meera Boutique");
    expect(claims.deleteListingDraft).not.toHaveBeenCalled();
  });

  it("stay when a waiting rename is taken back, which isn't their Save", async () => {
    const pendingName = { displayName: "Meera", displayNameKn: null, requestedAt: "t" };
    await open(drafted({ pendingName }));
    await press("Keep the current name");
    expect(provider.updateBusiness).toHaveBeenCalledOnce();
    expect(card()).not.toBeNull();
    expect(claims.deleteListingDraft).not.toHaveBeenCalled();
  });

  it("aren't offered when the listing has them already, and go with the next Save", async () => {
    const listed = { displayName: "Meera Tailors", description: "Blouses and alterations" };
    await open(drafted({ claimDraft: aClaimDraft(listed) }));
    expect(card()).toBeNull();
    expect(button("Save")).toBeDisabled();
    type("Description", "Blouses");
    await press("Save");
    expect(claims.deleteListingDraft).toHaveBeenCalledOnce();
  });
});

describe("Use the listing's own words", () => {
  it("throws them away, shows the listing's, and keeps the Kannada name typed since", async () => {
    await open(drafted());
    type("Name in Kannada", "ಮೀರಾ");
    await press(OWN_WORDS);
    expect(claims.deleteListingDraft).toHaveBeenCalledExactlyOnceWith("claim-1", guard);
    expect(card()).toBeNull();
    expect(box("Business name")).toHaveValue("Meera Tailors");
    expect(box("Description")).toHaveValue("Blouses and alterations");
    expect(box(WEBSITE)).toHaveValue("https://meera.in");
    expect(box("Name in Kannada")).toHaveValue("ಮೀರಾ");
    // The button went with its card: the focus is on the form it was about.
    expect(screen.getByRole("form", { name: "Business profile" })).toHaveFocus();
    expect(provider.updateBusiness).not.toHaveBeenCalled();
  });

  it("locks the form while they are thrown away", async () => {
    let answer: (outcome: ClaimsOutcome<true>) => void = () => {};
    claims.deleteListingDraft.mockReturnValue(new Promise((resolve) => (answer = resolve)));
    await open(drafted());
    await press(OWN_WORDS);
    expect(button(OWN_WORDS)).toBeDisabled();
    expect(button(OWN_WORDS)).toHaveAttribute("aria-busy", "true");
    expect(button("Save")).toBeDisabled();
    expect(box("Description")).toBeDisabled();
    await act(async () => answer({ status: "found", value: true }));
    expect(box("Description")).toBeEnabled();
  });

  it("keeps them, and says why, when they couldn't be thrown away", async () => {
    claims.deleteListingDraft.mockResolvedValue({ status: "offline" });
    await open(drafted());
    await press(OWN_WORDS);
    expect(screen.getByRole("alert")).toHaveTextContent("You're offline");
    expect(card()).not.toBeNull();
    expect(box("Business name")).toHaveValue("Meera Boutique");
    expect(button(OWN_WORDS)).toBeEnabled();
  });

  it("can't be pressed offline", async () => {
    isOnline = false;
    await open(drafted());
    expect(button(OWN_WORDS)).toBeDisabled();
  });
});
