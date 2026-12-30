// The branch pages' copy (ST-053 slice c1; design §12 SCR-WP-05/06, §33.2, §33.3, §33.10). Kept
// apart from copy-provider.ts for its size; copy-provider.ts spreads it into its tables, so a
// missing Kannada key fails the type check (NFR-11.4). Kannada strings are drafts under DEC-031
// until a fluent reader confirms them (ST-106).

import { BRAND_NAME } from "./brand";

export const englishBranches = {
  "wp.branches.title": "Branches",
  "wp.branches.add": "Add branch",
  "wp.branches.empty": "No branches yet. Add your first branch so customers can find you.",
  "wp.branches.emptyManager": "You don't manage any branch of this business yet.",
  "wp.branches.status.PUBLISHED": "Published",
  "wp.branches.status.DRAFT": "Draft – not published",
  "wp.branches.status.HIDDEN": "Hidden from customers",
  "wp.branches.status.SUSPENDED": "Suspended by our team",
  "wp.branches.ready": "Ready to publish",
  "wp.branches.notReady": "Not ready to publish",
  "wp.branches.column.name": "Branch",
  "wp.branches.column.status": "Status",
  "wp.branches.column.type": "Type",
  "wp.branches.column.locality": "Locality",
  "wp.branches.column.ready": "Publishing",
  "wp.branches.column.live": "Live status",
  "wp.branches.liveNone": "Not set",
  "wp.branches.noLocality": "Not set",
  "wp.branches.choose": "Choose a branch",
  "wp.branches.all": "All branches",
  "wp.branch.type.STOREFRONT": "Shop – customers visit",
  "wp.branch.type.SERVICE_AREA_ONLY": "Service at the customer's place",
  "wp.branch.type.HYBRID": "Both",
  "wp.branch.typeLegend": "How do customers reach you?",
  "wp.branch.typeTitle": "Type",
  "wp.branch.typeFixed": "This can't be changed. For another type, add a new branch.",
  "wp.branch.nameTitle": "Name",
  "wp.branch.name": "Branch name",
  "wp.branch.nameKn": "Branch name in Kannada (optional)",
  "wp.branch.locationTitle": "Location",
  "wp.branch.privateTitle": "Your address",
  "wp.branch.privateAddress": "Private – never shown to customers",
  "wp.branch.privateHint":
    "We use it only to check where you work. Customers see the areas you serve, not this address.",
  "wp.branch.line1": "Shop or door number, building and street",
  "wp.branch.privateLine1": "House or flat number, building and street",
  "wp.branch.line2": "Floor, block or more (optional)",
  "wp.branch.landmark": "Landmark (optional)",
  "wp.branch.pincode": "Pincode",
  "wp.branch.locality": "Locality: {locality}",
  "wp.branch.changeLocality": "Change locality",
  "wp.branch.chooseLocality": "Type your area, then choose it from the list.",
  "wp.branch.error.line1": "Enter the shop or door number, building and street.",
  "wp.branch.error.privateLine1": "Enter the house or flat number, building and street.",
  "wp.branch.current": "Saved location: {address}",
  "wp.branch.noLocation": "No location saved yet.",
  "wp.branch.approximate":
    "Found from the address, so customers see distances as approximate (~). Confirm it by GPS " +
    "when you're at the branch.",
  "wp.branch.gps": "I'm at this branch now – use my location",
  "wp.branch.gpsHint": "Use this only when you're there.",
  "wp.branch.gpsWaiting": "Finding your location…",
  "wp.branch.gpsAccuracy": "Accurate to about {m} m",
  "wp.branch.gpsTooFar": "Move closer to the entrance and try again.",
  "wp.branch.gpsBlocked": "Location is blocked in your browser. Use your address instead.",
  "wp.branch.gpsFailed": "We couldn't find your location. Try again, or use your address instead.",
  "wp.branch.useAddress": "Use my address instead",
  "wp.branch.lookUp": "Find this address",
  "wp.branch.lookingUp": "Finding the address…",
  "wp.branch.lookupsLeft": "{count} address checks left today",
  "wp.branch.confirmTitle": "Confirm this branch's location",
  "wp.branch.confirmBody":
    "We found {address}. Customers will see distances to it as approximate (~) until you confirm " +
    "it by GPS at the branch.",
  "wp.branch.tooRough":
    "We could find only the locality, not the exact place. Use your location when you're at the " +
    "branch.",
  "wp.branch.lookupLimit":
    "You've used today's address checks. Try again tomorrow, or use your location at the branch.",
  "wp.branch.lookupDown":
    "Addresses can't be checked right now. If you're at the branch, use your location instead.",
  "wp.branch.outsideRegion": "Outside Bengaluru service area",
  "wp.branch.limitReached":
    "This business has as many branches as it can. Archive one to add another.",
  "wp.branch.needsLocation": "Use your location or find the address before saving.",
  "wp.branch.saveLocation": "Save location",
  "wp.branch.locationWaiting":
    "Waiting for our team to check this location. Customers still see the previous location.",
  "wp.branch.locationWaitingNew":
    "Waiting for our team to check this location. You can publish the branch after that.",
  "wp.branch.pendingAddress": "Waiting to be checked: {address}",
  "wp.branch.changedElsewhere":
    "Someone else changed this branch while you were editing this section. Save to replace it " +
    "with what you typed, or reload to see theirs.",
  "wp.branch.pageTitle": `{branch} – {business} – ${BRAND_NAME}`,
  "wp.branch.viewPublic": "View public listing",
  "wp.error.pincode": "Enter a Bengaluru pincode (560xxx or 562xxx).",
  "wp.error.nameLength": "Use 2 to {max} characters.",
} as const;

export type BranchesCopyKey = keyof typeof englishBranches;

// Prettier counts Kannada's vowel signs as no width, so it joins lines that are over 100 characters
// (CS-31) back into one; this table is wrapped by hand.
// prettier-ignore
export const kannadaBranches: Record<BranchesCopyKey, string> = {
  "wp.branches.title": "ಶಾಖೆಗಳು",
  "wp.branches.add": "ಶಾಖೆ ಸೇರಿಸಿ",
  "wp.branches.empty":
    "ಇನ್ನೂ ಶಾಖೆಗಳಿಲ್ಲ. ಗ್ರಾಹಕರು ನಿಮ್ಮನ್ನು ಹುಡುಕಲು ಮೊದಲ ಶಾಖೆಯನ್ನು ಸೇರಿಸಿ.",
  "wp.branches.emptyManager": "ಈ ವ್ಯಾಪಾರದ ಯಾವುದೇ ಶಾಖೆಯನ್ನು ನೀವು ಇನ್ನೂ ನಿರ್ವಹಿಸುತ್ತಿಲ್ಲ.",
  "wp.branches.status.PUBLISHED": "ಪ್ರಕಟಿಸಲಾಗಿದೆ",
  "wp.branches.status.DRAFT": "ಕರಡು – ಪ್ರಕಟಿಸಿಲ್ಲ",
  "wp.branches.status.HIDDEN": "ಗ್ರಾಹಕರಿಂದ ಮರೆಮಾಡಲಾಗಿದೆ",
  "wp.branches.status.SUSPENDED": "ನಮ್ಮ ತಂಡ ತಡೆಹಿಡಿದಿದೆ",
  "wp.branches.ready": "ಪ್ರಕಟಿಸಲು ಸಿದ್ಧ",
  "wp.branches.notReady": "ಪ್ರಕಟಿಸಲು ಇನ್ನೂ ಸಿದ್ಧವಿಲ್ಲ",
  "wp.branches.column.name": "ಶಾಖೆ",
  "wp.branches.column.status": "ಸ್ಥಿತಿ",
  "wp.branches.column.type": "ಬಗೆ",
  "wp.branches.column.locality": "ಪ್ರದೇಶ",
  "wp.branches.column.ready": "ಪ್ರಕಟಣೆ",
  "wp.branches.column.live": "ಈಗಿನ ಸ್ಥಿತಿ",
  "wp.branches.liveNone": "ಹೊಂದಿಸಿಲ್ಲ",
  "wp.branches.noLocality": "ಹೊಂದಿಸಿಲ್ಲ",
  "wp.branches.choose": "ಶಾಖೆಯನ್ನು ಆರಿಸಿ",
  "wp.branches.all": "ಎಲ್ಲ ಶಾಖೆಗಳು",
  "wp.branch.type.STOREFRONT": "ಅಂಗಡಿ – ಗ್ರಾಹಕರು ಬರುತ್ತಾರೆ",
  "wp.branch.type.SERVICE_AREA_ONLY": "ಗ್ರಾಹಕರ ಸ್ಥಳಕ್ಕೆ ಸೇವೆ",
  "wp.branch.type.HYBRID": "ಎರಡೂ",
  "wp.branch.typeLegend": "ಗ್ರಾಹಕರು ನಿಮ್ಮನ್ನು ಹೇಗೆ ತಲುಪುತ್ತಾರೆ?",
  "wp.branch.typeTitle": "ಬಗೆ",
  "wp.branch.typeFixed": "ಇದನ್ನು ಬದಲಾಯಿಸಲು ಆಗುವುದಿಲ್ಲ. ಬೇರೆ ಬಗೆಗೆ ಹೊಸ ಶಾಖೆಯನ್ನು ಸೇರಿಸಿ.",
  "wp.branch.nameTitle": "ಹೆಸರು",
  "wp.branch.name": "ಶಾಖೆಯ ಹೆಸರು",
  "wp.branch.nameKn": "ಕನ್ನಡದಲ್ಲಿ ಶಾಖೆಯ ಹೆಸರು (ಐಚ್ಛಿಕ)",
  "wp.branch.locationTitle": "ಸ್ಥಳ",
  "wp.branch.privateTitle": "ನಿಮ್ಮ ವಿಳಾಸ",
  "wp.branch.privateAddress": "ಖಾಸಗಿ – ಗ್ರಾಹಕರಿಗೆ ಎಂದಿಗೂ ತೋರಿಸುವುದಿಲ್ಲ",
  "wp.branch.privateHint":
    "ನೀವು ಎಲ್ಲಿ ಕೆಲಸ ಮಾಡುತ್ತೀರಿ ಎಂದು ಪರಿಶೀಲಿಸಲು ಮಾತ್ರ ಇದನ್ನು ಬಳಸುತ್ತೇವೆ. ಗ್ರಾಹಕರಿಗೆ " +
    "ನೀವು ಸೇವೆ ನೀಡುವ ಪ್ರದೇಶಗಳು ಕಾಣಿಸುತ್ತವೆ, ಈ ವಿಳಾಸವಲ್ಲ.",
  "wp.branch.line1": "ಅಂಗಡಿ ಸಂಖ್ಯೆ, ಕಟ್ಟಡ ಮತ್ತು ರಸ್ತೆ",
  "wp.branch.privateLine1": "ಮನೆ ಅಥವಾ ಫ್ಲ್ಯಾಟ್ ಸಂಖ್ಯೆ, ಕಟ್ಟಡ ಮತ್ತು ರಸ್ತೆ",
  "wp.branch.line2": "ಮಹಡಿ, ಬ್ಲಾಕ್ ಅಥವಾ ಇನ್ನಷ್ಟು (ಐಚ್ಛಿಕ)",
  "wp.branch.landmark": "ಗುರುತಿನ ಸ್ಥಳ (ಐಚ್ಛಿಕ)",
  "wp.branch.pincode": "ಪಿನ್‌ಕೋಡ್",
  "wp.branch.locality": "ಪ್ರದೇಶ: {locality}",
  "wp.branch.changeLocality": "ಪ್ರದೇಶ ಬದಲಿಸಿ",
  "wp.branch.chooseLocality": "ನಿಮ್ಮ ಪ್ರದೇಶವನ್ನು ಟೈಪ್ ಮಾಡಿ, ನಂತರ ಪಟ್ಟಿಯಿಂದ ಆರಿಸಿ.",
  "wp.branch.error.line1": "ಅಂಗಡಿ ಸಂಖ್ಯೆ, ಕಟ್ಟಡ ಮತ್ತು ರಸ್ತೆಯನ್ನು ನಮೂದಿಸಿ.",
  "wp.branch.error.privateLine1": "ಮನೆ ಅಥವಾ ಫ್ಲ್ಯಾಟ್ ಸಂಖ್ಯೆ, ಕಟ್ಟಡ ಮತ್ತು ರಸ್ತೆಯನ್ನು ನಮೂದಿಸಿ.",
  "wp.branch.current": "ಉಳಿಸಿದ ಸ್ಥಳ: {address}",
  "wp.branch.noLocation": "ಇನ್ನೂ ಯಾವುದೇ ಸ್ಥಳ ಉಳಿಸಿಲ್ಲ.",
  "wp.branch.approximate":
    "ವಿಳಾಸದಿಂದ ಕಂಡುಹಿಡಿಯಲಾಗಿದೆ, ಆದ್ದರಿಂದ ಗ್ರಾಹಕರಿಗೆ ದೂರ ಅಂದಾಜು (~) ಆಗಿ ಕಾಣಿಸುತ್ತದೆ. " +
    "ಅಂಗಡಿಯಲ್ಲಿದ್ದಾಗ GPS ಮೂಲಕ ದೃಢೀಕರಿಸಿ.",
  "wp.branch.gps": "ನಾನು ಈಗ ನನ್ನ ಅಂಗಡಿಯಲ್ಲಿದ್ದೇನೆ – ನನ್ನ ಸ್ಥಳ ಬಳಸಿ",
  "wp.branch.gpsHint": "ನೀವು ಅಂಗಡಿಯಲ್ಲಿದ್ದಾಗ ಮಾತ್ರ ಇದನ್ನು ಬಳಸಿ.",
  "wp.branch.gpsWaiting": "ನಿಮ್ಮ ಸ್ಥಳವನ್ನು ಹುಡುಕಲಾಗುತ್ತಿದೆ…",
  "wp.branch.gpsAccuracy": "ಸುಮಾರು {m} ಮೀ. ನಿಖರತೆ",
  "wp.branch.gpsTooFar": "ಅಂಗಡಿಯ ಬಾಗಿಲಿನ ಹತ್ತಿರ ಹೋಗಿ ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ.",
  "wp.branch.gpsBlocked":
    "ನಿಮ್ಮ ಬ್ರೌಸರ್‌ನಲ್ಲಿ ಸ್ಥಳ ಬಳಕೆ ತಡೆಯಲಾಗಿದೆ. ಬದಲಿಗೆ ನಿಮ್ಮ ವಿಳಾಸ ಬಳಸಿ.",
  "wp.branch.gpsFailed":
    "ನಿಮ್ಮ ಸ್ಥಳ ಸಿಗಲಿಲ್ಲ. ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ, ಅಥವಾ ಬದಲಿಗೆ ನಿಮ್ಮ ವಿಳಾಸ ಬಳಸಿ.",
  "wp.branch.useAddress": "ಬದಲಿಗೆ ನನ್ನ ವಿಳಾಸ ಬಳಸಿ",
  "wp.branch.lookUp": "ಈ ವಿಳಾಸವನ್ನು ಹುಡುಕಿ",
  "wp.branch.lookingUp": "ವಿಳಾಸವನ್ನು ಹುಡುಕಲಾಗುತ್ತಿದೆ…",
  "wp.branch.lookupsLeft": "ಇಂದು ಇನ್ನೂ {count} ವಿಳಾಸ ಪರಿಶೀಲನೆಗಳು ಬಾಕಿ ಇವೆ",
  "wp.branch.confirmTitle": "ನಿಮ್ಮ ಅಂಗಡಿಯ ಸ್ಥಳವನ್ನು ದೃಢೀಕರಿಸಿ",
  "wp.branch.confirmBody":
    "{address} ಸಿಕ್ಕಿದೆ. ನೀವು ಅಂಗಡಿಯಲ್ಲಿ GPS ಮೂಲಕ ದೃಢೀಕರಿಸುವವರೆಗೆ ಗ್ರಾಹಕರಿಗೆ ಅದರ " +
    "ದೂರ ಅಂದಾಜು (~) ಆಗಿ ಕಾಣಿಸುತ್ತದೆ.",
  "wp.branch.tooRough":
    "ಪ್ರದೇಶ ಮಾತ್ರ ಸಿಕ್ಕಿತು, ನಿಮ್ಮ ಅಂಗಡಿ ಅಲ್ಲ. ಅಂಗಡಿಯಲ್ಲಿದ್ದಾಗ ನಿಮ್ಮ ಸ್ಥಳ ಬಳಸಿ.",
  "wp.branch.lookupLimit":
    "ಇಂದಿನ ವಿಳಾಸ ಪರಿಶೀಲನೆಗಳು ಮುಗಿದಿವೆ. ನಾಳೆ ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ, ಅಥವಾ ಅಂಗಡಿಯಲ್ಲಿ " +
    "ನಿಮ್ಮ ಸ್ಥಳ ಬಳಸಿ.",
  "wp.branch.lookupDown":
    "ಸದ್ಯ ವಿಳಾಸಗಳನ್ನು ಪರಿಶೀಲಿಸಲು ಆಗುತ್ತಿಲ್ಲ. ನೀವು ಅಂಗಡಿಯಲ್ಲಿದ್ದರೆ ನಿಮ್ಮ ಸ್ಥಳ ಬಳಸಿ.",
  "wp.branch.outsideRegion": "ಬೆಂಗಳೂರು ಸೇವಾ ಪ್ರದೇಶದ ಹೊರಗಿದೆ",
  "wp.branch.limitReached":
    "ಈ ವ್ಯಾಪಾರಕ್ಕೆ ಗರಿಷ್ಠ ಶಾಖೆಗಳಿವೆ. ಹೊಸದನ್ನು ಸೇರಿಸಲು ಒಂದನ್ನು ಆರ್ಕೈವ್ ಮಾಡಿ.",
  "wp.branch.needsLocation":
    "ಉಳಿಸುವ ಮೊದಲು ನಿಮ್ಮ ಸ್ಥಳ ಬಳಸಿ ಅಥವಾ ವಿಳಾಸವನ್ನು ಹುಡುಕಿ.",
  "wp.branch.saveLocation": "ಸ್ಥಳ ಉಳಿಸಿ",
  "wp.branch.locationWaiting":
    "ಈ ಸ್ಥಳವನ್ನು ನಮ್ಮ ತಂಡ ಪರಿಶೀಲಿಸಬೇಕಿದೆ. ಅಲ್ಲಿಯವರೆಗೆ ಗ್ರಾಹಕರಿಗೆ ಹಿಂದಿನ ಸ್ಥಳವೇ " +
    "ಕಾಣಿಸುತ್ತದೆ.",
  "wp.branch.locationWaitingNew":
    "ಈ ಸ್ಥಳವನ್ನು ನಮ್ಮ ತಂಡ ಪರಿಶೀಲಿಸಬೇಕಿದೆ. ನಂತರ ನೀವು ಶಾಖೆಯನ್ನು ಪ್ರಕಟಿಸಬಹುದು.",
  "wp.branch.pendingAddress": "ಪರಿಶೀಲನೆಗೆ ಕಾಯುತ್ತಿದೆ: {address}",
  "wp.branch.changedElsewhere":
    "ನೀವು ಈ ಭಾಗವನ್ನು ಬದಲಿಸುತ್ತಿದ್ದಾಗ ಬೇರೆಯವರು ಈ ಶಾಖೆಯನ್ನು ಬದಲಿಸಿದ್ದಾರೆ. ನೀವು " +
    "ಟೈಪ್ ಮಾಡಿದ್ದನ್ನು ಉಳಿಸಿ, ಅಥವಾ ಅವರದನ್ನು ನೋಡಲು ಮರುಲೋಡ್ ಮಾಡಿ.",
  "wp.branch.pageTitle": `{branch} – {business} – ${BRAND_NAME}`,
  "wp.branch.viewPublic": englishBranches["wp.branch.viewPublic"],
  "wp.error.pincode": "ಬೆಂಗಳೂರಿನ ಪಿನ್‌ಕೋಡ್ ನಮೂದಿಸಿ (560xxx ಅಥವಾ 562xxx).",
  "wp.error.nameLength": "2 ರಿಂದ {max} ಅಕ್ಷರಗಳನ್ನು ಬಳಸಿ.",
};
