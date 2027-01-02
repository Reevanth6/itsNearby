// Copy for the branch profile, its actions and the category pages (ST-042, UX review in the
// design's §13). Kept apart from i18n.ts for its size; i18n.ts spreads both into its dictionaries,
// so a missing Kannada key still fails the type check (NFR-11.4). The Kannada strings are drafts
// until the native-speaker review (ST-106).
import { BRAND_NAME } from "./brand";

export const englishProfile = {
  "common.action.call": "Call",
  "common.action.whatsapp": "WhatsApp",
  "common.action.directions": "Directions",
  "common.action.website": "Website",
  "profile.signInToCall": "Sign in to call",
  "profile.noPhone": "This business hasn't shared a phone number",
  "profile.noWebsite": "This business has no website here any more",
  "profile.serves": "Serves: {localities}",
  "profile.alsoServes": "Also serves: {localities}",
  "profile.approxRadius": "Up to about {km} km away",
  "profile.permanentlyClosed": "Permanently closed",
  "profile.permanentlyClosedBody":
    "This business has closed, so calls and directions are turned off.",
  "profile.temporarilyClosed": "Temporarily closed",
  "profile.unmanagedNotice":
    `This business isn't currently managed on ${BRAND_NAME}. ` + "Details may be out of date.",
  "profile.claim": "Is this your business? Claim it",
  "profile.notAvailableTitle": "This listing is no longer available",
  "profile.backToSearch": "Back to search",
  "profile.unavailable": "We couldn't load this business. Try again shortly.",
  "profile.metaTitle": `{name} – {category}, Bengaluru | ${BRAND_NAME}`,
  "profile.metaDescription": `Call or get directions to {name} in Bengaluru on ${BRAND_NAME}.`,
  "hours.allDay": "Open 24 hours",
  "hours.emergencyOnly": "Emergencies only",
  "hours.title": "Opening hours",
  "hours.today": "Today: {hours}",
  "hours.todayMark": "today",
  "hours.showWeek": "Show all days",
  "hours.hideWeek": "Show less",
  "hours.special": "Holidays and special hours",
  "hours.openNow": "Open now",
  "hours.closedNow": "Closed now",
  "hours.closesAt": "Closes {time}",
  "hours.opensAt": "Opens {day} {time}",
  "hours.opensToday": "Opens {time}",
  "hours.closedDay": "Closed",
  "hours.notProvided": "Hours not provided",
  "hours.service": "Service hours",
  "hours.emergency": "Emergency service",
  "hours.everyDay": "Every day",
  "live.AVAILABLE": "Available now",
  "live.BUSY": "Busy right now",
  "live.UNAVAILABLE": "Not available right now",
  "live.updated": "Updated {time}",
  "category.cityTitle": "{category} in Bengaluru",
  "category.localityTitle": "{category} near {locality}, Bengaluru",
  "category.summaryOne": "1 place · updated {when}",
  "category.summaryOther": "{count} places · updated {when}",
  "category.empty": "No places listed here yet",
  "category.searchCity": "Search all of Bengaluru",
  "category.byArea": "{category} by area",
  "category.countOne": "1 place",
  "category.countOther": "{count} places",
  "category.metaDescription": `{title}: places, opening hours and prices on ${BRAND_NAME}.`,
  "category.unavailable": "We couldn't load this page. Try again shortly.",
  "category.countMore": "{count}+ places",
  "category.summaryMore": "{count}+ places · updated {when}",
  "category.pagedTitle": "{title}, page {page}",
  "category.pages": "Pages",
  "category.page": "Page {page}",
  "category.previous": "Previous",
  "category.next": "Next",
  "category.goodToKnow": "Good to know",
  "category.verifiedQuestion": "What does “Verified business” mean?",
  "category.verifiedAnswer":
    "We checked papers that show who runs the business. We don't check its trade licences or the " +
    "quality of its work.",
  "category.paidQuestion": "Are these results paid for?",
  "category.paidAnswer":
    "No. The order comes from how well a business matches, how near it is, how fresh its details " +
    "are, whether we checked who runs it and how complete its listing is. Payment never changes " +
    "that order. Advertisements, when we add them, will be marked “Ad” and shown apart from " +
    "these results.",
  "category.chargeQuestion": `Does ${BRAND_NAME} charge me?`,
  "category.chargeAnswer":
    "No. You call or visit the business and deal with it directly. " +
    `${BRAND_NAME} takes no payment and no booking.`,
  "category.pricesQuestion": "Are these prices final?",
  "category.pricesAnswer":
    "The business sets its own prices, and we show when it last confirmed them. " +
    "Call before you go.",
  "a11y.phone": "Phone {digits}",
  "a11y.signInFirst": "sign in first",
  "a11y.contactBar": "Contact {name}",
} as const;

export type ProfileCopyKey = keyof typeof englishProfile;

export const kannadaProfile: Record<ProfileCopyKey, string> = {
  "common.action.call": "ಕರೆ ಮಾಡಿ",
  "common.action.whatsapp": "ವಾಟ್ಸ್‌ಆ್ಯಪ್",
  "common.action.directions": "ದಾರಿ",
  "profile.signInToCall": "ಕರೆ ಮಾಡಲು ಸೈನ್ ಇನ್ ಮಾಡಿ",
  "profile.noPhone": "ಈ ವ್ಯಾಪಾರ ಫೋನ್ ಸಂಖ್ಯೆಯನ್ನು ಹಂಚಿಕೊಂಡಿಲ್ಲ",
  "profile.serves": "ಸೇವೆ ನೀಡುವ ಪ್ರದೇಶಗಳು: {localities}",
  "profile.alsoServes": "ಈ ಪ್ರದೇಶಗಳಿಗೂ ಸೇವೆ: {localities}",
  "profile.approxRadius": "ಸುಮಾರು {km} ಕಿ.ಮೀ. ವರೆಗೆ",
  "profile.permanentlyClosed": "ಶಾಶ್ವತವಾಗಿ ಮುಚ್ಚಲಾಗಿದೆ",
  "profile.permanentlyClosedBody": "ಈ ವ್ಯಾಪಾರ ಮುಚ್ಚಿರುವುದರಿಂದ ಕರೆ ಮತ್ತು ದಾರಿ ಲಭ್ಯವಿಲ್ಲ.",
  "profile.temporarilyClosed": "ತಾತ್ಕಾಲಿಕವಾಗಿ ಮುಚ್ಚಲಾಗಿದೆ",
  "profile.unmanagedNotice":
    `ಈ ವ್ಯಾಪಾರವನ್ನು ಸದ್ಯ ${BRAND_NAME} ನಲ್ಲಿ ನಿರ್ವಹಿಸಲಾಗುತ್ತಿಲ್ಲ. ` + "ವಿವರಗಳು ಹಳೆಯದಾಗಿರಬಹುದು.",
  "profile.claim": "ಇದು ನಿಮ್ಮ ವ್ಯಾಪಾರವೇ? ಹಕ್ಕು ಸಾಧಿಸಿ",
  "profile.notAvailableTitle": "ಈ ಪಟ್ಟಿ ಈಗ ಲಭ್ಯವಿಲ್ಲ",
  "profile.backToSearch": "ಹುಡುಕಾಟಕ್ಕೆ ಹಿಂತಿರುಗಿ",
  "profile.unavailable": "ಈ ವ್ಯಾಪಾರದ ವಿವರ ತರಲಾಗಲಿಲ್ಲ. ಸ್ವಲ್ಪ ಸಮಯದ ನಂತರ ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ.",
  "profile.metaTitle": `{name} – {category}, ಬೆಂಗಳೂರು | ${BRAND_NAME}`,
  "profile.metaDescription": `${BRAND_NAME} ನಲ್ಲಿ ಬೆಂಗಳೂರಿನ {name} ಗೆ ಕರೆ ಮಾಡಿ ಅಥವಾ ದಾರಿ ಪಡೆಯಿರಿ.`,
  "hours.allDay": "24 ಗಂಟೆ ತೆರೆದಿರುತ್ತದೆ",
  "hours.emergencyOnly": "ತುರ್ತು ಸೇವೆ ಮಾತ್ರ",
  "hours.title": "ತೆರೆಯುವ ಸಮಯ",
  "hours.today": "ಇಂದು: {hours}",
  "hours.todayMark": "ಇಂದು",
  "hours.showWeek": "ಎಲ್ಲಾ ದಿನಗಳನ್ನು ತೋರಿಸಿ",
  "hours.hideWeek": "ಕಡಿಮೆ ತೋರಿಸಿ",
  "hours.special": "ರಜೆ ಮತ್ತು ವಿಶೇಷ ಸಮಯ",
  "hours.openNow": "ಈಗ ತೆರೆದಿದೆ",
  "hours.closedNow": "ಈಗ ಮುಚ್ಚಿದೆ",
  "hours.closesAt": "ಮುಚ್ಚುವ ಸಮಯ: {time}",
  "hours.opensAt": "ತೆರೆಯುವುದು: {day} {time}",
  "hours.opensToday": "ತೆರೆಯುವುದು: {time}",
  "hours.closedDay": "ಮುಚ್ಚಿರುತ್ತದೆ",
  "hours.notProvided": "ಸಮಯ ನೀಡಿಲ್ಲ",
  "hours.service": englishProfile["hours.service"],
  "hours.emergency": englishProfile["hours.emergency"],
  "hours.everyDay": englishProfile["hours.everyDay"],
  "live.AVAILABLE": "ಈಗ ಲಭ್ಯ",
  "live.BUSY": "ಈಗ ಕಾರ್ಯನಿರತ",
  "live.UNAVAILABLE": "ಈಗ ಲಭ್ಯವಿಲ್ಲ",
  "live.updated": "{time} ನವೀಕರಿಸಲಾಗಿದೆ",
  "category.cityTitle": "ಬೆಂಗಳೂರಿನಲ್ಲಿ {category}",
  "category.localityTitle": "ಬೆಂಗಳೂರಿನ {locality} ಬಳಿ {category}",
  "category.summaryOne": "1 ಸ್ಥಳ · {when} ನವೀಕರಿಸಲಾಗಿದೆ",
  "category.summaryOther": "{count} ಸ್ಥಳಗಳು · {when} ನವೀಕರಿಸಲಾಗಿದೆ",
  "category.empty": "ಇಲ್ಲಿ ಇನ್ನೂ ಯಾವುದೇ ಸ್ಥಳ ಪಟ್ಟಿಯಾಗಿಲ್ಲ",
  "category.searchCity": "ಇಡೀ ಬೆಂಗಳೂರಿನಲ್ಲಿ ಹುಡುಕಿ",
  "category.byArea": "ಪ್ರದೇಶವಾರು {category}",
  "category.countOne": "1 ಸ್ಥಳ",
  "category.countOther": "{count} ಸ್ಥಳಗಳು",
  "category.metaDescription": `{title}: ಸ್ಥಳಗಳು, ತೆರೆಯುವ ಸಮಯ ಮತ್ತು ಬೆಲೆಗಳು ${BRAND_NAME} ನಲ್ಲಿ.`,
  "category.unavailable": "ಈ ಪುಟವನ್ನು ತರಲಾಗಲಿಲ್ಲ. ಸ್ವಲ್ಪ ಸಮಯದ ನಂತರ ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ.",
  // English until Kannada work resumes (owner, 2026-12-13: Kannada is deferred).
  "common.action.website": englishProfile["common.action.website"],
  "profile.noWebsite": englishProfile["profile.noWebsite"],
  "category.countMore": "{count}+ places",
  "category.summaryMore": "{count}+ places · updated {when}",
  "category.pagedTitle": "{title}, page {page}",
  "category.pages": "Pages",
  "category.page": "Page {page}",
  "category.previous": "Previous",
  "category.next": "Next",
  "category.goodToKnow": "Good to know",
  "category.verifiedQuestion": "What does “Verified business” mean?",
  "category.verifiedAnswer":
    "We checked papers that show who runs the business. We don't check its trade licences or the " +
    "quality of its work.",
  "category.paidQuestion": "Are these results paid for?",
  "category.paidAnswer":
    "No. The order comes from how well a business matches, how near it is, how fresh its details " +
    "are, whether we checked who runs it and how complete its listing is. Payment never changes " +
    "that order. Advertisements, when we add them, will be marked “Ad” and shown apart from " +
    "these results.",
  "category.chargeQuestion": `Does ${BRAND_NAME} charge me?`,
  "category.chargeAnswer":
    "No. You call or visit the business and deal with it directly. " +
    `${BRAND_NAME} takes no payment and no booking.`,
  "category.pricesQuestion": "Are these prices final?",
  "category.pricesAnswer":
    "The business sets its own prices, and we show when it last confirmed them. " +
    "Call before you go.",
  "a11y.phone": "ಫೋನ್ {digits}",
  "a11y.signInFirst": "ಮೊದಲು ಸೈನ್ ಇನ್ ಮಾಡಿ",
  "a11y.contactBar": "{name} ಸಂಪರ್ಕಿಸಿ",
};
