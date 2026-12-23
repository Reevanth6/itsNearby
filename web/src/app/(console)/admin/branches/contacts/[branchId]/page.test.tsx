import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { aContact } from "@/components/admin/branches/fixtures";
import type { Session } from "@/lib/auth";
import type {
  BranchDecision,
  BranchOutcome,
  ContactItem,
  DecisionSaved,
  ReviewKind,
} from "@/lib/branch-review-api";
import ContactCheckPage from "./page";

// ST-051 slice 5 (§26.4, UX §29, §31, DEC-053): one flagged phone change, marked as checked.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
vi.mock("next/navigation", () => ({ useParams: () => ({ branchId: "branch-2" }) }));

type Decide = (
  kind: ReviewKind,
  branchId: string,
  version: number,
  idempotencyKey: string,
  decision: BranchDecision,
) => Promise<BranchOutcome<DecisionSaved>>;

const api = vi.hoisted(() => ({
  findContact: vi.fn<(branchId: string) => Promise<BranchOutcome<ContactItem>>>(),
  decide: vi.fn<Decide>(),
}));
vi.mock("@/lib/branch-review-api", () => api);

const moderator: Session = {
  status: "signed-in",
  user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
};

beforeEach(() => {
  auth.session = moderator;
  api.findContact.mockReset().mockResolvedValue({ status: "done", value: aContact() });
  api.decide
    .mockReset()
    .mockResolvedValue({ status: "done", value: { branchId: "branch-2", version: 5 } });
});

async function renderPage() {
  return act(async () => render(<ContactCheckPage />));
}

async function click(name: string) {
  await act(async () => fireEvent.click(screen.getByRole("button", { name })));
}

describe("ContactCheckPage", () => {
  it("asks a guest to sign in and come back to this branch", async () => {
    auth.session = { status: "guest", user: null };
    await renderPage();
    expect(screen.getByRole("link", { name: "Sign in" })).toHaveAttribute(
      "href",
      expect.stringContaining(encodeURIComponent("/admin/branches/contacts/branch-2")),
    );
    expect(api.findContact).not.toHaveBeenCalled();
  });

  it("finds the branch in the phone list and says the phones are public already", async () => {
    await renderPage();
    expect(api.findContact).toHaveBeenCalledWith("branch-2");
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent(
      "Indiranagar, Ravi Hardware",
    );
    const facts = screen.getAllByRole("term")[0].closest("dl")!;
    expect(
      within(facts)
        .getAllByRole("definition")
        .map((value) => value.textContent),
    ).toEqual(["4th phone change in 30 days", expect.stringContaining("2026"), "4"]);
    expect(
      screen.getByText(
        "These phones are already shown to customers. Marking this as checked only removes it " +
          "from the list.",
      ),
    ).toBeVisible();
    expect(screen.getByRole("table", { name: "The phones customers see now" })).toBeVisible();
    expect(screen.getByRole("table", { name: "The last 5 phone changes" })).toBeVisible();
  });

  // Security S-15 and DEC-053 item 5: a takeover is escalated, not cleared, until ST-081.
  it("tells staff not to mark a takeover as checked", async () => {
    await renderPage();
    expect(
      screen.getByText(
        "If this looks like a takeover, don't mark it as checked. A Platform Admin can suspend " +
          "the " +
          "business and lock the account from the business's page.",
      ),
    ).toBeVisible();
  });

  it("marks the branch as checked after the confirm step, and focuses the outcome", async () => {
    await renderPage();
    await click("Mark as checked");
    expect(api.decide).not.toHaveBeenCalled();
    await click("Confirm");
    expect(api.decide).toHaveBeenCalledWith("contacts", "branch-2", 4, expect.any(String), {
      decision: "CLEAR",
      reasonCode: "PHONES_CONFIRMED",
      note: "",
    });
    const saved = screen.getByRole("heading", { name: "Decision saved" });
    await waitFor(() => expect(saved).toHaveFocus());
    expect(screen.getByRole("status")).toHaveTextContent("This branch is no longer in the list.");
    expect(screen.queryByRole("button", { name: "Mark as checked" })).not.toBeInTheDocument();
    expect(api.findContact).toHaveBeenCalledTimes(1);
  });

  it("explains a refusal of the decision", async () => {
    api.decide.mockResolvedValueOnce({ status: "refused", refusal: "conflict-of-interest" });
    await renderPage();
    await click("Mark as checked");
    await click("Confirm");
    expect(screen.getByRole("alert")).toHaveTextContent(
      "You hold a role on this business, so you can't decide its branch.",
    );
    expect(screen.getByRole("button", { name: "Mark as checked" })).toBeEnabled();
  });

  it("says a branch that left the list no longer needs a check", async () => {
    api.findContact.mockResolvedValue({ status: "refused", refusal: "not-found" });
    await renderPage();
    expect(screen.getByRole("alert")).toHaveTextContent("This branch no longer needs a check.");
  });
});
