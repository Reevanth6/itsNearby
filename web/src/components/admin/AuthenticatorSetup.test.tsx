import { act, fireEvent, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { ApiError, type Challenge } from "@/lib/auth";
import { AUTHENTICATOR_ENTRY, BRAND_NAME } from "@/lib/brand";
import type { CodeOutcome, EnrolOutcome } from "@/lib/staff-factor";
import { fieldErrors } from "@/test/field-errors";
import { AuthenticatorSetup } from "./AuthenticatorSetup";

// ST-091 (design §4, security review S-1, S-3): the set-up code and a WhatsApp step-up come first;
// the key is shown once, as a QR code and as text; the app's first code finishes the set-up.

const stepUp = vi.hoisted(() => ({
  startStepUp: vi.fn<(purpose: string, locale: string, mobile?: string) => Promise<Challenge>>(),
  grantStepUp: vi.fn<(challengeId: string, code: string, purpose: string) => Promise<string>>(),
}));
vi.mock("@/lib/step-up", () => stepUp);

const factor = vi.hoisted(() => ({
  confirm: vi.fn<(code: string) => Promise<CodeOutcome>>(),
  enrol: vi.fn<(enrolmentCode: string, stepUpToken: string) => Promise<EnrolOutcome>>(),
}));
vi.mock("@/lib/staff-factor", () => factor);

const challenge: Challenge = {
  challengeId: "step-1",
  maskedPhone: "+91******0001",
  resendAvailableAt: "",
};
const enrolment = {
  secret: "JBSWY3DPEHPK3PXPJBSWY3DP",
  otpauthUri: `otpauth://totp/${AUTHENTICATOR_ENTRY}:staff`,
};

const onVerified = vi.fn();

async function startWith(mobile = "9999900001") {
  fireEvent.change(screen.getByLabelText("Set-up code"), { target: { value: "abcd efgh" } });
  fireEvent.change(screen.getByLabelText(/Your mobile number/), {
    target: { value: `+91 ${mobile}` },
  });
  fireEvent.click(screen.getByRole("button", { name: "Send WhatsApp code" }));
  await act(async () => {});
}

async function typeCode(label: string, button: string, code = "123456") {
  fireEvent.change(screen.getByLabelText(label), { target: { value: code } });
  fireEvent.click(screen.getByRole("button", { name: button }));
  await act(async () => {});
}

beforeEach(() => {
  Object.values(stepUp).forEach((mock) => mock.mockReset());
  Object.values(factor).forEach((mock) => mock.mockReset());
  onVerified.mockReset();
  render(<AuthenticatorSetup onVerified={onVerified} />);
});

describe("setting up an authenticator app", () => {
  it("goes from the set-up and WhatsApp codes to the key, and finishes with a code", async () => {
    stepUp.startStepUp.mockResolvedValueOnce(challenge);
    stepUp.grantStepUp.mockResolvedValueOnce("step-token");
    factor.enrol.mockResolvedValueOnce({ status: "started", enrolment });
    factor.confirm.mockResolvedValueOnce({ status: "verified" });

    await startWith();
    expect(stepUp.startStepUp).toHaveBeenCalledWith("ADMIN_ACTION", "en", "9999900001");
    expect(screen.getByText("We sent a WhatsApp code to +91******0001.")).toBeVisible();
    await typeCode("WhatsApp code", "Continue", "654321");
    expect(stepUp.grantStepUp).toHaveBeenCalledWith("step-1", "654321", "ADMIN_ACTION");
    expect(factor.enrol).toHaveBeenCalledWith("abcd efgh", "step-token");

    expect(screen.getByRole("img", { name: "QR code for your authenticator app" })).toBeVisible();
    expect(screen.getByText("JBSW Y3DP EHPK 3PXP JBSW Y3DP")).toBeVisible();
    await typeCode("Code from the app", "Finish set-up");
    expect(factor.confirm).toHaveBeenCalledWith("123456");
    expect(onVerified).toHaveBeenCalled();
  });

  it("keeps the step until a wrong first code is corrected", async () => {
    stepUp.startStepUp.mockResolvedValueOnce(challenge);
    stepUp.grantStepUp.mockResolvedValueOnce("step-token");
    factor.enrol.mockResolvedValueOnce({
      status: "started",
      enrolment: { secret: "", otpauthUri: "x" },
    });
    factor.confirm.mockResolvedValueOnce({ status: "code-invalid" });
    await startWith();
    await typeCode("WhatsApp code", "Continue");

    await typeCode("Code from the app", "Finish set-up");

    expect(screen.getByRole("alert")).toHaveTextContent("That code isn't right.");
    expect(onVerified).not.toHaveBeenCalled();
  });

  it.each([
    ["enrolment-code-invalid", "That set-up code isn't valid."],
    ["step-up-required", "Confirm it's you with a new WhatsApp code, then try again."],
  ] as const)(
    "goes back to the start, saying why, when set-up is refused (%s)",
    async (status, message) => {
      stepUp.startStepUp.mockResolvedValueOnce(challenge);
      stepUp.grantStepUp.mockResolvedValueOnce("step-token");
      factor.enrol.mockResolvedValueOnce({ status });
      await startWith();

      await typeCode("WhatsApp code", "Continue");

      expect(screen.getByRole("alert")).toHaveTextContent(message);
      expect(screen.getByLabelText("Set-up code")).toBeVisible();
    },
  );

  it.each([
    [
      new ApiError(403, "forbidden", null),
      "Enter the phone number of the account you signed in with.",
    ],
    [
      new ApiError(401, "otp_invalid", null),
      "That WhatsApp code didn't work. Check it or ask for a new one.",
    ],
    [new ApiError(429, "rate_limited", 30), "Too many attempts. Try again in a few minutes."],
    [new ApiError(401, "unauthenticated", null), "Your session has ended. Sign in again."],
    [new ApiError(500, "internal", null), `We couldn't reach ${BRAND_NAME}.`],
    [new TypeError("boom"), `We couldn't reach ${BRAND_NAME}.`],
  ])("explains a refused WhatsApp step (%s)", async (error, message) => {
    stepUp.startStepUp.mockRejectedValueOnce(error);

    await startWith();

    expect(screen.getByRole("alert")).toHaveTextContent(message);
    expect(screen.getByRole("button", { name: "Send WhatsApp code" })).toBeEnabled();
  });

  it("says a wrong number at the number, until it is edited (BUG-050)", async () => {
    stepUp.startStepUp.mockRejectedValueOnce(new ApiError(403, "forbidden", null));
    await startWith();

    const mobile = screen.getByLabelText(/Your mobile number/);
    expect(mobile).toBeInvalid();
    expect(mobile).toHaveAccessibleDescription(/Enter the phone number of the account/);
    fireEvent.change(screen.getByLabelText("Set-up code"), { target: { value: "abcd efgi" } });
    expect(fieldErrors()).toHaveLength(1);
    fireEvent.change(mobile, { target: { value: "9999900002" } });
    expect(fieldErrors()).toEqual([]);
    expect(mobile).toBeValid();
  });

  it("says a refused set-up code at the code, until it is edited (BUG-050)", async () => {
    stepUp.startStepUp.mockResolvedValueOnce(challenge);
    stepUp.grantStepUp.mockResolvedValueOnce("step-token");
    factor.enrol.mockResolvedValueOnce({ status: "enrolment-code-invalid" });
    await startWith();
    await typeCode("WhatsApp code", "Continue");

    const setUpCode = screen.getByLabelText("Set-up code");
    expect(setUpCode).toBeInvalid();
    expect(setUpCode).toHaveAccessibleDescription(/That set-up code isn't valid/);
    fireEvent.change(setUpCode, { target: { value: "wxyz 2345" } });
    expect(screen.queryByRole("alert")).toBeNull();
    expect(setUpCode).toBeValid();
  });

  it("keeps what is said of the request itself while a field is edited", async () => {
    stepUp.startStepUp.mockRejectedValueOnce(new ApiError(429, "rate_limited", 30));
    await startWith();
    expect(fieldErrors()).toEqual([]);

    fireEvent.change(screen.getByLabelText(/Your mobile number/), {
      target: { value: "9999900002" },
    });
    expect(screen.getByRole("alert")).toHaveTextContent("Too many attempts.");
  });

  it("explains a refused WhatsApp code and stays on that step", async () => {
    stepUp.startStepUp.mockResolvedValueOnce(challenge);
    stepUp.grantStepUp.mockRejectedValueOnce(new ApiError(401, "otp_expired", null));
    await startWith();

    await typeCode("WhatsApp code", "Continue");

    expect(screen.getByRole("alert")).toHaveTextContent("That WhatsApp code didn't work.");
    expect(factor.enrol).not.toHaveBeenCalled();
  });

  it("asks for the whole number before sending a code", async () => {
    fireEvent.change(screen.getByLabelText("Set-up code"), { target: { value: "code" } });
    fireEvent.change(screen.getByLabelText(/Your mobile number/), { target: { value: "99999" } });

    expect(screen.getByRole("button", { name: "Send WhatsApp code" })).toBeDisabled();
  });

  it("moves focus to each step's heading and starts again keeping the set-up code", async () => {
    stepUp.startStepUp.mockResolvedValueOnce(challenge);
    await startWith();

    expect(screen.getByRole("heading", { name: "Enter the WhatsApp code" })).toHaveFocus();
    expect(screen.getByLabelText("WhatsApp code")).toHaveAttribute("autocomplete", "one-time-code");
    fireEvent.click(screen.getByRole("button", { name: "Start again" }));

    expect(screen.getByRole("heading", { name: "Your set-up code" })).toHaveFocus();
    expect(screen.getByLabelText("Set-up code")).toHaveValue("abcd efgh");
  });

  it.each([
    [true, "Key copied."],
    [false, "Couldn't copy. Select the key and copy it instead."],
  ])("copies the key without spaces (works: %s)", async (works, message) => {
    const writeText = vi.fn(() =>
      works ? Promise.resolve() : Promise.reject(new Error("denied")),
    );
    Object.defineProperty(navigator, "clipboard", { value: { writeText }, configurable: true });
    stepUp.startStepUp.mockResolvedValueOnce(challenge);
    stepUp.grantStepUp.mockResolvedValueOnce("step-token");
    factor.enrol.mockResolvedValueOnce({ status: "started", enrolment });
    await startWith();
    await typeCode("WhatsApp code", "Continue");

    fireEvent.click(screen.getByRole("button", { name: "Copy key" }));
    await act(async () => {});

    expect(writeText).toHaveBeenCalledWith(enrolment.secret);
    expect(screen.getByRole("status")).toHaveTextContent(message);
    expect(screen.getByRole("heading", { name: "Scan the code" })).toHaveFocus();
    expect(screen.getByLabelText("Code from the app")).toHaveAttribute("autocomplete", "off");
  });
});
