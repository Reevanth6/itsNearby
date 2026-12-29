import { act, fireEvent, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { aStaffUser } from "@/components/admin/enforcement/fixtures";
import type * as EnforcementApi from "@/lib/enforcement-api";
import { fieldErrors } from "@/test/field-errors";
import FindPersonPage from "./page";

// ST-081 slice 3 (design §3, §7; API-90.15): an admin finds a person by their whole number.

const auth = vi.hoisted(() => ({
  session: { status: "signed-in", user: { id: "staff-1" } } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
const api = vi.hoisted(() => ({ findUser: vi.fn<typeof EnforcementApi.findUser>() }));
vi.mock("@/lib/enforcement-api", () => api);

beforeEach(() => {
  api.findUser.mockReset().mockResolvedValue({ status: "done", value: aStaffUser() });
});

const field = () => screen.getByRole("textbox", { name: "Mobile number" });

async function search(phone: string) {
  fireEvent.change(field(), { target: { value: phone } });
  await act(async () => fireEvent.click(screen.getByRole("button", { name: "Search" })));
}

describe("FindPersonPage", () => {
  it.each(["9876543210", "98765 43210", "+91 98765-43210", "098765 43210", "９８７６５４３２１０"])(
    "finds %s, links to the person, and empties the field",
    async (typed) => {
      render(<FindPersonPage />);
      await search(typed);
      expect(api.findUser).toHaveBeenCalledWith("+919876543210");
      expect(screen.getByRole("status")).toHaveTextContent("Account found: +91XXXXXX3210, Active");
      expect(screen.getByRole("link", { name: "+91XXXXXX3210" })).toHaveAttribute(
        "href",
        "/admin/users/user-9",
      );
      expect(field()).toHaveValue("");
    },
  );

  it("says when nobody has the number, and keeps it to correct", async () => {
    api.findUser.mockResolvedValue({ status: "done", value: null });
    render(<FindPersonPage />);
    await search("9876543210");
    expect(screen.getByRole("status")).toHaveTextContent("No account has that number.");
    expect(field()).toHaveValue("9876543210");
  });

  it.each(["", "12345", "1234567890", "98765432101"])(
    "asks for a real number, not %s",
    async (typed) => {
      render(<FindPersonPage />);
      await search(typed);
      expect(field()).toHaveFocus();
      expect(field()).toHaveAccessibleDescription(/Enter a 10-digit Indian mobile number\./);
      expect(api.findUser).not.toHaveBeenCalled();
      fireEvent.change(field(), { target: { value: "9876543210" } });
      expect(fieldErrors()).toEqual([]);
    },
  );

  it("shows only the latest search's answer, and keeps a number being corrected", async () => {
    let answerFirst: (value: { status: "done"; value: null }) => void = () => {};
    api.findUser.mockReturnValueOnce(new Promise((resolve) => (answerFirst = resolve)));
    render(<FindPersonPage />);
    await search("9876543210");
    fireEvent.change(field(), { target: { value: "9876543211" } });
    await act(async () => fireEvent.submit(screen.getByRole("search")));
    await act(async () => answerFirst({ status: "done", value: null }));
    expect(screen.getByRole("status")).toHaveTextContent("Account found");
  });

  it("says why it can't search, and tries again", async () => {
    api.findUser.mockResolvedValueOnce({ status: "refused", refusal: "unavailable" });
    render(<FindPersonPage />);
    await search("9876543210");
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Try again" })));
    expect(screen.getByRole("status")).toHaveTextContent("Account found");
    api.findUser.mockResolvedValueOnce({ status: "refused", refusal: "rate-limited" });
    await search("9876543210");
    expect(screen.getByRole("alert")).toHaveTextContent(
      "the most searches you can make in an hour",
    );
  });
});
