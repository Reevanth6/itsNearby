// The shop owners of perf/data/provider-owners.sql, for provider-offer-update.js (ST-060 design §23.16 item 5). No k6
// imports, so node tests it, against the SQL's own numbers.

/** Owners 0 to 99. */
export const ownerCount = 100;

/** Owner 0's phone, as signInUsers counts the test range; the others' follow it. */
export const firstOwnerPhone = 0;

/** The id of an owner's one published offer. */
export function ownerOfferIdOf(ownerNumber) {
  return `00000000-0000-7000-9002-${ownerNumber.toString(16).padStart(12, "0")}`;
}

/** How many owners to sign in, one a virtual user; stops a profile that runs more than there are. */
export function ownersFor(virtualUserCount) {
  if (virtualUserCount > ownerCount)
    throw new Error(
      `The profile runs ${virtualUserCount} virtual users and perf/data/provider-owners.sql has ${ownerCount} ` +
        "owners: add owners there and in perf/k6/lib/provider-owners.js",
    );
  return virtualUserCount;
}
