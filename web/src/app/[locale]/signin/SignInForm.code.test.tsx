import { act, fireEvent, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ApiError } from "@/lib/auth";
import { BRAND_NAME } from "@/lib/brand";
import { fieldErrors } from "@/test/field-errors";
import {
  errorAlert,
  button,
  challengeOf,
  click,
  inSeconds,
  MOBILE,
  reachCodeStep,
  onSignedIn,
  submitCode,
  tick,
} from "@/test/sign-in-form";

// SCR-WC-12 / SCR-MC-18 step 2 (ST-013): the code, resend, limits, then back to the page.

const auth = vi.hoisted(() => ({
  startChallenge: vi.fn(),
  resendChallenge: vi.fn(),
  verifyCode: vi.fn(),
  signOut: vi.fn(),
}));
const consents = vi.hoisted(() => ({ recordRequiredConsents: vi.fn() }));
vi.mock("@/lib/required-consents", () => consents);
vi.mock("@/lib/auth", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/auth")>()),
  ...auth,
}));

beforeEach(() => {
  onSignedIn.mockClear();
  vi.useFakeTimers();
  auth.startChallenge.mockImplementation(async () => challengeOf("challenge-1"));
  auth.resendChallenge.mockImplementation(async () => ({ resendAvailableAt: inSeconds(30) }));
  auth.verifyCode.mockResolvedValue(undefined);
  consents.recordRequiredConsents.mockResolvedValue(undefined);
  auth.signOut.mockResolvedValue(undefined);
});

afterEach(() => {
  vi.useRealTimers();
});

describe("step 2: the code", () => {
  it("signs in, records the consents and goes back to the page with its action", async () => {
    await reachCodeStep();

    await submitCode("123456");

    expect(auth.verifyCode).toHaveBeenCalledWith("challenge-1", "123456");
    expect(consents.recordRequiredConsents).toHaveBeenCalledOnce();
    expect(onSignedIn).toHaveBeenCalledOnce();
  });

  it("accepts digits only, at most 6", async () => {
    await reachCodeStep();

    fireEvent.change(screen.getByLabelText("6-digit code"), { target: { value: "12 34-5678" } });

    expect(screen.getByLabelText("6-digit code")).toHaveValue("123456");
  });

  it("asks for all 6 digits before calling the API", async () => {
    await reachCodeStep();

    await submitCode("12345");

    expect(errorAlert()).toHaveTextContent("Enter the 6-digit code.");
    expect(screen.getByLabelText("6-digit code")).toHaveAccessibleDescription(
      "Enter the 6-digit code.",
    );
    expect(auth.verifyCode).not.toHaveBeenCalled();

    // It is said at the boxes until there are six digits (BUG-050).
    fireEvent.change(screen.getByLabelText("6-digit code"), { target: { value: "1234" } });
    expect(fieldErrors()).toEqual(["Enter the 6-digit code."]);
    fireEvent.change(screen.getByLabelText("6-digit code"), { target: { value: "123456" } });
    expect(fieldErrors()).toEqual([]);
  });

  it("takes a wrong code's message away when another is typed (BUG-050)", async () => {
    auth.verifyCode.mockRejectedValueOnce(new ApiError(401, "otp_invalid", null));
    await reachCodeStep();
    await submitCode("000000");
    expect(fieldErrors()).toEqual(["Incorrect code. 4 attempts left."]);

    fireEvent.change(screen.getByLabelText("6-digit code"), { target: { value: "0" } });
    expect(fieldErrors()).toEqual([]);
    expect(screen.queryByRole("alert")).toBeNull();
  });

  it("says a number refused for a new code under the button, as its field is gone", async () => {
    auth.verifyCode.mockRejectedValueOnce(new ApiError(401, "otp_expired", null));
    await reachCodeStep();
    await submitCode("123456");
    auth.startChallenge.mockRejectedValueOnce(new ApiError(400, "validation_failed", null));

    await click("Get a new code");

    expect(errorAlert()).toHaveTextContent("Enter a 10-digit Indian mobile number");
    expect(fieldErrors()).toEqual([]);
  });

  it("counts the attempts left, then asks for a new code after the fifth wrong one", async () => {
    auth.verifyCode.mockRejectedValue(new ApiError(401, "otp_invalid", null));
    await reachCodeStep();

    await submitCode("000000");
    expect(errorAlert()).toHaveTextContent("Incorrect code. 4 attempts left.");
    // A wrong code is about the code field (WCAG 3.3.1).
    const codeField = screen.getByLabelText("6-digit code");
    expect(codeField).toHaveAttribute("aria-invalid", "true");
    expect(codeField).toHaveAccessibleDescription("Incorrect code. 4 attempts left.");
    for (let i = 0; i < 3; i++) await click("Verify and sign in");
    expect(errorAlert()).toHaveTextContent("Incorrect code. 1 attempt left.");
    await click("Verify and sign in");

    expect(errorAlert()).toHaveTextContent("No attempts left. Request a new code.");
    // Editing the code can't help any more, so the field is no longer marked.
    expect(screen.getByLabelText("6-digit code")).toHaveAttribute("aria-invalid", "false");
    expect(button("Verify and sign in")).toBeDisabled();
    expect(button("Get a new code")).toBeEnabled();
  });

  it.each(["otp_expired", "otp_already_used"])("offers a new code after %s", async (code) => {
    auth.verifyCode.mockRejectedValueOnce(new ApiError(401, code, null));
    await reachCodeStep();

    await submitCode("123456");

    expect(errorAlert()).toHaveTextContent("Code expired. Request a new one.");
    expect(screen.getByLabelText("6-digit code")).toHaveAttribute("aria-invalid", "false");
    expect(button("Verify and sign in")).toBeDisabled();
  });

  it("starts a new code for the same number, with fresh attempts", async () => {
    auth.verifyCode.mockRejectedValueOnce(new ApiError(401, "otp_expired", null));
    await reachCodeStep();
    await submitCode("123456");
    auth.startChallenge.mockImplementationOnce(async () => challengeOf("challenge-2"));

    await click("Get a new code");

    expect(auth.startChallenge).toHaveBeenLastCalledWith(MOBILE, "en");
    expect(screen.getByRole("status")).toHaveTextContent("A new code is on its way.");
    expect(screen.getByLabelText("6-digit code")).toHaveValue("");
    expect(button("Resend code in 30 s")).toBeDisabled();
    auth.verifyCode.mockRejectedValueOnce(new ApiError(401, "otp_invalid", null));
    await submitCode("000000");
    expect(errorAlert()).toHaveTextContent("4 attempts left.");
    expect(auth.verifyCode).toHaveBeenLastCalledWith("challenge-2", "000000");
  });

  it("holds only 'Get a new code' when the send limit answers it", async () => {
    auth.verifyCode.mockRejectedValueOnce(new ApiError(401, "otp_expired", null));
    await reachCodeStep();
    await submitCode("123456");
    auth.startChallenge.mockRejectedValueOnce(new ApiError(429, "rate_limited", 90));

    await click("Get a new code");

    expect(errorAlert()).toHaveTextContent("Too many attempts. Try again in 90 s.");
    expect(button("Get a new code")).toBeDisabled();
    expect(button("Change number")).toBeEnabled();
  });

  it("tells a blocked account it can't sign in", async () => {
    auth.verifyCode.mockRejectedValueOnce(new ApiError(403, "forbidden", null));
    await reachCodeStep();

    await submitCode("123456");

    expect(errorAlert()).toHaveTextContent("This account can't sign in.");
  });

  it("explains a code the API refused as malformed", async () => {
    auth.verifyCode.mockRejectedValueOnce(new ApiError(400, "validation_failed", null));
    await reachCodeStep();

    await submitCode("123456");

    expect(errorAlert()).toHaveTextContent("Enter the 6-digit code.");
    const codeField = screen.getByLabelText("6-digit code");
    expect(codeField).toHaveAttribute("aria-invalid", "true");
    expect(codeField).toHaveAccessibleDescription("Enter the 6-digit code.");
  });

  it("holds Verify, and only Verify, while the sign-in limit counts down", async () => {
    auth.verifyCode.mockRejectedValueOnce(new ApiError(429, "rate_limited", 20));
    await reachCodeStep();
    tick(30);

    await submitCode("123456");

    expect(errorAlert()).toHaveTextContent("Too many attempts. Try again in 20 s.");
    expect(screen.getByLabelText("6-digit code")).toHaveAttribute("aria-invalid", "false");
    expect(button("Verify and sign in")).toBeDisabled();
    expect(button("Resend code")).toBeEnabled();
    tick(20);
    expect(button("Verify and sign in")).toBeEnabled();
  });

  it("keeps Verify usable at the resend limit: the code already sent still works", async () => {
    // After the third resend the API answers 429 until the code expires (OtpChallengeService).
    auth.resendChallenge.mockRejectedValueOnce(new ApiError(429, "rate_limited", 240));
    await reachCodeStep();
    tick(30);

    await click("Resend code");

    expect(errorAlert()).toHaveTextContent("Too many attempts. Try again in 240 s.");
    expect(button("Resend code in 240 s")).toBeDisabled();
    expect(button("Verify and sign in")).toBeEnabled();
    await submitCode("123456");
    expect(onSignedIn).toHaveBeenCalledOnce();
  });

  it("retries only the consents when recording them failed after a good code", async () => {
    consents.recordRequiredConsents.mockRejectedValueOnce(new ApiError(0, "network", null));
    await reachCodeStep();
    await submitCode("123456");
    expect(errorAlert()).toHaveTextContent(`We couldn't reach ${BRAND_NAME}.`);
    expect(onSignedIn).not.toHaveBeenCalled();

    await click("Verify and sign in");

    expect(auth.verifyCode).toHaveBeenCalledOnce(); // the code is spent; it is not sent again
    expect(consents.recordRequiredConsents).toHaveBeenCalledTimes(2);
    expect(onSignedIn).toHaveBeenCalledOnce();
  });

  it("waits as long as the API says, then resends in the page language", async () => {
    auth.startChallenge.mockImplementationOnce(async () => challengeOf("challenge-1", 45));
    await reachCodeStep();
    expect(button("Resend code in 45 s")).toBeDisabled();

    tick(45);
    await click("Resend code");

    expect(auth.resendChallenge).toHaveBeenCalledWith("challenge-1", "en");
    expect(screen.getByRole("status")).toHaveTextContent("A new code is on its way.");
    expect(button("Resend code in 30 s")).toBeDisabled();
  });

  it("catches up after the page was in the background (timers pause there)", async () => {
    await reachCodeStep();

    vi.setSystemTime(Date.now() + 20_000); // the clock moved on, no interval ran
    act(() => {
      document.dispatchEvent(new Event("visibilitychange"));
    });

    expect(button("Resend code in 10 s")).toBeDisabled();
  });

  it("allows a resend straight away when the API's resend time has passed", async () => {
    auth.startChallenge.mockImplementationOnce(async () => challengeOf("challenge-1", -5));

    await reachCodeStep();

    expect(button("Resend code")).toBeEnabled();
  });

  it.each(["invalid_state_transition", "not_found"])(
    "offers a new code when the old one can't be resent (%s)",
    async (code) => {
      auth.resendChallenge.mockRejectedValueOnce(new ApiError(422, code, null));
      await reachCodeStep();
      tick(30);

      await click("Resend code");

      expect(errorAlert()).toHaveTextContent("Code expired. Request a new one.");
      expect(button("Get a new code")).toBeEnabled();
    },
  );

  it("goes back to step 1 with the number and boxes kept", async () => {
    await reachCodeStep();

    await click("Change number");

    expect(screen.getByLabelText("Mobile number")).toHaveValue(MOBILE);
    expect(screen.getByRole("checkbox", { name: "I am 18 or older" })).toBeChecked();
    expect(screen.queryByLabelText("6-digit code")).not.toBeInTheDocument();
    expect(auth.signOut).not.toHaveBeenCalled();
  });

  it("ends a half-finished sign-in before another number", async () => {
    // The code worked but the consents didn't save: that session must not stay open.
    consents.recordRequiredConsents.mockRejectedValueOnce(new ApiError(0, "network", null));
    await reachCodeStep();
    await submitCode("123456");

    await click("Change number");
    await click("Send code");
    await submitCode("654321");

    expect(auth.signOut).toHaveBeenCalledOnce();
    expect(auth.verifyCode).toHaveBeenLastCalledWith("challenge-1", "654321");
    expect(onSignedIn).toHaveBeenCalledOnce();
  });

  it("waits for that sign-out before starting over", async () => {
    // A late logout reply would otherwise sign out the next number's session (DEC-009).
    let finishSignOut!: () => void;
    auth.signOut.mockReturnValueOnce(new Promise<void>((resolve) => (finishSignOut = resolve)));
    consents.recordRequiredConsents.mockRejectedValueOnce(new ApiError(0, "network", null));
    await reachCodeStep();
    await submitCode("123456");

    await click("Change number");

    expect(button("Change number")).toBeDisabled();
    expect(screen.queryByLabelText("Mobile number")).not.toBeInTheDocument();
    await act(async () => finishSignOut());
    expect(screen.getByLabelText("Mobile number")).toBeVisible();
  });

  it("disables the buttons while a request is running", async () => {
    let finish!: () => void;
    auth.verifyCode.mockReturnValueOnce(new Promise<void>((resolve) => (finish = resolve)));
    await reachCodeStep();
    fireEvent.change(screen.getByLabelText("6-digit code"), { target: { value: "123456" } });

    await click("Verify and sign in");

    expect(button("Verify and sign in")).toBeDisabled();
    expect(button("Change number")).toBeDisabled();
    await act(async () => finish());
    expect(onSignedIn).toHaveBeenCalled();
  });
});
