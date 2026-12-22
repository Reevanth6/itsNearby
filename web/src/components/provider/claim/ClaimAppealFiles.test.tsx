import { act, fireEvent, render, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import ClaimStatusPage from "@/app/(console)/provider/claims/[claimId]/page";
import type { Session } from "@/lib/auth";
import type { AppealBody, Claim, ClaimsOutcome } from "@/lib/claims-api";
import { aClaim, anEvidence } from "../claim-fixtures";
import { ProviderLocaleProvider } from "../ProviderLocale";

// ST-093 slice w (design §5, DEC-066): a rejected claim takes new files while it can be appealed,
// the appeal sends them, and each reply or appeal counts its own 5.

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
  appealClaim:
    vi.fn<(id: string, appeal: AppealBody, key: string) => Promise<ClaimsOutcome<Claim>>>(),
  respondToClaim:
    vi.fn<
      (id: string, note: string, evidenceIds: readonly string[]) => Promise<ClaimsOutcome<Claim>>
    >(),
  removeEvidence: vi.fn<(claimId: string, evidenceId: string) => Promise<ClaimsOutcome<true>>>(),
  submitClaim: vi.fn(),
  withdrawClaim: vi.fn(),
}));
vi.mock("@/lib/claims-api", () => api);
vi.mock("@/lib/provider-api", () => ({ saveLanguage: vi.fn(() => Promise.resolve(true)) }));
// The upload has its own tests (EvidenceUpload.test.tsx).
vi.mock("./EvidenceUpload", () => ({ EvidenceUpload: () => <p>upload form</p> }));

const signedIn: Session = {
  status: "signed-in",
  user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
};

const REJECTED_AT = "2026-12-20T05:00:00Z";
const before = (id: string) => anEvidence({ id, createdAt: "2026-12-18T05:30:00Z" });
const after = (id: string) => anEvidence({ id, createdAt: "2026-12-21T05:30:00Z" });
const REASON = "The bill is for this shop, at its old name.";

function rejected(overrides: Partial<Claim> = {}): Claim {
  return aClaim({
    status: "REJECTED",
    decisionReasonCode: "MISMATCH",
    appealable: true,
    appealBy: "2027-01-19T05:00:00Z",
    history: [
      { status: "SUBMITTED", at: "2026-12-18T06:00:00Z" },
      { status: "REJECTED", at: REJECTED_AT },
    ],
    ...overrides,
  });
}

async function renderPage(claim: Claim) {
  api.readClaim.mockResolvedValue({ status: "found", value: claim });
  return act(async () =>
    render(
      <ProviderLocaleProvider>
        <ClaimStatusPage />
      </ProviderLocaleProvider>,
    ),
  );
}

const files = () => screen.getByRole("region", { name: "Your documents" });
const sendAppeal = () =>
  act(async () => fireEvent.click(screen.getByRole("button", { name: "Send appeal" })));
const writeReason = () =>
  fireEvent.change(screen.getByLabelText("Why should we look again?"), {
    target: { value: REASON },
  });

beforeEach(() => {
  auth.session = signedIn;
  for (const call of Object.values(api)) call.mockReset();
});

describe("a rejected claim that can be appealed (DEC-066 items 1 and 2)", () => {
  it("lists every file, counts and removes only those since the rejection", async () => {
    await renderPage(rejected({ evidence: [before("e-old"), after("e-new")] }));
    expect(
      within(files()).getByText(
        "You can add up to 5 new files to send with your appeal. You can also appeal without them.",
      ),
    ).toBeVisible();
    expect(within(files()).getByText("1 of 5 new files")).toBeVisible();
    expect(within(files()).getAllByRole("listitem")).toHaveLength(2);
    expect(within(files()).getAllByRole("button", { name: /^Remove/ })).toHaveLength(1);
    expect(within(files()).getByText("upload form")).toBeVisible();
    // W-UX3: the new file is named as new; the one turned down is not.
    const [old, added] = within(files()).getAllByRole("listitem");
    expect(added).toHaveTextContent(/– New\. Added,/);
    expect(old).not.toHaveTextContent("New.");
  });

  it("sends the new files with the appeal, sorted, and says how many go", async () => {
    await renderPage(rejected({ evidence: [after("e-9"), before("e-old"), after("e-2")] }));
    // W-UX1: what goes is read with the button that sends it.
    expect(screen.getByRole("button", { name: "Send appeal" })).toHaveAccessibleDescription(
      "2 new files go with your appeal.",
    );
    expect(screen.getByLabelText("Why should we look again?")).toHaveAccessibleDescription(
      /Add any new files above first\./,
    );
    writeReason();
    api.appealClaim.mockResolvedValue({ status: "found", value: aClaim({ status: "APPEALED" }) });
    await sendAppeal();
    expect(api.appealClaim).toHaveBeenCalledWith(
      "claim-1",
      { reason: REASON, evidenceIds: ["e-2", "e-9"] },
      expect.any(String),
      expect.objectContaining({ userId: "user-1" }),
    );
  });

  it("says one new file goes, in the singular", async () => {
    await renderPage(rejected({ evidence: [after("e-1")] }));
    expect(screen.getByText("1 new file goes with your appeal.")).toBeVisible();
  });

  it("sends an appeal with no files, and says none go (DEC-066 item 3)", async () => {
    await renderPage(rejected({ evidence: [before("e-old")] }));
    expect(screen.getByText("No new files go with your appeal.")).toBeVisible();
    writeReason();
    api.appealClaim.mockResolvedValue({ status: "found", value: aClaim({ status: "APPEALED" }) });
    await sendAppeal();
    expect(api.appealClaim.mock.calls[0][1]).toEqual({ reason: REASON, evidenceIds: [] });
  });

  it("takes no sixth new file, whatever the claim held before", async () => {
    const old = ["o-1", "o-2", "o-3"].map(before);
    const added = ["n-1", "n-2", "n-3", "n-4", "n-5"].map(after);
    await renderPage(rejected({ evidence: [...old, ...added] }));
    expect(within(files()).getByText("5 of 5 new files")).toBeVisible();
    expect(
      within(files()).getByText("An appeal holds at most 5 new files. Remove one to add another."),
    ).toBeVisible();
    expect(within(files()).queryByText("upload form")).toBeNull();
  });

  it("counts every file when the claim's history has no rejection line", async () => {
    await renderPage(rejected({ evidence: [before("e-1")], history: [] }));
    expect(within(files()).getByText("1 of 5 new files")).toBeVisible();
  });
});

describe("the appeal's attempt key (design §4.7)", () => {
  it("keeps the key for the same reason and files, and changes it when a file goes", async () => {
    const claim = rejected({ evidence: [after("e-1"), after("e-2")] });
    await renderPage(claim);
    writeReason();
    api.appealClaim.mockResolvedValue({ status: "offline" });
    await sendAppeal();
    await sendAppeal();
    const [first, retry] = api.appealClaim.mock.calls.map((call) => call[2]);
    expect(retry).toBe(first);
    api.removeEvidence.mockResolvedValue({ status: "found", value: true });
    api.readClaim.mockResolvedValue({
      status: "found",
      value: { ...claim, evidence: [after("e-2")] },
    });
    const removeFirst = within(files()).getAllByRole("button", { name: /^Remove/ })[0];
    await act(async () => fireEvent.click(removeFirst));
    expect(screen.getByText("1 new file goes with your appeal.")).toBeVisible();
    await sendAppeal();
    const third = api.appealClaim.mock.calls[2];
    expect(third[1]).toEqual({ reason: REASON, evidenceIds: ["e-2"] });
    expect(third[2]).not.toBe(first);
  });
});

describe("a rejected claim that can't be appealed", () => {
  it("shows what was turned down, read-only", async () => {
    await renderPage(
      rejected({
        appealable: false,
        appealBy: null,
        appealClosedReason: "WINDOW_PASSED",
        evidence: [before("e-old"), after("e-late")],
      }),
    );
    expect(within(files()).getAllByRole("listitem")).toHaveLength(2);
    expect(within(files()).queryByRole("button", { name: /^Remove/ })).toBeNull();
    expect(within(files()).queryByText(/of 5/)).toBeNull();
    expect(within(files()).queryByText("upload form")).toBeNull();
    expect(screen.queryByRole("button", { name: "Send appeal" })).toBeNull();
  });

  it("says no files are kept, not that none are added yet (W-UX7)", async () => {
    await renderPage(rejected({ appealable: false, appealBy: null, evidence: [] }));
    expect(within(files()).getByText("No files are kept with this claim.")).toBeVisible();
    expect(within(files()).queryByText("No files added yet.")).toBeNull();
  });
});

describe("a reply's own 5 (DEC-066 item 4)", () => {
  const requested = (evidence = [before("o-1")]) =>
    aClaim({
      status: "INFO_REQUESTED",
      infoRequested: "Send the bill.",
      evidence,
      history: [
        { status: "SUBMITTED", at: "2026-12-18T06:00:00Z" },
        { status: "INFO_REQUESTED", at: REJECTED_AT },
      ],
    });

  it("counts the files since the request, so a claim with 5 still takes a reply's", async () => {
    await renderPage(
      requested(["o-1", "o-2", "o-3", "o-4", "o-5"].map(before).concat(after("n-1"))),
    );
    expect(
      within(files()).getByText("Add any files our team asked for. You can add up to 5 new files."),
    ).toBeVisible();
    expect(within(files()).getByText("1 of 5 new files")).toBeVisible();
    expect(within(files()).getByText("upload form")).toBeVisible();
  });

  it("takes no sixth new file in a reply, and says so for a reply (W-UX4)", async () => {
    await renderPage(requested(["n-1", "n-2", "n-3", "n-4", "n-5"].map(after)));
    expect(
      within(files()).getByText("A reply holds at most 5 new files. Remove one to add another."),
    ).toBeVisible();
    expect(within(files()).queryByText("upload form")).toBeNull();
  });

  it("names only the new files in the reply", async () => {
    await renderPage(requested([before("o-1"), after("n-1")]));
    fireEvent.change(screen.getByRole("textbox", { name: "Your reply" }), {
      target: { value: "Here it is." },
    });
    api.respondToClaim.mockResolvedValue({
      status: "found",
      value: aClaim({ status: "IN_REVIEW" }),
    });
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Send" })));
    expect(api.respondToClaim.mock.calls[0][2]).toEqual(["n-1"]);
  });
});

describe("a claim under review", () => {
  it("lists its files without a count, as a claim can hold more than 5 in all", async () => {
    await renderPage(aClaim({ status: "SUBMITTED", evidence: [before("e-1")] }));
    expect(within(files()).getAllByRole("listitem")).toHaveLength(1);
    expect(within(files()).queryByText(/of 5/)).toBeNull();
  });
});
