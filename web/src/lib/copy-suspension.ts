// What an owner is told about a suspension (ST-081 slice 3; design §7; DEC-076). One sentence for
// every reason: leaving a reason out only for fraud would itself say "fraud" (D-12).

import { BRAND_NAME } from "./brand";

export const englishSuspension = {
  "wp.suspended.business":
    `${BRAND_NAME} has suspended this business. ` + "Customers can't see it. Contact support.",
  "wp.suspended.branch":
    `${BRAND_NAME} has suspended this branch. ` + "Customers can't see it. Contact support.",
  "wp.suspended.now": "This can't be changed now. Nothing was saved. Reload to see why.",
  "wp.suspended.readOnly": "It can't be changed while it is suspended.",
  "wp.suspended.liveStatus": "Live status can't be set while it is suspended.",
} as const;

export type SuspensionCopyKey = keyof typeof englishSuspension;

/** English until Kannada comes back (DEC-031, DEC-071). */
export const kannadaSuspension: Record<SuspensionCopyKey, string> = englishSuspension;
