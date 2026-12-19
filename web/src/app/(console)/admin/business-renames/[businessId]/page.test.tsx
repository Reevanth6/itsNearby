import { act, fireEvent, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { aRename } from "@/components/admin/renames/fixtures";
import type { Session } from "@/lib/auth";
import type { BranchOutcome } from "@/lib/branch-review-api";
import type { RenameDecision, RenameItem, RenameSaved } from "@/lib/business-rename-api";
import NameCheckPage from "./page";

// ST-053 slice b0b (§21.3, §22.2, DEC-056): one waiting rename, its public facts, the decision.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
const route = vi.hoisted(() => ({ businessId: "business-1" }));
vi.mock("next/navigation", () => ({ useParams: () => route }));

type Decide = (
  item: RenameItem,
  idempotencyKey: string,
  decision: RenameDecision,
) => Promise<BranchOutcome<RenameSaved>>;

const api = vi.hoisted(() => ({
  findRename: vi.fn<(businessId: string) => Promise<BranchOutcome<RenameItem>>>(),
  decideRename: vi.fn<Decide>(),
}));
vi.mock("@/lib/business-rename-api", () => api);

const moderator: Session = {
  status: "signed-in",
  user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
};

beforeEach(() => {
  auth.session = moderator;
  route.businessId = "business-1";
  api.findRename.mockReset().mockResolvedValue({ status: "done", value: aRename() });
  api.decideRename
    .mockReset()
    .mockResolvedValue({ status: "done", value: { businessId: "business-1", version: 5 } });
});

async function renderPage() {
  return act(async () => render(<NameCheckPage />));
}

async function click(name: string) {
  await act(async () => fireEvent.click(screen.getByRole("button", { name })));
}

async function approve() {
  fireEvent.click(screen.getByRole("radio", { name: "Approve the new name" }));
  fireEvent.change(screen.getByRole("combobox", { name: "Reason" }), {
    target: { value: "MINOR_CHANGE" },
  });
  await click("Save decision");
  await click("Confirm");
}

describe("NameCheckPage", () => {
  it("asks a guest to sign in and come back to this name", async () => {
    auth.session = { status: "guest", user: null };
    await renderPage();
    expect(screen.getByRole("link", { name: "Sign in" })).toHaveAttribute(
      "href",
      expect.stringContaining(encodeURIComponent("/admin/business-renames/business-1")),
    );
    expect(api.findRename).not.toHaveBeenCalled();
  });

  it("shows both names and the public facts, and no previous name when there is none", async () => {
    await renderPage();
    expect(api.findRename).toHaveBeenCalledWith("business-1");
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent(
      "Name to check: Meera Couture",
    );
    expect(screen.getByText(/Meera Tailoring Works/)).toHaveTextContent("No Kannada name");
    expect(screen.getByText("ಮೀರಾ ಕುಟೂರ್")).toHaveAttribute("lang", "kn");
    expect(screen.getByText("Tailoring")).toBeVisible();
    expect(screen.getByText("Koramangala")).toBeVisible();
    expect(screen.queryByText("Name before the last approved rename")).not.toBeInTheDocument();
  });

  it("shows the name before the last approved rename, and that no locality is shown", async () => {
    api.findRename.mockResolvedValue({
      status: "done",
      value: aRename({
        localities: [],
        previous: {
          displayName: "Meera Stores",
          displayNameKn: null,
          replacedAt: "2026-11-01T06:00:00Z",
        },
      }),
    });
    await renderPage();
    expect(screen.getByText("Name before the last approved rename")).toBeVisible();
    expect(screen.getByText(/Meera Stores/)).toHaveTextContent("1 Nov 2026");
    expect(screen.getByText(/None shown/)).toBeVisible();
  });

  it("sends the decision once and shows the outcome in the form's place", async () => {
    await renderPage();
    await approve();
    expect(api.decideRename).toHaveBeenCalledTimes(1);
    expect(api.decideRename.mock.calls[0][0]).toEqual(aRename());
    expect(api.decideRename.mock.calls[0][2]).toEqual({
      decision: "APPROVE",
      reasonCode: "MINOR_CHANGE",
      note: "",
    });
    expect(screen.getByRole("heading", { name: "Decision saved" })).toHaveFocus();
    expect(screen.getByText("The new name is now shown.")).toBeVisible();
    expect(api.findRename).toHaveBeenCalledTimes(1);
  });

  it("says the current name stays after a reject", async () => {
    await renderPage();
    fireEvent.click(screen.getByRole("radio", { name: "Keep the current name" }));
    fireEvent.change(screen.getByRole("combobox", { name: "Reason" }), {
      target: { value: "MISLEADING" },
    });
    fireEvent.change(screen.getByRole("textbox", { name: /Note for the audit log/ }), {
      target: { value: "Uses a word customers would misread." },
    });
    await click("Save decision");
    await click("Confirm");
    expect(api.decideRename.mock.calls[0][2].decision).toBe("REJECT");
    expect(screen.getByText("The current name stays.")).toBeVisible();
  });

  it("waits for the session before it reads anything", async () => {
    auth.session = { status: "unknown", user: null };
    await renderPage();
    expect(screen.getByRole("main")).toHaveAttribute("aria-busy", "true");
    expect(api.findRename).not.toHaveBeenCalled();
  });

  it("keeps the key for a retry of the same rename after the service didn't answer", async () => {
    api.decideRename.mockResolvedValueOnce({ status: "refused", refusal: "unavailable" });
    await renderPage();
    await approve();
    expect(screen.getByRole("alert")).toHaveTextContent("The service isn't answering.");
    await approve();
    expect(api.decideRename.mock.calls[1][1]).toBe(api.decideRename.mock.calls[0][1]);
  });

  it("explains a changed rename and reloads it, with a new key for the new request", async () => {
    api.decideRename.mockResolvedValueOnce({ status: "refused", refusal: "changed" });
    await renderPage();
    await approve();
    expect(screen.getByRole("alert")).toHaveTextContent("The owner changed or withdrew this name");
    api.findRename.mockResolvedValue({
      status: "done",
      value: aRename({ requestedAt: "2026-12-19T05:00:00Z" }),
    });
    await click("Reload the name");
    expect(api.findRename).toHaveBeenCalledTimes(2);
    await approve();
    expect(api.decideRename.mock.calls[1][1]).not.toBe(api.decideRename.mock.calls[0][1]);
  });

  it("explains a name that no longer waits", async () => {
    api.findRename.mockResolvedValue({ status: "refused", refusal: "not-found" });
    await renderPage();
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("Name to check");
    expect(screen.getByRole("alert")).toHaveTextContent("This business has no new name waiting.");
    expect(screen.getByRole("link", { name: "Back to names to check" })).toHaveAttribute(
      "href",
      "/admin/business-renames",
    );
  });

  it("says a staff member with a stake in the business can't decide", async () => {
    api.decideRename.mockResolvedValueOnce({ status: "refused", refusal: "conflict-of-interest" });
    await renderPage();
    await approve();
    expect(screen.getByRole("alert")).toHaveTextContent("asked for this name");
  });

  it("drops a decision's answer that comes after the page moved to another business", async () => {
    let answer: (outcome: BranchOutcome<RenameSaved>) => void = () => {};
    api.decideRename.mockReturnValueOnce(new Promise((resolve) => (answer = resolve)));
    const view = await renderPage();
    await approve();

    route.businessId = "business-9";
    api.findRename.mockResolvedValue({
      status: "done",
      value: aRename({
        businessId: "business-9",
        pending: { displayName: "Ravi Hardware", displayNameKn: null },
      }),
    });
    await act(async () => view.rerender(<NameCheckPage />));
    await act(async () =>
      answer({ status: "done", value: { businessId: "business-1", version: 8 } }),
    );
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("Ravi Hardware");
    expect(screen.queryByRole("heading", { name: "Decision saved" })).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Save decision" })).toBeEnabled();
  });

  it("drops a read that answers after the page moved to another business", async () => {
    let answer: (outcome: BranchOutcome<RenameItem>) => void = () => {};
    api.findRename.mockReturnValueOnce(new Promise((resolve) => (answer = resolve)));
    const view = await renderPage();
    route.businessId = "business-9";
    api.findRename.mockReturnValueOnce(new Promise(() => {}));
    await act(async () => view.rerender(<NameCheckPage />));
    await act(async () => answer({ status: "done", value: aRename() }));
    expect(screen.getByText("Loading the name…")).toBeVisible();
  });
});
