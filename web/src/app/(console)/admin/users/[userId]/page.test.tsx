import { act, fireEvent, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { aStaffUser } from "@/components/admin/enforcement/fixtures";
import type * as EnforcementApi from "@/lib/enforcement-api";
import StaffUserPage from "./page";

// SCR-AD-14, the part R0 needs (ST-081 slice 3; design §5, §7).

const auth = vi.hoisted(() => ({
  session: { status: "signed-in", user: { id: "staff-1" } } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
vi.mock("next/navigation", () => ({ useParams: () => ({ userId: "user-9" }) }));
const api = vi.hoisted(() => ({
  readStaffUser: vi.fn<typeof EnforcementApi.readStaffUser>(),
  buyGrant: vi.fn<typeof EnforcementApi.buyGrant>(),
  enforce: vi.fn<typeof EnforcementApi.enforce>(),
}));
vi.mock("@/lib/enforcement-api", () => api);

const locked = aStaffUser({
  status: "LOCKED",
  isStaff: true,
  lock: { reasonCode: "NEW_CODE", note: null, at: "2026-12-23T06:00:00Z" },
});

beforeEach(() => {
  api.readStaffUser.mockReset().mockResolvedValue({ status: "done", value: aStaffUser() });
  api.buyGrant.mockReset().mockResolvedValue({ status: "done", value: "grant-1" });
  api.enforce.mockReset().mockResolvedValue({ status: "done", value: "LOCKED" });
});

const renderPage = () => act(async () => render(<StaffUserPage />));

async function press(name: string) {
  await act(async () => fireEvent.click(screen.getByRole("button", { name })));
}

describe("StaffUserPage", () => {
  it("shows the person masked, and their part in each business", async () => {
    const [business] = aStaffUser().businesses;
    api.readStaffUser.mockResolvedValue({
      status: "done",
      value: aStaffUser({
        businesses: [
          business,
          {
            ...business,
            id: "business-2",
            name: "HSR Bakery",
            roles: [],
            isCreator: false,
            isOwnerRoleMissing: true,
          },
          {
            ...business,
            id: "business-3",
            name: "Old shop",
            roles: ["BRANCH_MANAGER"],
            isCreator: false,
            claimStatus: null,
          },
        ],
      }),
    });
    await renderPage();
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("Person: +91XXXXXX3210");
    expect(screen.getAllByRole("listitem").map((item) => item.textContent)).toEqual([
      "Meera Tailoring, Active. Owner, Created the listing, Claim approved.",
      "HSR Bakery, Active. Claim approved. Approved as owner, but not given the role. " +
        "Unlocking the account gives it.",
      "Old shop, Active. Branch manager.",
    ]);
    expect(screen.getByRole("link", { name: "HSR Bakery" })).toHaveAttribute(
      "href",
      "/admin/businesses/business-2",
    );
    expect(screen.queryByText("Staff")).not.toBeInTheDocument();
  });

  it("locks the account, says so, and then shows why and how to undo it", async () => {
    await renderPage();
    api.readStaffUser.mockResolvedValue({ status: "done", value: locked });
    await press("Lock this account");
    expect(screen.getByText(/Their businesses stay visible/)).toBeVisible();
    fireEvent.change(screen.getByRole("combobox"), { target: { value: "ACCOUNT_COMPROMISED" } });
    fireEvent.change(screen.getByRole("textbox", { name: /Note/ }), {
      target: { value: "The owner called from another number." },
    });
    fireEvent.change(screen.getByRole("textbox", { name: /Code/ }), {
      target: { value: "123456" },
    });
    await press("Lock");
    expect(api.enforce.mock.calls[0][0]).toEqual({ kind: "users", id: "user-9", action: "lock" });
    expect(screen.getByRole("status")).toHaveFocus();
    expect(screen.getByText(/Locked on/).closest("p")).toHaveTextContent(/NEW_CODE\.$/);
    expect(screen.getByText(/The Grievance Officer answers/)).toBeVisible();
    expect(screen.getByText("Works in this console")).toBeVisible();
    expect(screen.getByRole("button", { name: "Unlock this account" })).toBeVisible();
  });

  it("says that it read the page again after someone else's change", async () => {
    await renderPage();
    api.enforce.mockResolvedValueOnce({ status: "refused", refusal: "changed" });
    await press("Lock this account");
    fireEvent.change(screen.getByRole("combobox"), { target: { value: "FRAUD" } });
    fireEvent.change(screen.getByRole("textbox", { name: /Note/ }), {
      target: { value: "Why this was done." },
    });
    fireEvent.change(screen.getByRole("textbox", { name: /Code/ }), {
      target: { value: "123456" },
    });
    await press("Lock");
    await press("Reload");
    expect(screen.getByRole("status")).toHaveTextContent("This page now shows how things are.");
  });

  it.each([
    [
      "was in someone else's hands",
      "ACCOUNT_COMPROMISED",
      "The owner has shown it is their account",
    ],
    ["has no recorded reason", null, "The problem is solved"],
  ])("opens an account that %s for its own reasons (ST-122)", async (_what, reasonCode, first) => {
    const lock = reasonCode && { reasonCode, note: null, at: "2026-12-29T06:00:00Z" };
    api.readStaffUser.mockResolvedValue({
      status: "done",
      value: aStaffUser({ status: "LOCKED", lock: lock || null }),
    });
    await renderPage();
    await press("Unlock this account");
    expect(screen.getAllByRole("option")[1]).toHaveTextContent(first);
  });

  it("offers no change on a deleted account", async () => {
    api.readStaffUser.mockResolvedValue({
      status: "done",
      value: aStaffUser({ status: "ANONYMISED", maskedPhone: "former user", businesses: [] }),
    });
    await renderPage();
    expect(screen.getByText("Deleted")).toBeVisible();
    expect(screen.getByText("No part in any business.")).toBeVisible();
    expect(screen.queryByRole("button")).not.toBeInTheDocument();
  });

  it("says why it can't show the person", async () => {
    api.readStaffUser.mockResolvedValue({ status: "refused", refusal: "forbidden" });
    await renderPage();
    expect(screen.getByRole("alert")).toHaveTextContent("Ask a Platform Admin.");
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent(/^Person$/);
  });
});
