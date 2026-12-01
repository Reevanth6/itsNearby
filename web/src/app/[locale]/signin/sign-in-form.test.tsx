import { act, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ApiError } from "@/lib/auth";
import type { Locale } from "@/lib/i18n";
import { SignInForm } from "./sign-in-form";

// SCR-WC-12 / SCR-MC-18 (ST-013): step 1 phone + consents, step 2 code, then back to where the user came from.

const auth = vi.hoisted(() => ({
  startChallenge: vi.fn(),
  resendChallenge: vi.fn(),
  verifyCode: vi.fn(),
  recordRequiredConsents: vi.fn(),
}));
vi.mock("@/lib/auth", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/auth")>()),
  ...auth,
}));

const router = vi.hoisted(() => ({ replace: vi.fn() }));
vi.mock("next/navigation", () => ({ useRouter: () => router }));

const RETURN_TO = "/en/b/ravi-plumbing-ab12?action=call";
const challenge = { challengeId: "challenge-1", maskedPhone: "+91******3210" };

beforeEach(() => {
  vi.useFakeTimers();
  auth.startChallenge.mockResolvedValue(challenge);
  auth.resendChallenge.mockResolvedValue(undefined);
  auth.verifyCode.mockResolvedValue(undefined);
  auth.recordRequiredConsents.mockResolvedValue(undefined);
});

afterEach(() => {
  vi.useRealTimers();
});

function renderForm(locale: Locale = "en") {
  render(<SignInForm locale={locale} returnTo={RETURN_TO} />);
}

async function click(name: string | RegExp) {
  await act(async () => {
    fireEvent.click(screen.getByRole("button", { name }));
  });
}

function fillPhone(value: string, { legal = true, adult = true } = {}) {
  fireEvent.change(screen.getByLabelText("Mobile number"), { target: { value } });
  if (legal) fireEvent.click(screen.getByRole("checkbox", { name: /Terms of Use/ }));
  if (adult) fireEvent.click(screen.getByRole("checkbox", { name: "I am 18 or older" }));
}

async function reachCodeStep() {
  renderForm();
  fillPhone("9876543210");
  await click("Send code");
}

async function submitCode(code: string) {
  fireEvent.change(screen.getByLabelText("6-digit code"), { target: { value: code } });
  await click("Verify and sign in");
}

function tick(seconds: number) {
  for (let i = 0; i < seconds; i++) act(() => vi.advanceTimersByTime(1000));
}

const alert = () => screen.getByRole("alert");

describe("step 1: phone and consents", () => {
  it("shows +91, the consent boxes and links to the current Terms and Privacy Notice", () => {
    renderForm();

    expect(screen.getByLabelText("Mobile number")).toHaveAttribute("type", "tel");
    expect(screen.getByLabelText("Mobile number")).toHaveAccessibleDescription("+91");
    expect(screen.getByRole("checkbox", { name: /Terms of Use/ })).not.toBeChecked();
    expect(screen.getByRole("checkbox", { name: "I am 18 or older" })).not.toBeChecked();
    const terms = screen.getByRole("link", { name: "Terms of Use" });
    expect(terms).toHaveAttribute("href", "/en/legal/terms");
    expect(terms).toHaveAttribute("target", "_blank");
    expect(screen.getByRole("link", { name: "Privacy Notice" })).toHaveAttribute(
      "href",
      "/en/legal/privacy",
    );
  });

  it("keeps the last 10 digits of a pasted number", () => {
    renderForm();

    fireEvent.change(screen.getByLabelText("Mobile number"), {
      target: { value: "+91 98765 43210" },
    });

    expect(screen.getByLabelText("Mobile number")).toHaveValue("9876543210");
  });

  it.each(["987654321", "5876543210", ""])("refuses %j without calling the API", async (phone) => {
    renderForm();
    fillPhone(phone);

    await click("Send code");

    expect(alert()).toHaveTextContent(
      "Enter a 10-digit Indian mobile number starting with 6, 7, 8 or 9.",
    );
    expect(auth.startChallenge).not.toHaveBeenCalled();
  });

  it("needs the Terms and Privacy Notice accepted", async () => {
    renderForm();
    fillPhone("9876543210", { legal: false });

    await click("Send code");

    expect(alert()).toHaveTextContent(
      "Accept the Terms of Use and the Privacy Notice to continue.",
    );
    expect(auth.startChallenge).not.toHaveBeenCalled();
  });

  it("keeps under-18s as guests: no code is sent and browsing stays open (LEG-02)", async () => {
    renderForm();
    fillPhone("9876543210", { adult: false });

    await click("Send code");

    expect(screen.getByRole("status")).toHaveTextContent(
      "You need to be 18 or older to create an account. You can still search and browse.",
    );
    expect(screen.getByRole("link", { name: "Continue browsing" })).toHaveAttribute("href", "/en");
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    expect(auth.startChallenge).not.toHaveBeenCalled();
  });

  it("sends the code and moves to step 2 with the masked number", async () => {
    await reachCodeStep();

    expect(auth.startChallenge).toHaveBeenCalledWith("9876543210", "en");
    expect(screen.getByText("We sent a code to +91******3210.")).toBeVisible();
    const code = screen.getByLabelText("6-digit code");
    expect(code).toHaveAttribute("autocomplete", "one-time-code");
    expect(code).toHaveAttribute("inputmode", "numeric");
    expect(code).toHaveFocus();
  });

  it.each([
    [new ApiError(503, "dependency_unavailable", 30), "Couldn't send SMS. Try again shortly."],
    [
      new ApiError(400, "validation_failed", null),
      "Enter a 10-digit Indian mobile number starting with 6",
    ],
    [
      new ApiError(0, "network", null),
      "We couldn't reach itsNearby. Check your connection and try again.",
    ],
    [new ApiError(500, "internal_error", null), "Something went wrong. Try again."],
    [new Error("unexpected"), "Something went wrong. Try again."],
  ])("explains a failed send (%s)", async (failure, message) => {
    auth.startChallenge.mockRejectedValueOnce(failure);
    renderForm();
    fillPhone("9876543210");

    await click("Send code");

    expect(alert()).toHaveTextContent(message);
    expect(screen.getByLabelText("Mobile number")).toBeVisible(); // still on step 1
  });

  it("counts down a rate limit from Retry-After and then lets the user try again", async () => {
    auth.startChallenge.mockRejectedValueOnce(new ApiError(429, "rate_limited", 3));
    renderForm();
    fillPhone("9876543210");

    await click("Send code");

    expect(alert()).toHaveTextContent("Too many attempts. Try again in 3 s.");
    expect(screen.getByRole("button", { name: "Send code" })).toBeDisabled();
    tick(1);
    expect(alert()).toHaveTextContent("Try again in 2 s.");
    tick(2);
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Send code" })).toBeEnabled();
  });

  it("waits a minute on a rate limit without Retry-After", async () => {
    auth.startChallenge.mockRejectedValueOnce(new ApiError(429, "rate_limited", null));
    renderForm();
    fillPhone("9876543210");

    await click("Send code");

    expect(alert()).toHaveTextContent("Try again in 60 s.");
  });

  it("renders in Kannada", async () => {
    renderForm("kn");
    fireEvent.change(screen.getByLabelText("ಮೊಬೈಲ್ ಸಂಖ್ಯೆ"), { target: { value: "12" } });

    await click("ಕೋಡ್ ಕಳುಹಿಸಿ");

    expect(alert()).toHaveTextContent(
      "6, 7, 8 ಅಥವಾ 9 ರಿಂದ ಆರಂಭವಾಗುವ 10 ಅಂಕಿಯ ಭಾರತೀಯ ಮೊಬೈಲ್ ಸಂಖ್ಯೆಯನ್ನು ನಮೂದಿಸಿ.",
    );
    expect(screen.getByRole("link", { name: "ಬಳಕೆಯ ನಿಯಮಗಳು" })).toHaveAttribute(
      "href",
      "/kn/legal/terms",
    );
  });
});

describe("step 2: the code", () => {
  it("signs in, records the consents and goes back to the page with its action", async () => {
    await reachCodeStep();

    await submitCode("123456");

    expect(auth.verifyCode).toHaveBeenCalledWith("challenge-1", "123456");
    expect(auth.recordRequiredConsents).toHaveBeenCalledOnce();
    expect(router.replace).toHaveBeenCalledWith(RETURN_TO);
  });

  it("accepts digits only, at most 6", async () => {
    await reachCodeStep();

    fireEvent.change(screen.getByLabelText("6-digit code"), { target: { value: "12 34-5678" } });

    expect(screen.getByLabelText("6-digit code")).toHaveValue("123456");
  });

  it("asks for all 6 digits before calling the API", async () => {
    await reachCodeStep();

    await submitCode("12345");

    expect(alert()).toHaveTextContent("Enter the 6-digit code.");
    expect(auth.verifyCode).not.toHaveBeenCalled();
  });

  it("counts the attempts left, then asks for a new code after the fifth wrong one", async () => {
    auth.verifyCode.mockRejectedValue(new ApiError(401, "otp_invalid", null));
    await reachCodeStep();

    await submitCode("000000");
    expect(alert()).toHaveTextContent("Incorrect code. 4 attempts left.");
    for (let i = 0; i < 3; i++) await click("Verify and sign in");
    expect(alert()).toHaveTextContent("Incorrect code. 1 attempts left.");
    await click("Verify and sign in");

    expect(alert()).toHaveTextContent("No attempts left. Request a new code.");
    expect(screen.getByRole("button", { name: "Verify and sign in" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "Get a new code" })).toBeEnabled();
  });

  it.each(["otp_expired", "otp_already_used"])("offers a new code after %s", async (code) => {
    auth.verifyCode.mockRejectedValueOnce(new ApiError(401, code, null));
    await reachCodeStep();

    await submitCode("123456");

    expect(alert()).toHaveTextContent("Code expired. Request a new one.");
    expect(screen.getByRole("button", { name: "Verify and sign in" })).toBeDisabled();
  });

  it("starts a new code for the same number, with fresh attempts", async () => {
    auth.verifyCode.mockRejectedValueOnce(new ApiError(401, "otp_expired", null));
    await reachCodeStep();
    await submitCode("123456");
    auth.startChallenge.mockResolvedValueOnce({
      challengeId: "challenge-2",
      maskedPhone: "+91******3210",
    });

    await click("Get a new code");

    expect(auth.startChallenge).toHaveBeenLastCalledWith("9876543210", "en");
    expect(screen.getByRole("status")).toHaveTextContent("A new code is on its way.");
    expect(screen.getByLabelText("6-digit code")).toHaveValue("");
    expect(screen.getByRole("button", { name: "Resend code in 30 s" })).toBeDisabled();
    auth.verifyCode.mockRejectedValueOnce(new ApiError(401, "otp_invalid", null));
    await submitCode("000000");
    expect(alert()).toHaveTextContent("4 attempts left.");
    expect(auth.verifyCode).toHaveBeenLastCalledWith("challenge-2", "000000");
  });

  it("tells a blocked account it can't sign in", async () => {
    auth.verifyCode.mockRejectedValueOnce(new ApiError(403, "forbidden", null));
    await reachCodeStep();

    await submitCode("123456");

    expect(alert()).toHaveTextContent("This account can't sign in.");
  });

  it("explains a code the API refused as malformed", async () => {
    auth.verifyCode.mockRejectedValueOnce(new ApiError(400, "validation_failed", null));
    await reachCodeStep();

    await submitCode("123456");

    expect(alert()).toHaveTextContent("Enter the 6-digit code.");
  });

  it("holds verify while the sign-in limit counts down (10 a minute per IP)", async () => {
    auth.verifyCode.mockRejectedValueOnce(new ApiError(429, "rate_limited", 20));
    await reachCodeStep();

    await submitCode("123456");

    expect(alert()).toHaveTextContent("Too many attempts. Try again in 20 s.");
    expect(screen.getByRole("button", { name: "Verify and sign in" })).toBeDisabled();
    tick(20);
    expect(screen.getByRole("button", { name: "Verify and sign in" })).toBeEnabled();
  });

  it("retries only the consents when recording them failed after a good code", async () => {
    auth.recordRequiredConsents.mockRejectedValueOnce(new ApiError(0, "network", null));
    await reachCodeStep();
    await submitCode("123456");
    expect(alert()).toHaveTextContent("We couldn't reach itsNearby.");
    expect(router.replace).not.toHaveBeenCalled();

    await click("Verify and sign in");

    expect(auth.verifyCode).toHaveBeenCalledOnce(); // the code is spent; it is not sent again
    expect(auth.recordRequiredConsents).toHaveBeenCalledTimes(2);
    expect(router.replace).toHaveBeenCalledWith(RETURN_TO);
  });

  it("enables resend after 30 seconds and resends in the page language", async () => {
    await reachCodeStep();
    expect(screen.getByRole("button", { name: "Resend code in 30 s" })).toBeDisabled();

    tick(30);
    await click("Resend code");

    expect(auth.resendChallenge).toHaveBeenCalledWith("challenge-1", "en");
    expect(screen.getByRole("status")).toHaveTextContent("A new code is on its way.");
    expect(screen.getByRole("button", { name: "Resend code in 30 s" })).toBeDisabled();
  });

  it.each(["invalid_state_transition", "not_found"])(
    "offers a new code when the old one can't be resent (%s)",
    async (code) => {
      auth.resendChallenge.mockRejectedValueOnce(new ApiError(422, code, null));
      await reachCodeStep();
      tick(30);

      await click("Resend code");

      expect(alert()).toHaveTextContent("Code expired. Request a new one.");
      expect(screen.getByRole("button", { name: "Get a new code" })).toBeEnabled();
    },
  );

  it("holds resend during a rate limit", async () => {
    auth.resendChallenge.mockRejectedValueOnce(new ApiError(429, "rate_limited", 120));
    await reachCodeStep();
    tick(30);

    await click("Resend code");

    expect(alert()).toHaveTextContent("Too many attempts. Try again in 120 s.");
    expect(screen.getByRole("button", { name: "Resend code" })).toBeDisabled();
  });

  it("goes back to step 1 with the number kept", async () => {
    await reachCodeStep();

    await click("Change number");

    expect(screen.getByLabelText("Mobile number")).toHaveValue("9876543210");
    expect(screen.queryByLabelText("6-digit code")).not.toBeInTheDocument();
  });

  it("verifies a new number after a change, even if the old one had signed in", async () => {
    auth.recordRequiredConsents.mockRejectedValueOnce(new ApiError(0, "network", null));
    await reachCodeStep();
    await submitCode("123456");
    await click("Change number");
    await click("Send code");

    await submitCode("654321");

    expect(auth.verifyCode).toHaveBeenLastCalledWith("challenge-1", "654321");
    expect(router.replace).toHaveBeenCalledWith(RETURN_TO);
  });

  it("disables the buttons while a request is running", async () => {
    let finish!: () => void;
    auth.verifyCode.mockReturnValueOnce(new Promise<void>((resolve) => (finish = resolve)));
    await reachCodeStep();
    fireEvent.change(screen.getByLabelText("6-digit code"), { target: { value: "123456" } });

    await click("Verify and sign in");

    expect(screen.getByRole("button", { name: "Verify and sign in" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "Change number" })).toBeDisabled();
    await act(async () => finish());
    expect(router.replace).toHaveBeenCalled();
  });
});
