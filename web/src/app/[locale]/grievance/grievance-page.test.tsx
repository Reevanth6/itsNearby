import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { Lookup } from "@/lib/api";
import { ApiError, type Session } from "@/lib/auth";
import { BRAND_NAME } from "@/lib/brand";
import type { GrievanceReceipt, GrievanceStatus } from "@/lib/grievance-api";
import type { LegalPolicies } from "@/lib/legal";
import { expectNotFound } from "@/test/expect-not-found";
import { formatDue, problemText } from "./grievance-copy";
import { problemsOf, GrievanceForm } from "./GrievanceForm";
import GrievancePage from "./page";
import { TicketStatus } from "./TicketStatus";

// ST-080 slice 3 (LEG-01, API-70.12; design §3, §10): raise a grievance and check a ticket.
const auth = vi.hoisted(() => ({
  useSession: vi.fn<() => Session>(),
  restoreSession: vi.fn(),
}));
vi.mock("@/lib/auth", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/auth")>()),
  ...auth,
}));

const api = vi.hoisted(() => ({ raiseGrievance: vi.fn(), checkGrievance: vi.fn() }));
vi.mock("@/lib/grievance-api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/grievance-api")>()),
  ...api,
}));

const getLegalPolicies = vi.hoisted(() => vi.fn<() => Promise<Lookup<LegalPolicies>>>());
vi.mock("@/lib/legal", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/legal")>()),
  getLegalPolicies,
}));

const guest: Session = { status: "guest", user: null };
const signedIn: Session = {
  status: "signed-in",
  user: { id: "u1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
};
const receipt: GrievanceReceipt = {
  ticketNumber: "GRV-ABCD2345",
  status: "RECEIVED",
  acknowledgeBy: "2026-12-17T09:00:00Z",
  resolveBy: "2026-12-31T09:00:00Z",
};
const description = "The listing shows my home address, please remove it.";

beforeEach(() => {
  auth.useSession.mockReturnValue(guest);
  auth.restoreSession.mockResolvedValue(undefined);
  getLegalPolicies.mockResolvedValue({ status: "unavailable" });
  api.raiseGrievance.mockReset();
  api.checkGrievance.mockReset();
});

function fill(fields: { category?: string; description?: string; email?: string; phone?: string }) {
  if (fields.category !== undefined) {
    fireEvent.change(screen.getByLabelText("What is it about?"), {
      target: { value: fields.category },
    });
  }
  if (fields.description !== undefined) {
    fireEvent.change(screen.getByLabelText("What happened?"), {
      target: { value: fields.description },
    });
  }
  if (fields.email !== undefined) {
    fireEvent.change(screen.getByLabelText("Email"), { target: { value: fields.email } });
  }
  if (fields.phone !== undefined) {
    fireEvent.change(screen.getByLabelText("Mobile number"), { target: { value: fields.phone } });
  }
}

const send = () => fireEvent.click(screen.getByRole("button", { name: "Send" }));

describe("grievance form", () => {
  it("raises a guest's grievance and shows the ticket number and due times", async () => {
    api.raiseGrievance.mockResolvedValue(receipt);
    render(<GrievanceForm />);

    fill({ category: "PRIVACY", description: `  ${description}  `, email: " me@example.com " });
    send();

    expect(await screen.findByText("GRV-ABCD2345")).toBeInTheDocument();
    expect(api.raiseGrievance).toHaveBeenCalledWith(
      { category: "PRIVACY", description, contactEmail: "me@example.com" },
      expect.any(String),
    );
    expect(
      screen.getByText(`We acknowledge it by ${formatDue(receipt.acknowledgeBy)}.`),
    ).toBeInTheDocument();
    // The heading takes focus in an effect after the render: wait for it, not for the text.
    await waitFor(() =>
      expect(screen.getByRole("heading", { name: "We have your complaint" })).toHaveFocus(),
    );
    expect(screen.getByText(/with the email or mobile number you gave/)).toBeInTheDocument();
  });

  it("marks each field's own mistake and sends nothing", () => {
    render(<GrievanceForm />);

    send();
    expect(screen.getByLabelText("What is it about?")).toHaveFocus();
    expect(screen.getByLabelText("What is it about?")).toHaveAttribute("aria-invalid", "true");
    expect(screen.getByLabelText("What is it about?")).toHaveAccessibleDescription(
      "Choose what your complaint is about.",
    );

    fill({ category: "CONTENT", description: "Too short" });
    send();
    expect(screen.getByLabelText("What happened?")).toHaveFocus();
    expect(screen.getByLabelText("What happened?")).toHaveAttribute("aria-invalid", "true");

    fill({ description });
    send();
    expect(screen.getByLabelText("Email")).toHaveFocus();
    for (const label of ["Email", "Mobile number"]) {
      expect(screen.getByLabelText(label)).toHaveAttribute("aria-invalid", "true");
      expect(screen.getByLabelText(label)).toHaveAccessibleDescription(
        "Give an email or a mobile number so we can reply.",
      );
    }
    expect(api.raiseGrievance).not.toHaveBeenCalled();
  });

  const aComplaint = {
    category: "OTHER" as const,
    description,
    contactEmail: "",
    contactPhone: "",
    isSignedIn: false,
  };

  it.each([
    [{ contactEmail: "not-an-email" }, { email: "Enter a valid email address." }],
    [{ contactPhone: "12345" }, { phone: "Enter a 10-digit Indian mobile number." }],
    [{}, { contact: "Give an email or a mobile number so we can reply." }],
  ])("checks the contact %j, each box for itself", (contact, problems) => {
    expect(problemsOf({ ...aComplaint, ...contact })).toEqual(problems);
  });

  it("accepts a mobile number written with +91 and spaces, and a signed-in user with no contact", () => {
    expect(problemsOf({ ...aComplaint, contactPhone: "+91 98450 12345" })).toEqual({});
    expect(problemsOf({ ...aComplaint, isSignedIn: true })).toEqual({});
    expect(problemsOf({ ...aComplaint, description: "x".repeat(2001) }).description).toBeDefined();
  });

  it("lets a signed-in user send with no contact, the account being the way to reply", async () => {
    auth.useSession.mockReturnValue(signedIn);
    api.raiseGrievance.mockResolvedValue(receipt);
    render(<GrievanceForm />);

    expect(screen.getByText(/We can reply through your account/)).toBeInTheDocument();
    fill({ category: "ACCOUNT", description, phone: "9845012345" });
    send();

    await screen.findByText("GRV-ABCD2345");
    expect(api.raiseGrievance).toHaveBeenCalledWith(
      { category: "ACCOUNT", description, contactPhone: "9845012345" },
      expect.any(String),
    );
  });

  it("retries the same submission with the same key, and a changed one with a new key", async () => {
    api.raiseGrievance.mockRejectedValue(new ApiError(0, "network", null));
    render(<GrievanceForm />);
    fill({ category: "PRIVACY", description, email: "me@example.com" });

    send();
    expect(await screen.findByRole("alert")).toHaveTextContent(`We couldn't reach ${BRAND_NAME}.`);
    send();
    await waitFor(() => expect(api.raiseGrievance).toHaveBeenCalledTimes(2));
    fill({ email: "other@example.com" });
    send();
    await waitFor(() => expect(api.raiseGrievance).toHaveBeenCalledTimes(3));

    const keys = api.raiseGrievance.mock.calls.map((call) => call[1] as string);
    expect(keys[1]).toBe(keys[0]);
    expect(keys[2]).not.toBe(keys[0]);
  });
});

describe("ticket status", () => {
  const ticket: GrievanceStatus = {
    ticketNumber: "GRV-ABCD2345",
    status: "ACKNOWLEDGED",
    category: "PRIVACY",
    acknowledgeBy: receipt.acknowledgeBy,
    resolveBy: receipt.resolveBy,
    outcome: null,
  };

  function lookUp(ticketNumber: string, contact: string) {
    fireEvent.change(screen.getByLabelText("Ticket number"), { target: { value: ticketNumber } });
    fireEvent.change(screen.getByLabelText("Email or mobile number you gave"), {
      target: { value: contact },
    });
    fireEvent.click(screen.getByRole("button", { name: "Check" }));
  }

  it("shows an open ticket's status and when the answer is due", async () => {
    api.checkGrievance.mockResolvedValue(ticket);
    render(<TicketStatus />);

    lookUp("grv-abcd2345", "me@example.com");

    expect(await screen.findByText("Acknowledged: waiting to be worked on")).toBeInTheDocument();
    expect(screen.getByText("My personal data")).toBeInTheDocument();
    expect(screen.getByText(formatDue(ticket.resolveBy))).toBeInTheDocument();
    expect(api.checkGrievance).toHaveBeenCalledWith("grv-abcd2345", "me@example.com");
  });

  it("shows a decided ticket with no due time, and where to go if they disagree", async () => {
    api.checkGrievance.mockResolvedValue({ ...ticket, status: "REJECTED", outcome: "REJECTED" });
    render(<TicketStatus />);

    lookUp("GRV-ABCD2345", "9845012345");

    expect(await screen.findByText("Closed without action")).toBeInTheDocument();
    expect(screen.queryByText("Answer due by")).not.toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Grievance Officer" })).toHaveAttribute(
      "href",
      "/en/legal/grievance-officer",
    );
  });

  it("shows a status or category it doesn't know as the API wrote it", async () => {
    api.checkGrievance.mockResolvedValue({ ...ticket, status: "ESCALATED", category: "BILLING" });
    render(<TicketStatus />);

    lookUp("GRV-ABCD2345", "me@example.com");

    expect(await screen.findByText("ESCALATED")).toBeInTheDocument();
    expect(screen.getByText("BILLING")).toBeInTheDocument();
  });

  it("answers a malformed number with the not-found message, not a different one (S-2)", async () => {
    api.checkGrievance.mockRejectedValue(new ApiError(400, "validation_failed", null));
    render(<TicketStatus />);

    lookUp("not-a-ticket", "someone@example.com");

    const alert = await screen.findByRole("alert");
    expect(alert).toHaveTextContent("We couldn't find a ticket with that number and contact.");
    expect(alert).not.toHaveTextContent("check the details");
  });

  it("gives one message for every miss, and asks for each missing field on that field", async () => {
    api.checkGrievance.mockRejectedValue(new ApiError(404, "not_found", null));
    render(<TicketStatus />);

    lookUp(" ", "me@example.com");
    expect(screen.getByLabelText("Ticket number")).toHaveFocus();
    expect(screen.getByLabelText("Ticket number")).toHaveAccessibleDescription(
      "Enter your ticket number.",
    );
    lookUp("GRV-ABCD2345", " ");
    expect(screen.getByLabelText("Email or mobile number you gave")).toHaveFocus();
    expect(screen.getByLabelText("Email or mobile number you gave")).toHaveAttribute(
      "aria-invalid",
      "true",
    );
    expect(api.checkGrievance).not.toHaveBeenCalled();

    lookUp("GRV-ABCD2345", "someone@example.com");
    expect(await screen.findByRole("alert")).toHaveTextContent(
      "We couldn't find a ticket with that number and contact.",
    );
  });
});

describe("signed in, with no contact", () => {
  it("says the ticket is checked while signed in, and checks it with the number alone", async () => {
    auth.useSession.mockReturnValue(signedIn);
    api.raiseGrievance.mockResolvedValue(receipt);
    api.checkGrievance.mockResolvedValue({
      ticketNumber: receipt.ticketNumber,
      status: "IN_PROGRESS",
      category: "ACCOUNT",
      acknowledgeBy: receipt.acknowledgeBy,
      resolveBy: receipt.resolveBy,
      outcome: null,
    });
    render(
      <>
        <GrievanceForm />
        <TicketStatus />
      </>,
    );

    fill({ category: "ACCOUNT", description });
    send();
    expect(await screen.findByText(/while signed in to this account/)).toBeInTheDocument();

    fireEvent.change(screen.getByLabelText("Ticket number"), {
      target: { value: receipt.ticketNumber },
    });
    fireEvent.click(screen.getByRole("button", { name: "Check" }));
    expect(await screen.findByText("Being worked on")).toBeInTheDocument();
    await waitFor(() =>
      expect(screen.getByRole("heading", { name: `Ticket ${receipt.ticketNumber}` })).toHaveFocus(),
    );
    expect(api.checkGrievance).toHaveBeenCalledWith(receipt.ticketNumber, "");
  });

  it("ignores a second press while it is still sending", async () => {
    let finish: (value: GrievanceReceipt) => void = () => undefined;
    api.raiseGrievance.mockReturnValue(new Promise((resolve) => (finish = resolve)));
    api.checkGrievance.mockReturnValue(new Promise(() => undefined));
    render(
      <>
        <GrievanceForm />
        <TicketStatus />
      </>,
    );
    fill({ category: "OTHER", description, email: "me@example.com" });
    fireEvent.change(screen.getByLabelText("Ticket number"), { target: { value: "GRV-1" } });
    fireEvent.change(screen.getByLabelText("Email or mobile number you gave"), {
      target: { value: "me@example.com" },
    });

    send();
    fireEvent.click(screen.getByRole("button", { name: "Check" }));
    await screen.findByRole("button", { name: "Sending…" });
    fireEvent.click(screen.getByRole("button", { name: "Sending…" }));
    fireEvent.click(screen.getByRole("button", { name: "Checking…" }));

    expect(api.raiseGrievance).toHaveBeenCalledTimes(1);
    expect(api.checkGrievance).toHaveBeenCalledTimes(1);
    finish(receipt);
    await screen.findByText("GRV-ABCD2345");
  });
});

describe("problem messages", () => {
  it.each([
    [new Error("boom"), "Something went wrong. Please try again."],
    [new ApiError(429, "too_many_requests", 600), "Please try again in 10 minutes."],
    [new ApiError(429, "too_many_requests", null), "Please try again later."],
    [new ApiError(429, "too_many_requests", 30), "Please try again in 1 minute."],
    [new ApiError(400, "validation_failed", null), "Please check the details and try again."],
    [new ApiError(500, "unknown", null), "Something went wrong. Please try again."],
  ])("explains %s", (error, text) => {
    expect(problemText(error, "missing")).toContain(text);
  });
});

describe("grievance page", () => {
  const props = (locale: string) => ({ params: Promise.resolve({ locale }) });

  it("holds the form and the ticket check, and restores a signed-in session", async () => {
    render(await GrievancePage(props("en")));

    expect(
      screen.getByRole("heading", { level: 1, name: "Raise or check a grievance" }),
    ).toBeInTheDocument();
    expect(screen.getByRole("form", { name: "Raise a grievance" })).toBeInTheDocument();
    expect(screen.getByRole("form", { name: "Check a ticket" })).toBeInTheDocument();
    // The Android Legal screen opens /grievance#check-title (ST-080 slice 4).
    expect(screen.getByRole("heading", { name: "Check a ticket" })).toHaveAttribute(
      "id",
      "check-title",
    );
    // The form knows the account is a way to reply (ST-080 design §3): the header restores it.
    await waitFor(() => expect(auth.restoreSession).toHaveBeenCalled());
    expect(screen.getByRole("link", { name: BRAND_NAME })).toHaveAttribute("href", "/en");
    expect(screen.getByRole("link", { name: "Sign in" })).toHaveAttribute(
      "href",
      "/en/signin?returnTo=%2Fen%2Fgrievance",
    );
  });

  it("moves the Kannada page to English (308) and 404s an unknown locale", async () => {
    await expect(GrievancePage(props("kn"))).rejects.toMatchObject({
      digest: expect.stringMatching(/;\/en\/grievance;308;/),
    });
    await expectNotFound(GrievancePage(props("fr")));
  });
});

describe("how soon a grievance is answered (BUG-097)", () => {
  const intro = () => screen.getByText(/^Tell us about a problem/);

  it("is what the API says", async () => {
    getLegalPolicies.mockResolvedValue({
      status: "found",
      value: {
        policies: [],
        grievanceOfficer: { name: "Officer", email: "officer@example.invalid" },
        grievancePeriods: { acknowledgeWithinHours: 24, resolveWithinDays: 7 },
      },
    });

    render(await GrievancePage({ params: Promise.resolve({ locale: "en" }) }));

    expect(intro()).toHaveTextContent(
      "acknowledges it within 24 hours and aims to resolve it within 7 days.",
    );
  });

  it("isn't promised when the API can't be reached", async () => {
    render(await GrievancePage({ params: Promise.resolve({ locale: "en" }) }));

    expect(intro()).toHaveTextContent("acknowledges it and aims to resolve it.");
  });
});
