import { act, fireEvent, screen, within } from "@testing-library/react";
import { expect } from "vitest";
import type { Session } from "@/lib/auth";
import type { BranchOutcome, ProviderBranch } from "@/lib/branches-api";
import type { ShopFixOutcome } from "@/lib/shop-fix";
import { aProviderBranch } from "./branch-fixtures";

// ST-053 slices c1, c2: what the branch pages' tests share (CS-10 split them by section).

/** Matches the call guard of the person the tests sign in by default. */
export const PERSON = expect.objectContaining({ userId: "user-1" });

export function signedIn(preferredLocale = "en", id = "user-1"): Session {
  return {
    status: "signed-in",
    user: { id, phoneMasked: "+91******0001", displayName: null, preferredLocale },
  };
}

export const found = (branch: ProviderBranch): BranchOutcome<ProviderBranch> => ({
  status: "found",
  value: branch,
});

export const type = (label: string, value: string) =>
  fireEvent.change(screen.getByLabelText(label), { target: { value } });

export const click = (name: string, inside: HTMLElement = document.body) =>
  act(async () => fireEvent.click(within(inside).getByRole("button", { name })));

export const section = (name: string) => screen.getByRole("region", { name });

/** A GPS fix at the shop, at full precision (S-58: the page keeps every digit). */
export const fixedAt = (lat: number, lon: number, accuracyM: number): ShopFixOutcome => ({
  status: "fixed",
  fix: { lat, lon, accuracyM },
});

/** A branch with no shop: customers see only its service area (LOC-05). */
export const serviceArea = () =>
  aProviderBranch({
    locationType: "SERVICE_AREA_ONLY",
    publicLocation: null,
    pincode: null,
    isLocationApproximate: false,
    locationSource: null,
    privateAddress: { line1: "2nd Cross", line2: null, landmark: null, pincode: "560034" },
  });

/** jsdom has the <dialog> but not its modal behaviour: stand in for the browser's (c2's sheets). */
export function standInForDialogs(): () => void {
  HTMLDialogElement.prototype.showModal = function (this: HTMLDialogElement) {
    this.setAttribute("open", "");
  };
  HTMLDialogElement.prototype.close = function (this: HTMLDialogElement) {
    this.removeAttribute("open");
  };
  return () => {
    Reflect.deleteProperty(HTMLDialogElement.prototype, "showModal");
    Reflect.deleteProperty(HTMLDialogElement.prototype, "close");
  };
}
