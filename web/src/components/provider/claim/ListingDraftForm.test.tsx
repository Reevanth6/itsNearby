import { act, fireEvent, render, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import ClaimStatusPage from "@/app/(console)/provider/claims/[claimId]/page";
import type { Claim, ClaimsOutcome, ListingDraft, ListingWords } from "@/lib/claims-api";
import { fieldErrors } from "@/test/field-errors";
import { aClaim } from "../claim-fixtures";
import { ProviderLocaleProvider } from "../ProviderLocale";

// ST-119 slice 7 (PROV-02.1, DEC-105; design §4): while our team checks a claim on a listing that
// exists, its claimant prepares what the listing should say.

const auth = vi.hoisted(() => ({
  session: {
    status: "signed-in",
    user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
  },
}));
vi.mock("@/lib/auth", () => ({ useSession: () => auth.session, restoreSession: vi.fn() }));
vi.mock("next/navigation", () => ({
  useParams: () => ({ claimId: "claim-1" }),
  usePathname: () => "/provider/claims/claim-1",
}));
type Keep = (
  id: string,
  words: ListingWords,
  version: number | null,
  guard: unknown,
) => Promise<ClaimsOutcome<ListingDraft>>;
const api = vi.hoisted(() => ({
  readClaim: vi.fn<(id: string) => Promise<ClaimsOutcome<Claim>>>(),
  keepListingDraft: vi.fn<Keep>(),
}));
vi.mock("@/lib/claims-api", () => api);
vi.mock("@/lib/provider-api", () => ({ saveLanguage: vi.fn() }));
// A file added there reads the claim again, as an upload does.
vi.mock("./EvidenceSection", () => ({
  EvidenceSection: ({ onReload }: { onReload: () => void }) => (
    <button onClick={onReload}>add a file</button>
  ),
}));

const listing: ListingDraft = {
  displayName: "Lakshmi Stores",
  description: "Rice and pulses",
  website: null,
};
const kept: ListingDraft = {
  displayName: "Lakshmi Stores & Provisions",
  description: "Rice, pulses and coconuts",
  website: null,
  keptAt: "2026-12-28T05:40:00Z",
  version: 1,
};
const claimWith = (listingDraft: ListingDraft, status = "SUBMITTED") =>
  aClaim({ status, listingDraft });
const found = <T,>(value: T): ClaimsOutcome<T> => ({ status: "found", value });

async function open(claim: Claim) {
  api.readClaim.mockResolvedValue(found(claim));
  await act(async () =>
    render(
      <ProviderLocaleProvider>
        <ClaimStatusPage />
      </ProviderLocaleProvider>,
    ),
  );
}

const WEBSITE = "Website (starts with https://)";
const card = () => screen.getByRole("region", { name: "Get your listing ready" });
const box = (name: string) => screen.getByLabelText<HTMLInputElement>(name);
const nameBox = () => box("Business name");
const type = (name: string, value: string) => fireEvent.change(box(name), { target: { value } });
const keepButton = () => screen.getByRole("button", { name: "Keep for later" });
const press = (name: string | RegExp) =>
  act(async () => fireEvent.click(screen.getByRole("button", { name })));
const keep = () => press("Keep for later");
const keptLine = () => within(card()).getByRole("status").textContent;

/** Reads the claim again, as after a file was added, and finds this one. */
async function readAgain(claim: Claim) {
  api.readClaim.mockResolvedValue(found(claim));
  await press("add a file");
}

let isOnline: boolean;

beforeEach(() => {
  isOnline = true;
  vi.spyOn(navigator, "onLine", "get").mockImplementation(() => isOnline);
  api.readClaim.mockReset();
  api.keepListingDraft
    .mockReset()
    .mockImplementation(async (_, words, version) =>
      found({ ...words, keptAt: "2026-12-29T07:15:00Z", version: (version ?? 0) + 1 }),
    );
});

describe("the card", () => {
  it.each(["DRAFT", "SUBMITTED", "IN_REVIEW", "INFO_REQUESTED", "APPEALED"])(
    "stands under the documents and over Withdraw while the claim is %s",
    async (status) => {
      await open(claimWith(listing, status));
      const files = screen.getByRole("button", { name: "add a file" });
      // An appeal can't be withdrawn: what happened comes next.
      const next =
        screen.queryByRole("region", { name: "Withdraw claim" }) ??
        screen.getByRole("region", { name: "What happened" });
      const { DOCUMENT_POSITION_FOLLOWING } = Node;
      expect(files.compareDocumentPosition(card())).toBe(DOCUMENT_POSITION_FOLLOWING);
      expect(card().compareDocumentPosition(next)).toBe(DOCUMENT_POSITION_FOLLOWING);
    },
  );

  it("isn't there for a claim that takes no draft, or from an API that has none", async () => {
    await open(aClaim({ status: "SUBMITTED" }));
    expect(screen.getByRole("button", { name: "add a file" })).toBeVisible();
    expect(screen.queryByText("Get your listing ready")).toBeNull();
  });

  it("starts from the listing's words, says who sees them and claims nothing is kept", async () => {
    await open(claimWith(listing));
    expect(card()).toHaveTextContent(
      "Customers go on seeing the listing as it is. What you write here is yours alone: once " +
        "you're verified, you check it and publish it.",
    );
    expect(nameBox()).toHaveValue("Lakshmi Stores");
    expect(box("Description")).toHaveValue("Rice and pulses");
    expect(box("Description")).toHaveAccessibleDescription("15 of 2000 characters");
    expect(box(WEBSITE)).toHaveValue("");
    expect(keptLine()).toBe("");
    // Not the page's main button: nothing is published here.
    expect(keepButton()).toHaveClass("secondary");
  });

  it("opens with what was kept, and when", async () => {
    await open(claimWith({ ...kept, description: null, website: "https://lakshmi.in" }));
    expect(nameBox()).toHaveValue("Lakshmi Stores & Provisions");
    expect(box("Description")).toHaveValue("");
    expect(box(WEBSITE)).toHaveValue("https://lakshmi.in");
    expect(keptLine()).toBe("Kept on 28 Dec 2026, 11:10 am");
  });
});

describe("keeping it", () => {
  it("keeps the three fields whole, says when, and names the version the next time", async () => {
    await open(claimWith(listing));
    type("Business name", "Lakshmi Provisions");
    type("Description", "");
    await keep();
    const guard = expect.objectContaining({ userId: "user-1" });
    expect(api.keepListingDraft).toHaveBeenCalledExactlyOnceWith(
      "claim-1",
      { displayName: "Lakshmi Provisions", description: "", website: "" },
      null,
      guard,
    );
    expect(keptLine()).toBe("Kept on 29 Dec 2026, 12:45 pm");

    // What is typed since isn't kept, so the line goes until it is.
    type(WEBSITE, "https://lakshmi.in");
    expect(keptLine()).toBe("");
    await keep();
    expect(api.keepListingDraft).toHaveBeenLastCalledWith(
      "claim-1",
      { displayName: "Lakshmi Provisions", description: "", website: "https://lakshmi.in" },
      1,
      guard,
    );
    expect(keptLine()).toBe("Kept on 29 Dec 2026, 12:45 pm");
  });

  it("locks the fields while it is sent, and shows the words as they were stored", async () => {
    let answer: (outcome: ClaimsOutcome<ListingDraft>) => void = () => {};
    api.keepListingDraft.mockReturnValue(new Promise((resolve) => (answer = resolve)));
    await open(claimWith(kept));
    await keep();
    expect(nameBox()).toBeDisabled();
    expect(keepButton()).toBeDisabled();
    expect(keepButton()).toHaveAttribute("aria-busy", "true");
    // Empty while it is sent, so that the same minute's line is announced again.
    expect(keptLine()).toBe("");
    await act(async () => answer(found({ ...kept, displayName: "Trimmed", version: 2 })));
    expect(nameBox()).toHaveValue("Trimmed");
    expect(nameBox()).toBeEnabled();
    expect(keptLine()).toBe("Kept on 28 Dec 2026, 11:10 am");
  });

  it("can't be pressed offline", async () => {
    isOnline = false;
    await open(claimWith(listing));
    expect(keepButton()).toBeDisabled();
  });
});

describe("what can't be kept", () => {
  it("is said at the fields without sending, until each is right", async () => {
    await open(claimWith(listing));
    type("Business name", "L");
    type("Description", "x".repeat(2001));
    type(WEBSITE, "lakshmi.in");
    await keep();
    expect(api.keepListingDraft).not.toHaveBeenCalled();
    expect(fieldErrors()).toEqual([
      "Use at least 2 characters.",
      "Use at most 2000 characters.",
      "Enter a web address that starts with https://",
    ]);
    expect(nameBox()).toHaveFocus();
    type("Business name", "Lakshmi");
    expect(fieldErrors()).toHaveLength(2);
  });

  it("is said at its field, with the focus there, when only the API can tell", async () => {
    api.keepListingDraft.mockResolvedValue({
      status: "invalid",
      fields: [{ field: "description", code: "contact_details_not_allowed" }],
    });
    await open(claimWith(listing));
    type("Description", "Call 98450 12345");
    await keep();
    expect(fieldErrors()).toHaveLength(1);
    expect(box("Description")).toHaveFocus();
    expect(box("Description")).toHaveValue("Call 98450 12345");
    expect(within(card()).queryByRole("alert")).toBeNull();
    type("Description", "Call us");
    expect(fieldErrors()).toEqual([]);
  });

  it("leaves what was typed, and says why nothing was kept", async () => {
    api.keepListingDraft.mockResolvedValue({ status: "offline" });
    await open(claimWith(kept));
    type("Business name", "Lakshmi");
    await keep();
    expect(within(card()).getByRole("alert")).toHaveTextContent("You're offline");
    expect(nameBox()).toHaveValue("Lakshmi");
    expect(keptLine()).toBe("");
  });
});

describe("when the claim is read again", () => {
  it("keeps what is typed, from one status of the claim to the next", async () => {
    await open(claimWith(listing, "DRAFT"));
    type("Business name", "Lakshmi Provisions");
    await readAgain(claimWith({ ...listing }, "INFO_REQUESTED"));
    expect(screen.getByRole("textbox", { name: "Your reply" })).toBeVisible();
    expect(nameBox()).toHaveValue("Lakshmi Provisions");
    await readAgain(claimWith({ ...listing }));
    expect(screen.queryByRole("textbox", { name: "Your reply" })).toBeNull();
    expect(nameBox()).toHaveValue("Lakshmi Provisions");
  });

  it("shows what another device kept meanwhile, unless something is typed here", async () => {
    await open(claimWith(listing));
    await readAgain(claimWith(kept));
    expect(nameBox()).toHaveValue("Lakshmi Stores & Provisions");
    expect(keptLine()).toBe("Kept on 28 Dec 2026, 11:10 am");

    type("Business name", "Mine");
    await readAgain(claimWith({ ...kept, displayName: "Theirs", version: 2 }));
    expect(nameBox()).toHaveValue("Mine");
    // The version these words started from goes along, so the API refuses to replace the newer.
    await keep();
    expect(api.keepListingDraft.mock.calls[0]![2]).toBe(1);
  });

  it("isn't taken back by a read that is older than what was just kept", async () => {
    await open(claimWith(kept));
    type("Business name", "Just kept");
    await keep();
    await readAgain(claimWith({ ...kept }));
    expect(nameBox()).toHaveValue("Just kept");
  });

  it("offers the latest when another device was first, taken on that press alone", async () => {
    api.keepListingDraft.mockResolvedValueOnce({ status: "refused", code: "version_conflict" });
    await open(claimWith(kept));
    type("Business name", "Mine");
    await keep();
    expect(within(card()).getByRole("alert")).toHaveTextContent(
      "This claim has changed. Reload to see the latest.",
    );
    expect(nameBox()).toHaveValue("Mine");

    const theirs = { ...kept, displayName: "Theirs", version: 2 };
    api.readClaim.mockResolvedValue(found(claimWith(theirs)));
    await press(/Reload the latest/);
    expect(screen.getByRole("heading", { name: "Get your listing ready" })).toHaveFocus();
    expect(within(card()).queryByRole("alert")).toBeNull();
    expect(nameBox()).toHaveValue("Theirs");

    // The read after that is an ordinary one.
    type("Business name", "Mine again");
    await readAgain(claimWith({ ...theirs, displayName: "Later", version: 3 }));
    expect(nameBox()).toHaveValue("Mine again");
  });
});
