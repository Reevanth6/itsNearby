import { act, cleanup, fireEvent, render, screen, within } from "@testing-library/react";
import { vi } from "vitest";
import { YourData } from "@/components/account/YourData";
import type { AccountRequest, ClosingBusiness } from "@/lib/account-api";
import type { Locale } from "@/lib/i18n";

// Shared steps for the "Your data" tests (ST-115). Each test file keeps its own vi.mock calls:
// Vitest hoists them per file.

export const user = {
  id: "u1",
  phoneMasked: "+91******0001",
  displayName: null,
  preferredLocale: "en",
};

export const file = (change: Partial<AccountRequest> = {}): AccountRequest => ({
  kind: "DATA_EXPORT",
  status: "COMPLETED",
  requestedAt: "2026-12-26T06:00:00Z", // the page's own now (setUpPage)
  fileId: "file-1",
  readyUntil: "2027-01-02T06:00:00Z",
  ...change,
});
export const making = file({ status: "REQUESTED", fileId: null, readyUntil: null });

export const shop = (name: string, change: Partial<ClosingBusiness> = {}): ClosingBusiness => ({
  id: name,
  name,
  outcome: "STAYS_UNMANAGED",
  hasPublicPlace: true,
  ...change,
});

export const inSeconds = (seconds: number) => new Date(Date.now() + seconds * 1000).toISOString();

/** An API-10.1 answer to the page's own code. */
export const challenge = () => ({
  challengeId: "step-1",
  maskedPhone: "+91******0001",
  resendAvailableAt: inSeconds(30),
});

export const button = (name: string) => screen.getByRole("button", { name });
export const sheet = (name = "Confirm it's you") => screen.queryByRole("dialog", { name });

export async function click(name: string) {
  await act(async () => {
    fireEvent.click(button(name));
  });
}

export async function open(locale: Locale = "en") {
  await act(async () => {
    render(<YourData locale={locale} />);
  });
}

export async function enterCode(code = "417123", confirm = "Get my file") {
  fireEvent.change(screen.getByLabelText("6-digit code"), { target: { value: code } });
  await act(async () => {
    fireEvent.click(within(sheet()!).getByRole("button", { name: confirm }));
  });
}

/** Time stands still, and jsdom's dialogs open and close as a browser's do. */
export function setUpPage() {
  vi.useFakeTimers({ now: new Date("2026-12-26T06:00:00Z") });
  HTMLDialogElement.prototype.showModal = function (this: HTMLDialogElement) {
    this.setAttribute("open", "");
  };
  HTMLDialogElement.prototype.close = function (this: HTMLDialogElement) {
    this.removeAttribute("open");
  };
}

export function tearDownPage() {
  cleanup();
  vi.useRealTimers();
  Reflect.deleteProperty(HTMLDialogElement.prototype, "showModal");
  Reflect.deleteProperty(HTMLDialogElement.prototype, "close");
}
