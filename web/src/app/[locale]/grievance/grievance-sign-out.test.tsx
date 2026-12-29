import { act, fireEvent, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { GrievanceReceipt, GrievanceStatus } from "@/lib/grievance-api";
import { signedIn } from "@/test/consents";
import { become, GUEST, startAs } from "@/test/session-store";
import GrievancePage from "./page";

// BUG-052, security review S-1: what one person wrote or read here isn't left for the next.
vi.mock("@/lib/auth", async () => (await import("@/test/session-store")).auth);
const api = vi.hoisted(() => ({
  raiseGrievance: vi.fn<() => Promise<GrievanceReceipt>>(),
  checkGrievance: vi.fn<() => Promise<GrievanceStatus>>(),
}));
vi.mock("@/lib/grievance-api", async (original) => ({
  ...(await original<typeof import("@/lib/grievance-api")>()),
  ...api,
}));

const ticket = {
  ticketNumber: "GRV-ABCD2345",
  status: "RECEIVED",
  acknowledgeBy: "2026-12-30T09:00:00Z",
  resolveBy: "2027-01-13T09:00:00Z",
};
const type = (label: string, value: string) =>
  fireEvent.change(screen.getByLabelText(label), { target: { value } });
const press = (name: string) => act(async () => screen.getByRole("button", { name }).click());
const typed = () =>
  screen
    .getAllByRole<HTMLInputElement>("textbox")
    .map((box) => box.value)
    .join("");

async function open(): Promise<void> {
  render(await GrievancePage({ params: Promise.resolve({ locale: "en" }) }));
}
function write(): void {
  type("What is it about?", "OTHER");
  type("What happened?", "The listing shows my home address.");
  type("Email", "asha@example.com");
}

beforeEach(() => {
  api.raiseGrievance.mockReset().mockResolvedValue(ticket);
  api.checkGrievance.mockReset().mockResolvedValue({ ...ticket, category: "OTHER", outcome: null });
});

describe("the complaint page, once its person has signed out", () => {
  it("has empty forms", async () => {
    startAs(signedIn("asha"));
    await open();
    write();
    type("Ticket number", "GRV-ABCD2345");
    type("Email or mobile number you gave (optional)", "asha@example.com");

    become(GUEST);

    expect(typed()).toBe("");
    expect(screen.getByLabelText("What is it about?")).toHaveValue("");
  });

  it("shows neither the receipt nor the ticket", async () => {
    startAs(signedIn("asha"));
    await open();
    write();
    await press("Send");
    type("Ticket number", "GRV-ABCD2345");
    type("Email or mobile number you gave (optional)", "asha@example.com");
    await press("Check");
    expect(screen.getAllByText(/GRV-ABCD2345/)).toHaveLength(2);

    become(GUEST);

    expect(screen.queryByText(/GRV-ABCD2345/)).toBeNull();
  });

  it("doesn't show an answer that comes afterwards", async () => {
    let answer = (_receipt: GrievanceReceipt) => {};
    api.raiseGrievance.mockReturnValue(new Promise((resolve) => (answer = resolve)));
    startAs(signedIn("asha"));
    await open();
    write();
    await press("Send");

    become(GUEST);
    await act(async () => answer(ticket));

    expect(screen.queryByText(/GRV-ABCD2345/)).toBeNull();
    expect(screen.getByRole("button", { name: "Send" })).toBeVisible();
  });
});

it("keeps what a guest wrote when they sign in", async () => {
  startAs(GUEST);
  await open();
  write();

  become(signedIn("asha"));

  expect(screen.getByLabelText("What happened?")).toHaveValue("The listing shows my home address.");
});
