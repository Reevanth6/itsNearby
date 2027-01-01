import { act, cleanup, fireEvent, render, screen, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import ClaimStatusPage from "@/app/(console)/provider/claims/[claimId]/page";
import type { Session } from "@/lib/auth";
import { BRAND_NAME } from "@/lib/brand";
import type { AppealBody, Claim, ClaimsOutcome } from "@/lib/claims-api";
import { fieldErrors } from "@/test/field-errors";
import { aClaim, anEvidence } from "../claim-fixtures";
import { ProviderLocaleProvider } from "../ProviderLocale";

// Every write names the signed-in person (security S-48).
const PERSON = expect.objectContaining({ userId: "user-1" });

// ST-053 slice f, SCR-WP-03 (design §27.2, §28.3 U30, U35–U39, U41; DEC-059 items 2 and 3;
// AC-f3, AC-f4, AC-f5, AC-f6): a claim's status, its one next action and its history. An approved
// one is in ClaimPage.approved.test.tsx.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
vi.mock("next/navigation", () => ({
  useParams: () => ({ claimId: "claim-1" }),
  usePathname: () => "/provider/claims/claim-1",
}));
const api = vi.hoisted(() => ({
  readClaim: vi.fn<(id: string) => Promise<ClaimsOutcome<Claim>>>(),
  submitClaim: vi.fn<(id: string, key: string) => Promise<ClaimsOutcome<Claim>>>(),
  withdrawClaim: vi.fn<(id: string, key: string) => Promise<ClaimsOutcome<Claim>>>(),
  appealClaim:
    vi.fn<(id: string, appeal: AppealBody, key: string) => Promise<ClaimsOutcome<Claim>>>(),
  respondToClaim:
    vi.fn<
      (id: string, note: string, evidenceIds: readonly string[]) => Promise<ClaimsOutcome<Claim>>
    >(),
  removeEvidence: vi.fn(),
}));
vi.mock("@/lib/claims-api", () => api);
vi.mock("@/lib/provider-api", () => ({ saveLanguage: vi.fn(() => Promise.resolve(true)) }));
// The upload has its own tests (EvidenceUpload.test.tsx).
vi.mock("./EvidenceUpload", () => ({ EvidenceUpload: () => <p>upload form</p> }));

function signedIn(id = "user-1", preferredLocale = "en"): Session {
  return {
    status: "signed-in",
    user: { id, phoneMasked: "+91******0001", displayName: null, preferredLocale },
  };
}

const page = () => (
  <ProviderLocaleProvider>
    <ClaimStatusPage />
  </ProviderLocaleProvider>
);

async function renderPage(claim: Claim | ClaimsOutcome<Claim> = aClaim()) {
  api.readClaim.mockResolvedValue(
    "status" in claim && !("id" in claim) ? claim : { status: "found", value: claim as Claim },
  );
  return act(async () => render(page()));
}

const found = (claim: Claim): ClaimsOutcome<Claim> => ({ status: "found", value: claim });
const bill = anEvidence();
const photo = anEvidence({ id: "evidence-2", evidenceType: "STOREFRONT_PHOTO" });

beforeEach(() => {
  auth.session = signedIn();
  for (const call of Object.values(api)) call.mockReset();
  // jsdom has the element but not its modal behaviour: stand in for the browser's.
  HTMLDialogElement.prototype.showModal = function (this: HTMLDialogElement) {
    this.setAttribute("open", "");
  };
  HTMLDialogElement.prototype.close = function (this: HTMLDialogElement) {
    this.removeAttribute("open");
  };
});

afterEach(() => {
  Reflect.deleteProperty(HTMLDialogElement.prototype, "showModal");
  Reflect.deleteProperty(HTMLDialogElement.prototype, "close");
});

const replyBox = () => screen.getByRole("textbox", { name: "Your reply" });

describe("reading the claim", () => {
  it("asks a guest to sign in and come back to this claim, reading nothing", async () => {
    auth.session = { status: "guest", user: null };
    await renderPage();
    expect(screen.getByRole("link", { name: "Sign in to manage your business" })).toHaveAttribute(
      "href",
      "/en/signin?returnTo=%2Fprovider%2Fclaims%2Fclaim-1",
    );
    expect(api.readClaim).not.toHaveBeenCalled();
  });

  it("says another person's or an unknown claim is not found (403 and 404 alike)", async () => {
    await renderPage({ status: "not-found" });
    expect(screen.getByRole("alert")).toHaveTextContent("We can't find this page");
  });

  it("offers a retry when the claim couldn't be read", async () => {
    await renderPage({ status: "offline" });
    api.readClaim.mockResolvedValue(found(aClaim()));
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Try again" })));
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent(
      "Your claim: Lakshmi Stores",
    );
  });

  it("asks to sign in again when the session ended before the read", async () => {
    await renderPage({ status: "signed-out" });
    expect(screen.getByRole("link", { name: "Sign in to manage your business" })).toBeVisible();
  });

  it("drops the last person's late claim after a sign-out", async () => {
    let late: (outcome: ClaimsOutcome<Claim>) => void = () => {};
    api.readClaim.mockReturnValue(new Promise((resolve) => (late = resolve)));
    const { rerender } = await act(async () => render(page()));
    auth.session = { status: "guest", user: null };
    await act(async () => rerender(page()));
    await act(async () => late(found(aClaim())));
    expect(screen.queryByRole("heading", { level: 1 })).toBeNull();
  });

  it("U35: leads with the status, titles the page, lists the history, latest marked", async () => {
    const history = [
      { status: "DRAFT", at: "2026-12-18T05:00:00Z" },
      { status: "SUBMITTED", at: "2026-12-18T06:00:00Z" },
    ];
    await renderPage(aClaim({ status: "SUBMITTED", history }));
    expect(screen.getByText("Status: Submitted – waiting for review")).toBeVisible();
    expect(document.title).toBe(`Your claim – Lakshmi Stores – ${BRAND_NAME}`);
    const items = within(screen.getByRole("region", { name: "What happened" })).getAllByRole(
      "listitem",
    );
    expect(items[0]).toHaveTextContent("Not submitted yet – 18 Dec 2026, 10:30 am");
    expect(items[0]).not.toHaveAttribute("aria-current");
    expect(items[1]).toHaveAttribute("aria-current", "step");
    expect(items[1].querySelector("time")).toHaveAttribute("datetime", "2026-12-18T06:00:00Z");
  });

  it("names a status it has no words for by its code", async () => {
    await renderPage(
      aClaim({ status: "ON_HOLD", history: [{ status: "ON_HOLD", at: "2026-12-18T05:00:00Z" }] }),
    );
    expect(screen.getByText("Status: ON_HOLD")).toBeVisible();
  });
});

describe("a draft (AC-f3)", () => {
  it("U37: says what is still needed; Submit says it again with focus, sends nothing", async () => {
    await renderPage(aClaim({ evidence: [bill] }));
    expect(screen.getByText("Still needed: Add a photo of your shop front.")).toBeVisible();
    expect(screen.getByText("upload form")).toBeVisible();
    await act(async () =>
      fireEvent.click(screen.getByRole("button", { name: "Submit for review" })),
    );
    const summary = screen.getByRole("group", { name: "Not submitted. Fix 1 item:" });
    expect(summary).toHaveTextContent("Add a photo of your shop front.");
    expect(summary).toHaveFocus();
    expect(api.submitClaim).not.toHaveBeenCalled();
  });

  it("DEC-128: a file that the team deleted still leaves its kind needed", async () => {
    await renderPage(aClaim({ evidence: [bill, photo] }));
    expect(screen.queryByText(/still needed|Still needed/)).toBeNull();
    cleanup();
    await renderPage(aClaim({ evidence: [{ ...bill, deletedReason: "SHOWS_AADHAAR" }, photo] }));
    expect(screen.getByText(/still needed|Still needed/)).toBeInTheDocument();
  });

  it("DEC-099: says until when it can be submitted, and what goes then", async () => {
    const line =
      "Submit it by 18 Mar 2027. After that we close it and delete its files and your note.";
    const submitBy = "2027-03-18T05:00:00Z";
    await renderPage(aClaim({ evidence: [bill], submitBy }));
    expect(screen.getByText(line)).toBeVisible();
    expect(screen.getByText(/Still needed/)).toBeVisible();
    cleanup();
    await renderPage(aClaim({ evidence: [bill, photo], submitBy }));
    expect(screen.getByText(line)).toBeVisible();
    expect(screen.queryByText(/Still needed/)).toBeNull();
  });

  it.each([null, undefined])("says no date when the API gives none (%s)", async (submitBy) => {
    await renderPage(aClaim({ submitBy }));
    expect(screen.queryByText(/Submit it by/)).toBeNull();
  });

  it("submits with its key, then says Sent with focus on the summary", async () => {
    await renderPage(aClaim({ evidence: [bill, photo] }));
    expect(screen.queryByText(/Still needed/)).toBeNull();
    api.submitClaim.mockResolvedValue(
      found(aClaim({ status: "SUBMITTED", evidence: [bill, photo] })),
    );
    await act(async () =>
      fireEvent.click(screen.getByRole("button", { name: "Submit for review" })),
    );
    expect(api.submitClaim).toHaveBeenCalledWith("claim-1", expect.any(String), PERSON);
    expect(
      screen.getByText("Status: Submitted – waiting for review").closest("[tabindex]"),
    ).toHaveFocus();
    expect(screen.getAllByRole("status").map((region) => region.textContent)).toContain("Sent");
  });

  it("§12, U56: offline, Submit is disabled and the page says why, once", async () => {
    Object.defineProperty(navigator, "onLine", { configurable: true, get: () => false });
    try {
      await renderPage(aClaim({ evidence: [bill, photo] }));
      expect(screen.getByRole("button", { name: "Submit for review" })).toBeDisabled();
      expect(screen.getAllByText("You're offline – changes can't be saved now.")).toHaveLength(1);
    } finally {
      Object.defineProperty(navigator, "onLine", { configurable: true, get: () => true });
    }
  });

  it("sends a retry of the same submission with the same key", async () => {
    await renderPage(aClaim({ evidence: [bill, photo] }));
    api.submitClaim.mockResolvedValue({ status: "offline" });
    const button = screen.getByRole("button", { name: "Submit for review" });
    await act(async () => fireEvent.click(button));
    expect(screen.getByRole("alert")).toHaveTextContent("You're offline");
    await act(async () => fireEvent.click(button));
    const [first, second] = api.submitClaim.mock.calls.map((call) => call[1]);
    expect(second).toBe(first);
  });

  it("§27.3: a second tab's submit (422) says the claim changed and reads it again", async () => {
    await renderPage(aClaim({ evidence: [bill, photo] }));
    api.submitClaim.mockResolvedValue({ status: "refused", code: "invalid_state_transition" });
    await act(async () =>
      fireEvent.click(screen.getByRole("button", { name: "Submit for review" })),
    );
    expect(screen.getByRole("alert")).toHaveTextContent(
      "This claim has changed. Reload to see the latest.",
    );
    api.readClaim.mockResolvedValue(found(aClaim({ status: "SUBMITTED" })));
    await act(async () =>
      fireEvent.click(screen.getByRole("button", { name: /Reload the latest/ })),
    );
    expect(screen.getByText("Status: Submitted – waiting for review")).toBeVisible();
  });

  it("DEC-100: the sheet of a claim never submitted says that its files and note go", async () => {
    await renderPage(aClaim());
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Withdraw claim" })));
    expect(screen.getByRole("dialog")).toHaveAccessibleDescription(
      "We'll delete its files and your note, and this can't be undone. Your business stays as it " +
        "is, and you can start a new claim later.",
    );
    fireEvent.click(screen.getByRole("button", { name: "Keep my claim" }));
    expect(api.withdrawClaim).not.toHaveBeenCalled();
  });

  it("U39: withdraws through the sheet, which says what happens", async () => {
    await renderPage(aClaim({ status: "SUBMITTED" }));
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Withdraw claim" })));
    const sheet = screen.getByRole("dialog", { name: "Withdraw your claim for Lakshmi Stores?" });
    expect(sheet).toHaveAccessibleDescription(
      /We'll stop reviewing it. Your business stays as it is/,
    );
    api.withdrawClaim.mockResolvedValue(found(aClaim({ status: "WITHDRAWN" })));
    await act(async () => fireEvent.click(within(sheet).getByRole("button", { name: "Withdraw" })));
    expect(api.withdrawClaim).toHaveBeenCalledWith("claim-1", expect.any(String), PERSON);
    expect(screen.getByText("Status: Withdrawn by you")).toBeVisible();
    // U58: the status line says what happened, not "Sent".
    expect(screen.getAllByRole("status").map((region) => region.textContent)).toContain(
      "Claim withdrawn",
    );
    expect(screen.getByRole("link", { name: "Start a new claim" })).toHaveAttribute(
      "href",
      "/provider/onboarding",
    );
  });

  it("keeps the claim when the sheet's safe button is chosen", async () => {
    await renderPage(aClaim());
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Withdraw claim" })));
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Keep my claim" })));
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(api.withdrawClaim).not.toHaveBeenCalled();
  });

  it("a refused withdrawal keeps the sheet open and says why inside it", async () => {
    await renderPage(aClaim());
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Withdraw claim" })));
    api.withdrawClaim.mockResolvedValue({ status: "offline" });
    const sheet = screen.getByRole("dialog");
    await act(async () => fireEvent.click(within(sheet).getByRole("button", { name: "Withdraw" })));
    expect(screen.getByRole("dialog")).toBe(sheet);
    expect(within(sheet).getByRole("alert")).toHaveTextContent("You're offline");
    // Said once, in the sheet: the page behind it is inert.
    expect(screen.getAllByRole("alert")).toHaveLength(1);
    await act(async () => fireEvent.click(within(sheet).getByRole("button", { name: /Keep/ })));
    expect(screen.getByRole("alert")).toHaveTextContent("You're offline");
  });

  it("drops an action's late answer once another person is signed in", async () => {
    const { rerender } = await renderPage(aClaim({ evidence: [bill, photo] }));
    let late: (outcome: ClaimsOutcome<Claim>) => void = () => {};
    api.submitClaim.mockReturnValue(new Promise((resolve) => (late = resolve)));
    await act(async () =>
      fireEvent.click(screen.getByRole("button", { name: "Submit for review" })),
    );
    auth.session = signedIn("user-2");
    api.readClaim.mockResolvedValue({ status: "not-found" });
    await act(async () => rerender(page()));
    await act(async () => late(found(aClaim({ status: "SUBMITTED" }))));
    expect(screen.queryByText("Status: Submitted – waiting for review")).toBeNull();
  });
});

describe("waiting for review", () => {
  it.each(["SUBMITTED", "IN_REVIEW", "APPEALED"])(
    "%s says how long review takes",
    async (status) => {
      await renderPage(aClaim({ status, evidence: [bill] }));
      expect(
        screen.getByText(
          "We usually review within 3 working days. Your listing doesn't change meanwhile.",
        ),
      ).toBeVisible();
      expect(screen.queryByText("upload form")).toBeNull();
      expect(
        screen.queryByRole("button", {
          name: "Remove Electricity or water bill with the shop's address",
        }),
      ).toBeNull();
    },
  );

  it.each([
    ["SUBMITTED", true],
    ["IN_REVIEW", true],
    ["APPEALED", false],
  ])("%s can be withdrawn: %s (SM-02: never during an appeal)", async (status, canWithdraw) => {
    await renderPage(aClaim({ status }));
    expect(screen.queryByRole("button", { name: "Withdraw claim" }) !== null).toBe(canWithdraw);
  });
});

describe("information requested", () => {
  const requested = (overrides: Partial<Claim> = {}) =>
    aClaim({
      status: "INFO_REQUESTED",
      infoRequested: "Please add the bill.\nThe one with the shop's address.",
      respondBy: "2027-01-01T10:00:00Z",
      history: [
        { status: "DRAFT", at: "2026-12-18T05:00:00Z" },
        { status: "INFO_REQUESTED", at: "2026-12-19T05:00:00Z" },
      ],
      evidence: [bill, anEvidence({ id: "evidence-3", createdAt: "2026-12-19T06:00:00Z" })],
      ...overrides,
    });

  it("U36, U41: says by when; the team's note is labelled plain text with its breaks", async () => {
    await renderPage(requested());
    expect(screen.getByText("Reply by 1 Jan 2027.")).toBeVisible();
    const note = screen.getByRole("region", { name: "Message from our team" });
    const text = within(note).getByText(/Please add the bill/);
    expect(text).toHaveClass("provider-note");
    expect(text).toHaveAttribute("dir", "auto");
    expect(text.textContent).toBe("Please add the bill.\nThe one with the shop's address.");
    expect(within(note).queryByRole("link")).toBeNull();
  });

  it("never renders the note as HTML (S-38)", async () => {
    await renderPage(requested({ infoRequested: "<a href='https://evil.example'>click</a>" }));
    const note = screen.getByRole("region", { name: "Message from our team" });
    expect(within(note).queryByRole("link")).toBeNull();
    expect(note).toHaveTextContent("<a href='https://evil.example'>click</a>");
  });

  it("offers Remove only for files added since the request (API-40.19b)", async () => {
    await renderPage(requested());
    expect(screen.getAllByRole("button", { name: /^Remove / })).toHaveLength(1);
  });

  it.each([
    ["MORE_EVIDENCE_NEEDED", "Add another document that shows you run this business."],
    ["UNREADABLE_DOCUMENT", "We couldn't read one of your files."],
    ["NAME_MISMATCH", "The name on your document"],
  ])("U50: says why the team asks (%s) above the date", async (code, line) => {
    await renderPage(requested({ decisionReasonCode: code }));
    expect(screen.getByText(line, { exact: false })).toBeVisible();
  });

  it("DEC-128: says that the team deleted a file and why, and offers nothing on it", async () => {
    await renderPage(
      aClaim({
        status: "INFO_REQUESTED",
        history: [{ status: "INFO_REQUESTED", at: "2026-12-17T05:00:00Z" }],
        evidence: [anEvidence({ deletedReason: "SHOWS_AADHAAR" })],
      }),
    );
    expect(
      screen.getByText(/Our team deleted this file because it showed an Aadhaar number\./),
    ).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /^Remove/ })).toBeNull();
    expect(screen.getByText(/^0 of 5/)).toBeInTheDocument();
  });

  it("U51: an empty reply focuses the reply box", async () => {
    await renderPage(requested());
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Send" })));
    expect(replyBox()).toHaveFocus();
  });

  it("U49: reading the claim again keeps the page, so File removed is still said", async () => {
    await renderPage(requested());
    api.removeEvidence.mockResolvedValue({ status: "found", value: true });
    let answer: (outcome: ClaimsOutcome<Claim>) => void = () => {};
    api.readClaim.mockReturnValue(new Promise((resolve) => (answer = resolve)));
    const remove = screen.getByRole("button", { name: /^Remove / });
    await act(async () => fireEvent.click(remove));
    expect(api.readClaim).toHaveBeenCalledTimes(2);
    expect(screen.getByText("File removed")).toBeVisible();
    expect(screen.getByRole("heading", { level: 1 })).toBeVisible();
    await act(async () => answer(found(requested())));
    expect(screen.getByText("File removed")).toBeVisible();
  });

  it("asks for a reply, then sends it with the files added since the request", async () => {
    await renderPage(requested());
    const send = screen.getByRole("button", { name: "Send" });
    await act(async () => fireEvent.click(send));
    expect(replyBox()).toHaveAccessibleDescription(/Write a reply\./);
    expect(api.respondToClaim).not.toHaveBeenCalled();
    fireEvent.change(replyBox(), { target: { value: "  Added the bill. " } });
    expect(fieldErrors()).toEqual([]);
    expect(screen.getByText("18 of 1000 characters")).toBeVisible();
    api.respondToClaim.mockResolvedValue(found(aClaim({ status: "IN_REVIEW" })));
    await act(async () => fireEvent.click(send));
    expect(api.respondToClaim).toHaveBeenCalledWith(
      "claim-1",
      "Added the bill.",
      ["evidence-3"],
      PERSON,
    );
    expect(screen.getByText("Status: Being reviewed")).toBeVisible();
  });

  it("S-38: Send is disabled while a reply is on its way", async () => {
    await renderPage(requested());
    api.respondToClaim.mockReturnValue(new Promise(() => {}));
    fireEvent.change(replyBox(), { target: { value: "Done" } });
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Send" })));
    expect(screen.getByRole("button", { name: "Send" })).toBeDisabled();
  });

  it("leaves the deadline out when the API gives none, and the note when it is blank", async () => {
    await renderPage(requested({ respondBy: null, infoRequested: "  " }));
    expect(screen.queryByText(/Reply by/)).toBeNull();
    expect(screen.queryByRole("region", { name: "Message from our team" })).toBeNull();
  });
});

describe("a rejected claim (U30, DEC-059 item 2)", () => {
  const rejected = (overrides: Partial<Claim> = {}) =>
    aClaim({
      status: "REJECTED",
      decisionReasonCode: "MISMATCH",
      decisionNote: "The bill names another shop.",
      ...overrides,
    });

  it("U51: a short appeal focuses the reason box", async () => {
    await renderPage(rejected({ appealable: true, appealBy: "2027-01-18T10:00:00Z" }));
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Send appeal" })));
    expect(screen.getByLabelText("Why should we look again?")).toHaveFocus();
  });

  it("gives the reason's line and the note, and takes an appeal until its date", async () => {
    await renderPage(rejected({ appealable: true, appealBy: "2027-01-18T10:00:00Z" }));
    expect(
      screen.getByText("The details in your documents don't match this business."),
    ).toBeVisible();
    expect(screen.getByText("The bill names another shop.")).toBeVisible();
    expect(screen.getByText("You can appeal until 18 Jan 2027.")).toBeVisible();
    const reason = screen.getByLabelText("Why should we look again?");
    expect(reason).toHaveAccessibleDescription(
      /Someone who didn't make this decision will review it/,
    );
    fireEvent.change(reason, { target: { value: "Too short" } });
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Send appeal" })));
    expect(reason).toHaveAccessibleDescription(/Write at least 20 characters\./);
    expect(api.appealClaim).not.toHaveBeenCalled();
    fireEvent.change(reason, { target: { value: "Still short" } });
    expect(fieldErrors()).toEqual(["Write at least 20 characters."]);
    fireEvent.change(reason, { target: { value: "The bill is for this shop, at its old name." } });
    expect(fieldErrors()).toEqual([]);
    api.appealClaim.mockResolvedValue(found(aClaim({ status: "APPEALED" })));
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Send appeal" })));
    expect(api.appealClaim).toHaveBeenCalledWith(
      "claim-1",
      { reason: "The bill is for this shop, at its old name.", evidenceIds: [] },
      expect.any(String),
      PERSON,
    );
    expect(screen.getByText("Status: Appeal sent – being reviewed again")).toBeVisible();
  });

  it("says the claim changed when the appeal is no longer allowed (422)", async () => {
    await renderPage(rejected({ appealable: true, appealBy: "2027-01-18T10:00:00Z" }));
    fireEvent.change(screen.getByLabelText("Why should we look again?"), {
      target: { value: "Please look again at the bill I sent." },
    });
    api.appealClaim.mockResolvedValue({ status: "refused", code: "appeal_not_allowed" });
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Send appeal" })));
    expect(screen.getByRole("alert")).toHaveTextContent(
      "This claim has changed. Reload to see the latest.",
    );
  });

  it.each([
    ["APPEALED", "You've already appealed this decision."],
    ["WINDOW_PASSED", "The 30 days to appeal have passed."],
    ["BUSINESS_VERIFIED", "This business is now verified, so this decision can't be appealed."],
  ])("says why it can't be appealed: %s", async (appealClosedReason, line) => {
    await renderPage(rejected({ appealClosedReason }));
    expect(screen.getByText(line)).toBeVisible();
    expect(screen.queryByRole("button", { name: "Send appeal" })).toBeNull();
  });

  it("AC-f5 as DEC-059 changed it: a rival's approval says so and points at support", async () => {
    await renderPage(
      rejected({
        decisionReasonCode: "CONFLICT_RESOLVED",
        decisionNote: null,
        appealClosedReason: "BUSINESS_VERIFIED",
      }),
    );
    expect(screen.getByText(/This business has been verified for someone else/)).toBeVisible();
    expect(screen.getByRole("link", { name: "Contact support" })).toHaveAttribute(
      "href",
      "/en/grievance",
    );
  });

  it.each([
    ["NO_NEW_EVIDENCE", "Your appeal had nothing new, so the decision stays."],
    ["DECISION_CONFIRMED", "We checked again, and the decision stays."],
    ["SOMETHING_NEW", "See the message from our team."],
  ])(
    "has a line for the appeal's decision %s, and for a code it doesn't know",
    async (code, line) => {
      await renderPage(rejected({ decisionReasonCode: code }));
      expect(screen.getByText(line)).toBeVisible();
    },
  );

  it("no reason line without a code, nothing on an appeal it can't explain", async () => {
    await renderPage(rejected({ decisionReasonCode: null, appealClosedReason: null }));
    expect(screen.getByText("Status: Not approved")).toBeVisible();
    expect(screen.queryByText(/appeal/i)).toBeNull();
  });
});

describe("closed", () => {
  it.each([
    ["EXPIRED", "Closed – we didn't hear from you in time", false],
    ["REVOKED", "Verification withdrawn", true],
  ])("%s says so and offers a new claim", async (status, line, hasSupport) => {
    await renderPage(aClaim({ status }));
    expect(screen.getByText(`Status: ${line}`)).toBeVisible();
    expect(screen.getByRole("link", { name: "Start a new claim" })).toBeVisible();
    expect(screen.queryByRole("link", { name: "Contact support" }) !== null).toBe(hasSupport);
  });
});

describe("in Kannada (AC-f6)", () => {
  it("says every part of a rejected claim in Kannada, with Kannada dates", async () => {
    auth.session = signedIn("user-1", "kn");
    await renderPage(
      aClaim({
        status: "REJECTED",
        decisionReasonCode: "NAME_MISMATCH",
        appealable: true,
        appealBy: "2027-01-18T10:00:00Z",
      }),
    );
    expect(screen.getByText("ಸ್ಥಿತಿ: ಅನುಮೋದನೆ ಆಗಿಲ್ಲ")).toBeVisible();
    expect(screen.getByText(/ನಿಮ್ಮ ದಾಖಲೆಯಲ್ಲಿನ ಹೆಸರು ವ್ಯಾಪಾರದ ಹೆಸರಿಗಿಂತ ಬೇರೆ ಇದೆ/)).toBeVisible();
    expect(screen.getByText(/ರವರೆಗೆ ಮೇಲ್ಮನವಿ ಸಲ್ಲಿಸಬಹುದು\./)).toBeVisible();
    expect(screen.getByRole("button", { name: "ಮೇಲ್ಮನವಿ ಕಳುಹಿಸಿ" })).toBeVisible();
  });
});

describe("the UX review of slice f", () => {
  it("U59: the header leads back to the businesses and claims", async () => {
    await renderPage();
    expect(screen.getByRole("link", { name: "Your businesses and claims" })).toHaveAttribute(
      "href",
      "/provider",
    );
  });

  it("U59: a duplicate's rejection links to step 1, to find the listing", async () => {
    await renderPage(aClaim({ status: "REJECTED", decisionReasonCode: "DUPLICATE" }));
    expect(screen.getByRole("link", { name: "Find the listing" })).toHaveAttribute(
      "href",
      "/provider/onboarding",
    );
  });

  it("U57: the business's name is isolated, and marked Kannada when it is", async () => {
    await renderPage(aClaim({ target: { businessId: "business-1", name: "ಲಕ್ಷ್ಮಿ ಸ್ಟೋರ್ಸ್" } }));
    const name = screen.getByRole("heading", { level: 1 }).querySelector("bdi");
    expect(name).toHaveTextContent("ಲಕ್ಷ್ಮಿ ಸ್ಟೋರ್ಸ್");
    expect(name).toHaveAttribute("lang", "kn");
  });

  it("U58: a second action's line is cleared first, so it is announced again", async () => {
    await renderPage(aClaim({ evidence: [bill, photo] }));
    const lines: string[] = [];
    const region = screen
      .getAllByRole("status")
      .find((item) => item.parentElement?.querySelector("h1") !== null) as HTMLElement;
    // Each change the DOM saw, in order (the observer reports after the fact, so read its records).
    const observer = new MutationObserver((records) => {
      for (const record of records) {
        const text = (nodes: NodeList) => [...nodes].map((node) => node.textContent).join("");
        if (record.type === "characterData") lines.push(record.target.textContent ?? "");
        else lines.push(`${text(record.removedNodes)}>${text(record.addedNodes)}`);
      }
    });
    observer.observe(region, { childList: true, characterData: true, subtree: true });
    api.submitClaim.mockResolvedValue(found(aClaim({ status: "DRAFT", evidence: [bill, photo] })));
    const submit = screen.getByRole("button", { name: "Submit for review" });
    await act(async () => fireEvent.click(submit));
    api.submitClaim.mockResolvedValue(found(aClaim({ status: "DRAFT", evidence: [bill] })));
    await act(async () => fireEvent.click(submit));
    observer.disconnect();
    expect(lines).toEqual([">Sent", "Sent>", ">Sent"]);
  });
});
