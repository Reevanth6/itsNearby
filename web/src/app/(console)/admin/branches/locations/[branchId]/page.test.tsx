import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { aLocation } from "@/components/admin/branches/fixtures";
import type { Session } from "@/lib/auth";
import type {
  BranchDecision,
  BranchOutcome,
  DecisionSaved,
  LocationItem,
  ReviewKind,
} from "@/lib/branch-review-api";
import LocationCheckPage from "./page";

// ST-051 slice 5 (§26.4, UX §29, §31): one flagged shop location and the staff decision.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
const route = vi.hoisted(() => ({ branchId: "branch-1" }));
vi.mock("next/navigation", () => ({ useParams: () => ({ branchId: route.branchId }) }));

type Decide = (
  kind: ReviewKind,
  branchId: string,
  version: number,
  idempotencyKey: string,
  decision: BranchDecision,
) => Promise<BranchOutcome<DecisionSaved>>;

const api = vi.hoisted(() => ({
  findLocation: vi.fn<(branchId: string) => Promise<BranchOutcome<LocationItem>>>(),
  decide: vi.fn<Decide>(),
}));
vi.mock("@/lib/branch-review-api", () => api);

const moderator: Session = {
  status: "signed-in",
  user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
};

beforeEach(() => {
  auth.session = moderator;
  route.branchId = "branch-1";
  api.findLocation.mockReset().mockResolvedValue({ status: "done", value: aLocation() });
  api.decide
    .mockReset()
    .mockResolvedValue({ status: "done", value: { branchId: "branch-1", version: 8 } });
});

async function renderPage() {
  return act(async () => render(<LocationCheckPage />));
}

async function click(name: string) {
  await act(async () => fireEvent.click(screen.getByRole("button", { name })));
}

/** Chooses, gives a reason (and a note), and presses Save decision, then Confirm. */
async function decideWith(choice: string, reasonCode: string, note = "") {
  fireEvent.click(screen.getByRole("radio", { name: choice }));
  fireEvent.change(screen.getByRole("combobox", { name: "Reason" }), {
    target: { value: reasonCode },
  });
  fireEvent.change(screen.getByRole("textbox", { name: /Note for the audit log/ }), {
    target: { value: note },
  });
  await click("Save decision");
  await click("Confirm");
}

function keyOfCall(index: number): string {
  return api.decide.mock.calls[index][3];
}

describe("LocationCheckPage", () => {
  it("waits for the session, then for the branch", async () => {
    auth.session = { status: "unknown", user: null };
    const view = await renderPage();
    expect(screen.getByText("Loading…")).toHaveAttribute("aria-busy", "true");
    expect(api.findLocation).not.toHaveBeenCalled();
    view.unmount();

    auth.session = moderator;
    api.findLocation.mockReturnValue(new Promise(() => {}));
    await renderPage();
    expect(screen.getByText("Loading the branch…")).toHaveAttribute("aria-busy", "true");
    expect(api.findLocation).toHaveBeenCalledWith("branch-1");
  });

  it("asks a guest to sign in and come back to this branch", async () => {
    auth.session = { status: "guest", user: null };
    await renderPage();
    expect(screen.getByRole("heading", { level: 1, name: "Branch to check" })).toBeVisible();
    expect(screen.getByRole("link", { name: "Sign in" })).toHaveAttribute(
      "href",
      expect.stringContaining(encodeURIComponent("/admin/branches/locations/branch-1")),
    );
    expect(api.findLocation).not.toHaveBeenCalled();
  });

  it("says a branch that isn't in the list no longer needs a check", async () => {
    api.findLocation.mockResolvedValue({ status: "refused", refusal: "not-found" });
    await renderPage();
    expect(screen.getByRole("alert")).toHaveTextContent(
      "This branch no longer needs a check. Someone may have decided it, or the owner archived " +
        "it or changed it back.",
    );
    expect(screen.queryByRole("button")).not.toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Back to branches to check" })).toHaveAttribute(
      "href",
      "/admin/branches",
    );
  });

  it("offers to try again when the branch could not be read", async () => {
    api.findLocation.mockResolvedValueOnce({ status: "refused", refusal: "unavailable" });
    await renderPage();
    await click("Try again");
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent(
      "Jayanagar, Sri Lakshmi Stores",
    );
    expect(api.findLocation).toHaveBeenCalledTimes(2);
  });

  it("sends a staff member without the factor to the authenticator and back", async () => {
    api.findLocation.mockResolvedValue({ status: "refused", refusal: "factor-required" });
    await renderPage();
    expect(screen.getByRole("link", { name: "Enter your authenticator code" })).toHaveAttribute(
      "href",
      expect.stringContaining(encodeURIComponent("/admin/branches/locations/branch-1")),
    );
  });

  it("shows the flag, what customers see, both points and the recent changes", async () => {
    await renderPage();
    expect(screen.getByRole("link", { name: "Back to branches to check" })).toBeVisible();
    const facts = screen.getAllByRole("term")[0].closest("dl")!;
    expect(within(facts).getByText("Moved far from the current location")).toBeVisible();
    expect(within(facts).getByText("Published")).toBeVisible();
    expect(screen.getByText("Customers see the current location until you decide.")).toBeVisible();
    expect(
      screen.getByRole("table", { name: "The current and the proposed location" }),
    ).toBeVisible();
    expect(screen.getByRole("table", { name: "The last 5 location changes" })).toBeVisible();
    expect(screen.getByRole("group", { name: "Decision" })).toBeVisible();
  });

  it.each([
    [
      "DRAFT",
      "This branch isn't published. It can't be published until you decide.",
      "Draft (not published)",
    ],
    [
      "HIDDEN",
      "This branch isn't shown to customers now.",
      "Hidden by the owner (not shown to customers)",
    ],
    [
      "SUSPENDED",
      "This branch isn't shown to customers now.",
      "Suspended (not shown to customers)",
    ],
  ])("explains what a %s branch's decision means", async (status, context, label) => {
    api.findLocation.mockResolvedValue({ status: "done", value: aLocation({ status }) });
    await renderPage();
    expect(screen.getByText(new RegExp(context.replace(/[.()]/g, "\\$&")))).toBeVisible();
    expect(screen.getByText(label)).toBeVisible();
  });

  it("saves the decision, replaces the form with the outcome, and moves focus to it", async () => {
    await renderPage();
    await decideWith("Use the proposed location", "LOCATION_CONFIRMED");
    expect(api.decide).toHaveBeenCalledWith("locations", "branch-1", 7, expect.any(String), {
      decision: "CLEAR",
      reasonCode: "LOCATION_CONFIRMED",
      note: "",
    });
    const saved = screen.getByRole("heading", { name: "Decision saved" });
    await waitFor(() => expect(saved).toHaveFocus());
    expect(screen.getByRole("status")).toHaveTextContent("The proposed location is now shown.");
    expect(screen.queryByRole("group", { name: "Decision" })).not.toBeInTheDocument();
    expect(
      within(screen.getByRole("status")).getByRole("link", { name: "Back to branches to check" }),
    ).toHaveAttribute("href", "/admin/branches");
    // §29: the flag is gone, so a read now would say "no longer needs a check".
    expect(api.findLocation).toHaveBeenCalledTimes(1);
  });

  it.each([
    ["PUBLISHED", "Keep the current location", "OTHER", "The current location stays."],
    ["DRAFT", "Accept the location", "OWNER_CONFIRMED", "The owner can now publish the branch."],
    [
      "DRAFT",
      "Remove the flagged location",
      "SUSPECTED_TAKEOVER",
      "The flagged location was removed.",
    ],
    [
      "HIDDEN",
      "Use the proposed location",
      "LOCATION_CONFIRMED",
      "The proposed location is now the branch's location.",
    ],
  ])("on a %s branch, %s says what changed", async (status, choice, reasonCode, line) => {
    api.findLocation.mockResolvedValue({ status: "done", value: aLocation({ status }) });
    await renderPage();
    await decideWith(choice, reasonCode, "Checked with the owner");
    expect(screen.getByRole("status")).toHaveTextContent(line);
  });

  it("is disabled while the decision is sent", async () => {
    api.decide.mockReturnValue(new Promise(() => {}));
    await renderPage();
    await decideWith("Use the proposed location", "LOCATION_CONFIRMED");
    expect(screen.getByRole("button", { name: "Saving…" })).toBeDisabled();
  });

  // F9: one key per opened version: the same after a reload that finds the same version, and a
  // new one once the owner's change gave the branch a new version.
  it("reloads a changed branch on a 412 and decides with a new key", async () => {
    api.decide.mockResolvedValueOnce({ status: "refused", refusal: "changed" });
    await renderPage();
    await decideWith("Use the proposed location", "LOCATION_CONFIRMED");
    expect(screen.getByRole("alert")).toHaveTextContent(
      "The owner changed this branch since you opened it. Reload it and decide again.",
    );
    expect(screen.queryByRole("heading", { name: "Decision saved" })).not.toBeInTheDocument();

    api.findLocation.mockResolvedValue({ status: "done", value: aLocation({ version: 9 }) });
    await click("Reload the branch");
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    await decideWith("Use the proposed location", "LOCATION_CONFIRMED");
    expect(api.decide.mock.calls[1][2]).toBe(9);
    expect(keyOfCall(1)).not.toBe(keyOfCall(0));
  });

  it("keeps the key of the same opened version when the decision is tried again", async () => {
    api.decide.mockResolvedValueOnce({ status: "refused", refusal: "unavailable" });
    await renderPage();
    await decideWith("Keep the current location", "OTHER", "The pin is in a lake");
    expect(screen.getByRole("alert")).toHaveTextContent("The service isn't answering.");
    await click("Try again");
    await decideWith("Keep the current location", "OTHER", "The pin is in a lake");
    expect(api.decide).toHaveBeenCalledTimes(2);
    expect(keyOfCall(1)).toBe(keyOfCall(0));
    expect(screen.getByRole("heading", { name: "Decision saved" })).toBeVisible();
  });

  it("uses a new key for another branch", async () => {
    const view = await renderPage();
    api.decide.mockResolvedValueOnce({ status: "refused", refusal: "unavailable" });
    await decideWith("Use the proposed location", "LOCATION_CONFIRMED");
    route.branchId = "branch-9";
    api.findLocation.mockResolvedValue({
      status: "done",
      value: aLocation({ branchId: "branch-9" }),
    });
    await act(async () => view.rerender(<LocationCheckPage />));
    await decideWith("Use the proposed location", "LOCATION_CONFIRMED");
    expect(api.decide.mock.calls[1][1]).toBe("branch-9");
    expect(keyOfCall(1)).not.toBe(keyOfCall(0));
  });

  it.each([
    ["conflict-of-interest", "You hold a role on this business, so you can't decide its branch."],
    ["forbidden", "You don't have the role for this. Ask a Platform Admin."],
    ["invalid", "Something in the form isn't valid. Check the decision and the note."],
    ["not-found", "This branch no longer needs a check."],
  ] as const)("explains a refused decision: %s", async (refusal, text) => {
    api.decide.mockResolvedValueOnce({ status: "refused", refusal });
    await renderPage();
    await decideWith("Use the proposed location", "LOCATION_CONFIRMED");
    expect(screen.getByRole("alert")).toHaveTextContent(text);
    expect(screen.queryByRole("button", { name: /Reload|Try again/ })).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Save decision" })).toBeEnabled();
  });

  it("drops a decision's answer that comes after the page moved to another branch", async () => {
    let answer: (outcome: BranchOutcome<DecisionSaved>) => void = () => {};
    api.decide.mockReturnValueOnce(new Promise((resolve) => (answer = resolve)));
    const view = await renderPage();
    await decideWith("Use the proposed location", "LOCATION_CONFIRMED");

    route.branchId = "branch-9";
    api.findLocation.mockResolvedValue({
      status: "done",
      value: aLocation({ branchId: "branch-9", branchName: "Hebbal" }),
    });
    await act(async () => view.rerender(<LocationCheckPage />));
    await act(async () => answer({ status: "done", value: { branchId: "branch-1", version: 8 } }));
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("Hebbal");
    expect(screen.queryByRole("heading", { name: "Decision saved" })).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Save decision" })).toBeEnabled();
  });

  it("drops a read that answers after the page moved to another branch", async () => {
    let answer: (outcome: BranchOutcome<LocationItem>) => void = () => {};
    api.findLocation.mockReturnValueOnce(new Promise((resolve) => (answer = resolve)));
    const view = await renderPage();
    route.branchId = "branch-9";
    api.findLocation.mockReturnValueOnce(new Promise(() => {}));
    await act(async () => view.rerender(<LocationCheckPage />));
    await act(async () => answer({ status: "done", value: aLocation() }));
    expect(screen.getByText("Loading the branch…")).toBeVisible();
  });
});
