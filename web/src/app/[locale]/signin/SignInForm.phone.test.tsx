import { fireEvent, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ApiError } from "@/lib/auth";
import { BRAND_NAME } from "@/lib/brand";
import { t } from "@/lib/i18n";
import { fieldErrors } from "@/test/field-errors";
import {
  errorAlert,
  button,
  challengeOf,
  click,
  fillPhone,
  inSeconds,
  MOBILE,
  reachCodeStep,
  renderForm,
  tick,
} from "@/test/sign-in-form";

// SCR-WC-12 / SCR-MC-18 step 1 (ST-013): the +91 mobile, Terms and Privacy, 18 or older.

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
      target: { value: "+91 99999 00001" },
    });

    expect(screen.getByLabelText("Mobile number")).toHaveValue(MOBILE);
  });

  it.each(["999990000", "5999900001", ""])("refuses %j without calling the API", async (phone) => {
    renderForm();
    fillPhone(phone);

    await click("Send code");

    expect(fieldErrors()).toEqual([
      "Enter a 10-digit Indian mobile number starting with 6, 7, 8 or 9.",
    ]);
    // The error is tied to the field for screen readers.
    const field = screen.getByLabelText("Mobile number");
    expect(field).toHaveAttribute("aria-invalid", "true");
    expect(field).toHaveAccessibleDescription(
      "+91 Enter a 10-digit Indian mobile number starting with 6, 7, 8 or 9.",
    );
    expect(auth.startChallenge).not.toHaveBeenCalled();
  });

  it("needs the Terms and Privacy Notice accepted", async () => {
    renderForm();
    fillPhone(MOBILE, { legal: false });

    await click("Send code");

    expect(fieldErrors()).toEqual(["Accept the Terms of Use and the Privacy Notice to continue."]);
    expect(auth.startChallenge).not.toHaveBeenCalled();
  });

  it("says both at once, each at its field until that field is right (BUG-050)", async () => {
    renderForm();
    fillPhone("999", { legal: false });
    await click("Send code");
    const mobile = screen.getByLabelText("Mobile number");
    const [wrongNumber, terms] = [
      t("en", "signin.phone.invalid"),
      t("en", "signin.consent.legalRequired"),
    ];
    expect(fieldErrors()).toEqual([wrongNumber, terms]);
    expect(mobile).toHaveFocus();

    fireEvent.change(mobile, { target: { value: "99999" } });
    expect(fieldErrors()).toEqual([wrongNumber, terms]);
    fireEvent.change(mobile, { target: { value: MOBILE } });
    expect(fieldErrors()).toEqual([terms]);
    fireEvent.click(screen.getByRole("checkbox", { name: /Terms of Use/ }));
    expect(fieldErrors()).toEqual([]);
  });

  it("says the API's refusal of the number at once, until the number is another", async () => {
    auth.startChallenge.mockRejectedValueOnce(new ApiError(400, "validation_failed", null));
    renderForm();
    fillPhone(MOBILE);
    await click("Send code");
    expect(screen.getAllByRole("alert").map((alert) => alert.textContent)).toEqual(fieldErrors());
    expect(fieldErrors()).toEqual([t("en", "signin.phone.invalid")]);

    fireEvent.change(screen.getByLabelText("Mobile number"), { target: { value: "9876500042" } });
    expect(fieldErrors()).toEqual([]);
  });

  it("points only the control in error at the message (WCAG 3.3.1)", async () => {
    renderForm();
    fillPhone(MOBILE, { legal: false });

    await click("Send code");

    const legal = screen.getByRole("checkbox", { name: /Terms of Use/ });
    expect(legal).toHaveAttribute("aria-invalid", "true");
    expect(legal).toHaveAccessibleDescription(
      "Accept the Terms of Use and the Privacy Notice to continue.",
    );
    expect(screen.getByLabelText("Mobile number")).toHaveAttribute("aria-invalid", "false");
  });

  it("marks no control for an error about the request itself", async () => {
    auth.startChallenge.mockRejectedValueOnce(new ApiError(0, "network", null));
    renderForm();
    fillPhone(MOBILE);

    await click("Send code");

    expect(errorAlert()).toHaveTextContent(`We couldn't reach ${BRAND_NAME}.`);
    expect(screen.getByLabelText("Mobile number")).toHaveAttribute("aria-invalid", "false");
    expect(screen.getByLabelText("Mobile number")).toHaveAccessibleDescription("+91");
  });

  it("keeps under-18s as guests: no code is sent and browsing stays open (LEG-02)", async () => {
    renderForm();
    fillPhone(MOBILE, { adult: false });

    await click("Send code");

    expect(screen.getByRole("status")).toHaveTextContent(
      "You need to be 18 or older to create an account. You can still search and browse.",
    );
    expect(screen.getByRole("link", { name: "Continue browsing" })).toHaveAttribute("href", "/en");
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    expect(auth.startChallenge).not.toHaveBeenCalled();
  });

  it("lets an under-18 go on browsing where they are, in the sheet (ST-097d)", async () => {
    const onBrowse = vi.fn();
    renderForm("en", onBrowse);
    fillPhone(MOBILE, { adult: false });
    await click("Send code");

    await click("Continue browsing");

    expect(onBrowse).toHaveBeenCalledOnce();
    expect(screen.queryByRole("link", { name: "Continue browsing" })).toBeNull();
  });

  it("links each of the two texts from the sentence, in a new tab (LEG-04)", () => {
    renderForm();

    for (const [name, path] of [
      ["Terms of Use", "terms"],
      ["Privacy Notice", "privacy"],
    ]) {
      const link = screen.getByRole("link", { name });
      expect(link).toHaveAttribute("href", `/en/legal/${path}`);
      expect(link).toHaveAttribute("target", "_blank");
    }
    expect(
      screen.getByRole("checkbox", {
        name: "I accept the Terms of Use and the Privacy Notice",
      }),
    ).not.toBeChecked();
  });

  it("sends the code and moves to step 2 with the masked number", async () => {
    await reachCodeStep();

    expect(auth.startChallenge).toHaveBeenCalledWith(MOBILE, "en");
    expect(screen.getByText("We sent a code to +91******0001.")).toBeVisible();
    const code = screen.getByLabelText("6-digit code");
    expect(code).toHaveAttribute("autocomplete", "one-time-code");
    expect(code).toHaveAttribute("inputmode", "numeric");
    expect(code).toHaveAttribute("aria-invalid", "false");
    expect(code).toHaveFocus();
  });

  // Only the API's validation answer is about the mobile field; the rest are about the request.
  it.each([
    [
      new ApiError(503, "dependency_unavailable", null),
      "Couldn't send the code. Try again shortly.",
      false,
    ],
    [new ApiError(400, "validation_failed", null), "Enter a 10-digit Indian mobile number", true],
    [
      new ApiError(0, "network", null),
      `We couldn't reach ${BRAND_NAME}. Check your connection`,
      false,
    ],
    [new ApiError(500, "internal_error", null), "Something went wrong. Try again.", false],
    [new Error("unexpected"), "Something went wrong. Try again.", false],
  ])("explains a failed send (%s)", async (failure, message, isMobileInvalid) => {
    auth.startChallenge.mockRejectedValueOnce(failure);
    renderForm();
    fillPhone(MOBILE);

    await click("Send code");

    expect(errorAlert()).toHaveTextContent(message);
    expect(screen.getByLabelText("Mobile number")).toHaveAttribute(
      "aria-invalid",
      String(isMobileInvalid),
    );
    expect(screen.getByLabelText("Mobile number")).toBeVisible(); // still on step 1
  });

  it("counts down a rate limit from Retry-After and then lets the user try again", async () => {
    auth.startChallenge.mockRejectedValueOnce(new ApiError(429, "rate_limited", 3));
    renderForm();
    fillPhone(MOBILE);

    await click("Send code");

    expect(errorAlert()).toHaveTextContent("Too many attempts. Try again in 3 s.");
    expect(button("Send code")).toBeDisabled();
    tick(1);
    expect(errorAlert()).toHaveTextContent("Try again in 2 s.");
    tick(2);
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    expect(button("Send code")).toBeEnabled();
  });

  // BUG-064: a 503 that names a wait means that codes to this number are paused (DEC-005).
  it("says when codes are paused, and holds Send code until then", async () => {
    auth.startChallenge.mockRejectedValueOnce(new ApiError(503, "dependency_unavailable", 90));
    renderForm();
    fillPhone(MOBILE);

    await click("Send code");

    expect(errorAlert()).toHaveTextContent(
      "We can't send codes right now. Try again in 2 minutes.",
    );
    expect(screen.getByLabelText("Mobile number")).toHaveAttribute("aria-invalid", "false");
    expect(button("Send code")).toBeDisabled();
    tick(64);
    expect(errorAlert()).toHaveTextContent("Try again in 26 seconds.");
    tick(26);
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    expect(button("Send code")).toBeEnabled();
  });

  it("holds no longer than a day, whatever wait the answer names", async () => {
    auth.startChallenge.mockRejectedValueOnce(new ApiError(503, "dependency_unavailable", 9e9));
    renderForm();
    fillPhone(MOBILE);

    await click("Send code");

    expect(errorAlert()).toHaveTextContent("Try again in 24 hours.");
  });

  it("lets a corrected number go at once: the pause is the first number's", async () => {
    auth.startChallenge.mockRejectedValueOnce(new ApiError(503, "dependency_unavailable", 866));
    renderForm();
    fillPhone(MOBILE);
    await click("Send code");
    const mobile = screen.getByLabelText("Mobile number");

    fireEvent.change(mobile, { target: { value: `${MOBILE} ` } });
    expect(button("Send code")).toBeDisabled(); // a space is no other number
    fireEvent.change(mobile, { target: { value: "9876500042" } });

    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    await click("Send code");
    expect(auth.startChallenge).toHaveBeenLastCalledWith("9876500042", "en");
    expect(screen.getByLabelText("6-digit code")).toBeVisible();
  });

  it("waits a minute on a rate limit without Retry-After", async () => {
    auth.startChallenge.mockRejectedValueOnce(new ApiError(429, "rate_limited", null));
    renderForm();
    fillPhone(MOBILE);

    await click("Send code");

    expect(errorAlert()).toHaveTextContent("Try again in 60 s.");
  });

  it("renders in Kannada", async () => {
    renderForm("kn");
    fireEvent.change(screen.getByLabelText("ಮೊಬೈಲ್ ಸಂಖ್ಯೆ"), { target: { value: "12" } });

    await click("ಕೋಡ್ ಕಳುಹಿಸಿ");

    expect(fieldErrors()).toEqual([
      "6, 7, 8 ಅಥವಾ 9 ರಿಂದ ಆರಂಭವಾಗುವ 10 ಅಂಕಿಯ ಭಾರತೀಯ ಮೊಬೈಲ್ ಸಂಖ್ಯೆಯನ್ನು ನಮೂದಿಸಿ.",
      t("kn", "signin.consent.legalRequired"),
    ]);
    // The page is in English alone (DEC-047).
    const terms = screen.getByRole("link", { name: "ಬಳಕೆಯ ನಿಯಮಗಳು" });
    expect(terms).toHaveAttribute("href", "/en/legal/terms");
    expect(terms).toHaveAttribute("hreflang", "en");
  });
});
