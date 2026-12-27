import { act } from "@testing-library/react";
import { ApiError } from "@/lib/api-problem";
import type { Session } from "@/lib/auth";
import { notingMissingConsents } from "@/lib/missing-consents";

// Shared steps for the tests of the consents asked again (BUG-038).

export const signedIn = (id: string): Session => ({
  status: "signed-in",
  user: { id, phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
});

/** What GET /v1/me/consents answers. */
export const consents = (...missing: string[]) =>
  new Response(
    JSON.stringify({
      consents: [],
      missing,
      currentVersions: { TERMS: "2027-01", PRIVACY: "2026-10", AGE_18_PLUS: "2026-11" },
    }),
  );

/** A call of this person's that the API refuses, as `withToken` makes it. */
export async function refuse(userId: string, isRead: boolean, code = "consent_required") {
  const send = () => Promise.reject(new ApiError(403, code, null));
  await act(() => notingMissingConsents(userId, isRead, send).catch(() => undefined));
}

/** jsdom has the dialog but not its modal behaviour: stand in for the browser's. */
export function openDialogs(): void {
  HTMLDialogElement.prototype.showModal = function (this: HTMLDialogElement) {
    this.setAttribute("open", "");
  };
  HTMLDialogElement.prototype.close = function (this: HTMLDialogElement) {
    this.removeAttribute("open");
  };
}

export function closeDialogs(): void {
  Reflect.deleteProperty(HTMLDialogElement.prototype, "showModal");
  Reflect.deleteProperty(HTMLDialogElement.prototype, "close");
}
