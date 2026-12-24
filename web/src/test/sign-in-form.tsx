import { act, fireEvent, render, screen } from "@testing-library/react";
import { vi } from "vitest";
import { SignInForm } from "@/app/[locale]/signin/SignInForm";
import type { Locale } from "@/lib/i18n";

// Shared steps for the sign-in form tests (SignInForm.phone.test.tsx, SignInForm.code.test.tsx).
// Each test file keeps its own vi.mock calls: Vitest hoists them per file.

/** What the form calls once signed in, with the consents recorded. */
export const onSignedIn = vi.fn();
export const MOBILE = "9999900001"; // the fake range (coding standards §6)

export const inSeconds = (seconds: number) => new Date(Date.now() + seconds * 1000).toISOString();

/** An API-10.1 answer; the resend wait comes from the API. */
export const challengeOf = (challengeId: string, resendAfterSeconds = 30) => ({
  challengeId,
  maskedPhone: "+91******0001",
  expiresAt: inSeconds(300),
  resendAvailableAt: inSeconds(resendAfterSeconds),
});

export function renderForm(locale: Locale = "en", onBrowse?: () => void) {
  render(<SignInForm locale={locale} onSignedIn={onSignedIn} onBrowse={onBrowse} />);
}

export async function click(name: string | RegExp) {
  await act(async () => {
    fireEvent.click(screen.getByRole("button", { name }));
  });
}

export function fillPhone(value: string, { legal = true, adult = true } = {}) {
  fireEvent.change(screen.getByLabelText("Mobile number"), { target: { value } });
  if (legal) fireEvent.click(screen.getByRole("checkbox", { name: /Terms of Use/ }));
  if (adult) fireEvent.click(screen.getByRole("checkbox", { name: "I am 18 or older" }));
}

export async function reachCodeStep() {
  renderForm();
  fillPhone(MOBILE);
  await click("Send code");
}

export async function submitCode(code: string) {
  fireEvent.change(screen.getByLabelText("6-digit code"), { target: { value: code } });
  await click("Verify and sign in");
}

/** Advances fake timers one second at a time, as the countdowns tick. */
export function tick(seconds: number) {
  for (let i = 0; i < seconds; i++) act(() => vi.advanceTimersByTime(1000));
}

/** The page's error message (role="alert"; named so it doesn't hide window.alert). */
export const errorAlert = () => screen.getByRole("alert");
export const button = (name: string | RegExp) => screen.getByRole("button", { name });
