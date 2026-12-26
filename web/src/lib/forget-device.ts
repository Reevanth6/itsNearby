import { forgetLocation } from "@/lib/location";
import { clearGuestRecentSearches } from "@/lib/recent-searches";

/**
 * What this browser itself remembers of a person who closes their account: the last area, the saved
 * places and the recent searches (ST-115, security review S-9). Others may use this device. What
 * the tab keeps of its results goes with the sign-out (`ForgetSearches`).
 */
export function forgetThisDevice(): void {
  forgetLocation();
  clearGuestRecentSearches();
}
