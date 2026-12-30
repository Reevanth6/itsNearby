import {
  englishBranchHours,
  kannadaBranchHours,
  type BranchHoursCopyKey,
} from "@/lib/copy-branch-hours";
import {
  englishBranchSettings,
  kannadaBranchSettings,
  type BranchSettingsCopyKey,
} from "@/lib/copy-branch-settings";
import { englishBranches, kannadaBranches, type BranchesCopyKey } from "@/lib/copy-branches";
import { englishCatalog, kannadaCatalog, type CatalogCopyKey } from "@/lib/copy-catalog";
import { englishClaims, kannadaClaims, type ClaimsCopyKey } from "@/lib/copy-claims";
import {
  englishClosedKinds,
  kannadaClosedKinds,
  type ClosedKindsCopyKey,
} from "@/lib/copy-closed-kinds";
import { englishOffer, kannadaOffer, type OfferCopyKey } from "@/lib/copy-offer";
import { englishOfferEdit, kannadaOfferEdit, type OfferEditCopyKey } from "@/lib/copy-offer-edit";
import {
  englishOfferErrors,
  kannadaOfferErrors,
  type OfferErrorsCopyKey,
} from "@/lib/copy-offer-errors";
import {
  englishOwnerKinds,
  kannadaOwnerKinds,
  type OwnerKindsCopyKey,
} from "@/lib/copy-owner-kinds";
import { englishRental, kannadaRental, type RentalCopyKey } from "@/lib/copy-rental";
import { englishShopReports, kannadaShopReports, type ShopReportsCopyKey } from "@/lib/copy-report";
import { englishStandee, kannadaStandee, type StandeeCopyKey } from "@/lib/copy-standee";
import { englishStayForm, kannadaStayForm, type StayFormCopyKey } from "@/lib/copy-stay";
import {
  englishSuspension,
  kannadaSuspension,
  type SuspensionCopyKey,
} from "@/lib/copy-suspension";
import { format, type Locale } from "@/lib/i18n";
import { BRAND_NAME } from "./brand";

// The provider dashboard's copy (ST-053 slice b; design §12, §20 U3/U5/U6, §21.4), as
// `wp.<screen>.<element>`. Kannada strings are drafts under DEC-031 until a fluent reader
// confirms them (ST-106). Copy shared with the customer site (`profile.*`, `trust.*`,
// `nav.otherLanguage`, `err.*`) comes from `t()`.

export const englishProvider = {
  "wp.common.retry": "Try again",
  "wp.common.loadFailed": "We couldn't load this. Try again.",
  "wp.common.offline": "You're offline – changes can't be saved now.",
  "wp.common.noAccess": "We can't find this page, or you don't have access to it.",
  "wp.common.backToDashboard": "Back to your dashboard",
  "wp.common.signIn": "Sign in to manage your business",
  "wp.common.signedOut":
    "You were signed out. Copy anything you typed first – it isn't kept when you sign in again.",
  "wp.common.changedElsewhere": "This was changed by someone else – reload to see the latest.",
  "wp.common.reloadLatest": "Reload the latest (your unsaved changes will be lost)",
  "wp.common.save": "Save",
  "wp.common.saved": "Saved",
  "wp.common.tryAgainIn": "Too many changes. Try again in {time}.",
  "wp.common.tryLater": "Too many changes. Try again later.",
  "wp.common.contactSupport": "Contact support",
  "wp.shell.pageTitle": `{page} – {business} – ${BRAND_NAME}`,
  "wp.shell.pageTitleHome": `{page} – ${BRAND_NAME}`,
  "wp.shell.switchGo": "Open",
  "wp.overview.attention.recent": "Recently ended",
  "wp.profile.closeSheet.bodyNoBranches":
    "Your business will be marked “Permanently closed”. You can't undo this yourself – contact " +
    "support to reopen.",
  "wp.error.reopensOnPast": "Choose today or a later date.",
  "wp.shell.role": "Your role: {role}",
  "wp.shell.role.OWNER": "Owner",
  "wp.shell.role.BRANCH_MANAGER": "Branch manager",
  "wp.shell.role.CATALOG_EDITOR": "Catalog editor",
  "wp.shell.role.DRAFT_CREATOR": "Owner",
  "wp.shell.languageNotSaved":
    "Language changed on this device only – we couldn't save it to your account.",
  "wp.shell.chooseBusiness": "Choose a business",
  "wp.shell.skipToContent": "Skip to content",
  "wp.shell.menu": "Business menu",
  "wp.shell.overview": "Overview",
  "wp.overview.noBusiness": "Create or claim your business",
  "wp.overview.noBusinessBody": `You don't run a business on ${BRAND_NAME} yet.`,
  "wp.overview.noBusinessMore": "What a free listing gives you",
  "wp.overview.verification.title": "Verification",
  "wp.overview.verification.UNVERIFIED": "Not submitted for verification yet.",
  "wp.overview.verification.PENDING": "Being checked. This usually takes up to 3 working days.",
  "wp.overview.verification.REJECTED.short": "Not approved.",
  "wp.overview.verification.VERIFIED": "Verified – we've confirmed you run this business.",
  "wp.overview.verification.REVOKED": "Verification was withdrawn. Contact support.",
  "wp.overview.attention.title": "Needs your attention ({count})",
  "wp.overview.attention.none": "Nothing needs your attention.",
  "wp.overview.attention.verify": "Verify your business, so that customers can find it",
  "wp.overview.attention.appeal": "Your claim wasn't approved. See why, and how to appeal",
  "wp.overview.attention.notPublishable":
    "{branch}: not ready to publish – {count, plural, one {# item} other {# items}} missing",
  "wp.overview.attention.locationWaiting": "{branch}: waiting for our team to check the location",
  "wp.overview.attention.noHours": "{branch}: add opening hours",
  "wp.overview.attention.confirmLocation":
    "{branch}: confirm its location. Tap once when you're there, so distances are exact",
  "wp.overview.attention.statusExpired":
    "{branch}: Not recently confirmed (last: {status}, {time})",
  "wp.today.allOffers": "See all products and services",
  "wp.overview.free.title": "Your listing is free forever",
  "wp.overview.free.body":
    "Your listing, branches, hours, status and catalog don't need any payment.",
  "wp.status.AVAILABLE": "Available",
  "wp.status.BUSY": "Busy",
  "wp.status.UNAVAILABLE": "Unavailable",
  "wp.profile.title": "Business profile",
  "wp.profile.name": "Business name",
  "wp.profile.nameKn": "Name in Kannada",
  "wp.profile.description": "Description",
  "wp.profile.counter": "{count} of {max} characters",
  "wp.profile.website": "Website (starts with https://)",
  "wp.profile.categories": "Categories",
  "wp.profile.categoriesReadOnly": "To change your categories, contact support.",
  "wp.profile.readOnly": "Only the owner can change these details.",
  "wp.profile.draftNew": "Not published – customers will see this after your business is verified.",
  "wp.profile.renamePending":
    "Waiting for our team to check the new name: {name}. Customers see {current} until then.",
  "wp.profile.renameWithdraw": "Keep the current name",
  "wp.profile.renameNote":
    "A verified business's new name is checked by our team before customers see it.",
  "wp.profile.websitePending":
    "Waiting for our team to check your website: {website}. Customers don't see it until then.",
  "wp.profile.websitePendingNew":
    "Waiting for our team to check your website: {website}. Customers see {approved} until then.",
  "wp.profile.websiteWithdraw": "Take the link back",
  "wp.profile.claimDraft.title": "You wrote this while we checked your claim",
  "wp.profile.claimDraft.body": "Customers don't see it yet. Check it below and press Save.",
  "wp.profile.claimDraft.discard": "Use the listing's own words",
  "wp.profile.state.title": "Is your business open?",
  "wp.profile.state.ACTIVE": "Open for business",
  "wp.profile.state.reopensOn": "Reopens on (optional)",
  "wp.profile.state.notAccount": "These are separate from closing your account.",
  "wp.profile.state.permanentReadOnly": "Marked permanently closed. Contact support to reopen.",
  "wp.profile.state.reasonLegend": "Why? (required)",
  "wp.profile.state.save": "Save business status",
  "wp.profile.reason.RENOVATION": "Renovation or repairs",
  "wp.profile.reason.HOLIDAY": "Holiday",
  "wp.profile.reason.SEASONAL": "Closed for the season",
  "wp.profile.reason.PERSONAL": "Personal reasons",
  "wp.profile.reason.CLOSED_BY_OWNER": "I have closed the business",
  "wp.profile.reason.MOVED": "Moved to a new place",
  "wp.profile.reason.OTHER": "Other",
  "wp.profile.closeSheet.title": "Mark {business} as permanently closed?",
  "wp.profile.closeSheet.body":
    "Customers will see “Permanently closed” on {count, plural, one {your branch} other {all # " +
    "branches}}, and calls and directions will be turned off. You can't undo this yourself – " +
    "contact support to reopen.",
  "wp.profile.closeSheet.account": `This doesn't close your ${BRAND_NAME} account.`,
  "wp.profile.closeSheet.reason": "Reason (required)",
  "wp.profile.closeSheet.keep": "Keep it open",
  "wp.profile.closeSheet.confirm": "Mark as permanently closed",
  "wp.error.contactDetails":
    "Remove phone numbers, emails and chat links – add them as contacts instead.",
  "wp.error.tooLong": "Use at most {max} characters.",
  "wp.error.tooShort": "Use at least {min} characters.",
  "wp.error.websiteHttps": "Enter a web address that starts with https://",
  "wp.error.invalid": "Check this field.",
  "wp.error.hiddenText":
    "This has hidden characters, which often come with copied text. Please type it again.",
  "wp.error.summary":
    "Your changes weren't saved. Fix {count, plural, one {# field} other {# fields}}:",
} as const;

/** Slice b's keys, slice f's (copy-claims.ts), c's (copy-branches.ts, c2's), d's and e1's. */
export type ProviderCopyKey =
  | keyof typeof englishProvider
  | ClaimsCopyKey
  | ClosedKindsCopyKey
  | BranchesCopyKey
  | BranchSettingsCopyKey
  | BranchHoursCopyKey
  | CatalogCopyKey
  | OfferCopyKey
  | OfferEditCopyKey
  | OfferErrorsCopyKey
  | OwnerKindsCopyKey
  | RentalCopyKey
  | ShopReportsCopyKey
  | StayFormCopyKey
  | StandeeCopyKey
  | SuspensionCopyKey;

// Prettier counts Kannada's vowel signs as no width, so it joins lines that are over 100 characters
// (CS-31) back into one; this table is wrapped by hand.
// prettier-ignore
export const kannadaProvider: Record<keyof typeof englishProvider, string> = {
  "wp.common.retry": "ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ",
  "wp.common.loadFailed": "ಇದನ್ನು ತರಲಾಗಲಿಲ್ಲ. ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ.",
  "wp.common.offline": "ನೀವು ಆಫ್‌ಲೈನ್‌ನಲ್ಲಿದ್ದೀರಿ – ಈಗ ಬದಲಾವಣೆಗಳನ್ನು ಉಳಿಸಲು ಆಗುವುದಿಲ್ಲ.",
  "wp.common.noAccess": "ಈ ಪುಟ ಸಿಗುತ್ತಿಲ್ಲ, ಅಥವಾ ಇದನ್ನು ನೋಡಲು ನಿಮಗೆ ಅನುಮತಿ ಇಲ್ಲ.",
  "wp.common.backToDashboard": "ನಿಮ್ಮ ಡ್ಯಾಶ್‌ಬೋರ್ಡ್‌ಗೆ ಹಿಂತಿರುಗಿ",
  "wp.common.signIn": "ನಿಮ್ಮ ವ್ಯಾಪಾರವನ್ನು ನಿರ್ವಹಿಸಲು ಸೈನ್ ಇನ್ ಮಾಡಿ",
  "wp.common.signedOut":
    "ನೀವು ಸೈನ್ ಔಟ್ ಆಗಿದ್ದೀರಿ. ನೀವು ಟೈಪ್ ಮಾಡಿದ್ದನ್ನು ಮೊದಲು ನಕಲಿಸಿಕೊಳ್ಳಿ – ಮತ್ತೆ ಸೈನ್ ಇನ್ ಮಾಡಿದಾಗ " +
    "ಅದು ಉಳಿಯುವುದಿಲ್ಲ.",
  "wp.common.changedElsewhere":
    "ಇದನ್ನು ಬೇರೆಯವರು ಬದಲಾಯಿಸಿದ್ದಾರೆ – " +
    "ಇತ್ತೀಚಿನದನ್ನು ನೋಡಲು ಮರುಲೋಡ್ ಮಾಡಿ.",
  "wp.common.reloadLatest": "ಇತ್ತೀಚಿನದನ್ನು ಮರುಲೋಡ್ ಮಾಡಿ (ಉಳಿಸದ ಬದಲಾವಣೆಗಳು ಹೋಗುತ್ತವೆ)",
  "wp.common.save": "ಉಳಿಸಿ",
  "wp.common.saved": "ಉಳಿಸಲಾಗಿದೆ",
  "wp.common.tryAgainIn": "ತುಂಬಾ ಬದಲಾವಣೆಗಳು. {time} ನಂತರ ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ.",
  "wp.common.tryLater": "ತುಂಬಾ ಬದಲಾವಣೆಗಳು. ಸ್ವಲ್ಪ ಸಮಯದ ನಂತರ ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ.",
  "wp.common.contactSupport": "ಸಹಾಯ ತಂಡವನ್ನು ಸಂಪರ್ಕಿಸಿ",
  "wp.shell.pageTitle": `{page} – {business} – ${BRAND_NAME}`,
  "wp.shell.pageTitleHome": `{page} – ${BRAND_NAME}`,
  "wp.shell.switchGo": "ತೆರೆಯಿರಿ",
  "wp.overview.attention.recent": "ಇತ್ತೀಚೆಗೆ ಮುಗಿದವು",
  "wp.profile.closeSheet.bodyNoBranches":
    "ನಿಮ್ಮ ವ್ಯಾಪಾರವನ್ನು “ಶಾಶ್ವತವಾಗಿ ಮುಚ್ಚಲಾಗಿದೆ” ಎಂದು ಗುರುತಿಸಲಾಗುತ್ತದೆ. ಇದನ್ನು ನೀವೇ ರದ್ದುಮಾಡಲು " +
    "ಆಗುವುದಿಲ್ಲ – ಮತ್ತೆ ತೆರೆಯಲು ಸಹಾಯ ತಂಡವನ್ನು ಸಂಪರ್ಕಿಸಿ.",
  "wp.error.reopensOnPast": "ಇಂದಿನ ಅಥವಾ ನಂತರದ ದಿನಾಂಕ ಆರಿಸಿ.",
  "wp.shell.role": "ನಿಮ್ಮ ಪಾತ್ರ: {role}",
  "wp.shell.role.OWNER": "ಮಾಲೀಕರು",
  "wp.shell.role.BRANCH_MANAGER": "ಶಾಖಾ ವ್ಯವಸ್ಥಾಪಕರು",
  "wp.shell.role.CATALOG_EDITOR": "ಕ್ಯಾಟಲಾಗ್ ಸಂಪಾದಕರು",
  "wp.shell.role.DRAFT_CREATOR": "ಮಾಲೀಕರು",
  "wp.shell.languageNotSaved": "ಈ ಸಾಧನದಲ್ಲಿ ಮಾತ್ರ ಭಾಷೆ ಬದಲಾಗಿದೆ – ನಿಮ್ಮ ಖಾತೆಗೆ ಉಳಿಸಲು ಆಗಲಿಲ್ಲ.",
  "wp.shell.chooseBusiness": "ವ್ಯಾಪಾರವನ್ನು ಆರಿಸಿ",
  "wp.shell.skipToContent": "ಮುಖ್ಯ ವಿಷಯಕ್ಕೆ ಹೋಗಿ",
  "wp.shell.menu": "ವ್ಯಾಪಾರದ ಮೆನು",
  "wp.shell.overview": "ಸಾರಾಂಶ",
  "wp.overview.noBusiness": "ನಿಮ್ಮ ವ್ಯಾಪಾರವನ್ನು ಸೇರಿಸಿ ಅಥವಾ ಹಕ್ಕು ಸಾಧಿಸಿ",
  "wp.overview.noBusinessBody": `${BRAND_NAME} ನಲ್ಲಿ ನೀವು ಇನ್ನೂ ಯಾವುದೇ ವ್ಯಾಪಾರ ನಡೆಸುತ್ತಿಲ್ಲ.`,
  "wp.overview.noBusinessMore": "ಉಚಿತ ಪಟ್ಟಿಯಿಂದ ನಿಮಗೆ ಏನು ಸಿಗುತ್ತದೆ",
  "wp.overview.verification.title": "ಪರಿಶೀಲನೆ",
  "wp.overview.verification.UNVERIFIED": "ಇನ್ನೂ ಪರಿಶೀಲನೆಗೆ ಸಲ್ಲಿಸಿಲ್ಲ.",
  "wp.overview.verification.PENDING":
    "ಪರಿಶೀಲನೆ ನಡೆಯುತ್ತಿದೆ. ಸಾಮಾನ್ಯವಾಗಿ " +
    "3 ಕೆಲಸದ ದಿನಗಳವರೆಗೆ ಬೇಕಾಗುತ್ತದೆ.",
  "wp.overview.verification.REJECTED.short": "ಅನುಮೋದನೆ ಆಗಿಲ್ಲ.",
  "wp.overview.verification.VERIFIED": "ಪರಿಶೀಲಿಸಲಾಗಿದೆ – ಈ ವ್ಯಾಪಾರ ನಿಮ್ಮದೆಂದು ನಾವು ದೃಢಪಡಿಸಿದ್ದೇವೆ.",
  "wp.overview.verification.REVOKED": "ಪರಿಶೀಲನೆಯನ್ನು ಹಿಂಪಡೆಯಲಾಗಿದೆ. ಸಹಾಯ ತಂಡವನ್ನು ಸಂಪರ್ಕಿಸಿ.",
  "wp.overview.attention.title": "ನಿಮ್ಮ ಗಮನ ಬೇಕು ({count})",
  "wp.overview.attention.none": "ಗಮನ ಬೇಕಾದದ್ದು ಏನೂ ಇಲ್ಲ.",
  "wp.overview.attention.verify": "ಗ್ರಾಹಕರು ಹುಡುಕಲು ನಿಮ್ಮ ವ್ಯಾಪಾರವನ್ನು ಪರಿಶೀಲನೆಗೆ ಸಲ್ಲಿಸಿ",
  "wp.overview.attention.appeal":
    "ನಿಮ್ಮ ಕ್ಲೇಮ್ ಅನುಮೋದನೆ ಆಗಿಲ್ಲ. ಕಾರಣ ಮತ್ತು ಮೇಲ್ಮನವಿ ಮಾಡುವುದು ಹೇಗೆಂದು ನೋಡಿ",
  "wp.overview.attention.notPublishable":
    "{branch}: ಪ್ರಕಟಿಸಲು ಇನ್ನೂ ಸಿದ್ಧವಿಲ್ಲ " +
    "– {count} ವಿಷಯ ಬಾಕಿ",
  "wp.overview.attention.locationWaiting": "{branch}: ಸ್ಥಳವನ್ನು ನಮ್ಮ ತಂಡ ಪರಿಶೀಲಿಸಬೇಕಿದೆ",
  "wp.overview.attention.noHours": "{branch}: ತೆರೆಯುವ ಸಮಯ ಸೇರಿಸಿ",
  // English until Kannada work resumes (owner, 2026-12-13: Kannada is deferred).
  "wp.overview.attention.confirmLocation":
    englishProvider["wp.overview.attention.confirmLocation"],
  "wp.overview.attention.statusExpired":
    "{branch}: ಇತ್ತೀಚೆಗೆ ದೃಢೀಕರಿಸಿಲ್ಲ " + "(ಕೊನೆಯದು: {status}, {time})",
  "wp.today.allOffers": "ಎಲ್ಲಾ ಉತ್ಪನ್ನಗಳು ಮತ್ತು ಸೇವೆಗಳನ್ನು ನೋಡಿ",
  "wp.overview.free.title": "ನಿಮ್ಮ ಪಟ್ಟಿ ಎಂದೆಂದಿಗೂ ಉಚಿತ",
  "wp.overview.free.body":
    "ನಿಮ್ಮ ಪಟ್ಟಿ, ಶಾಖೆಗಳು, ಸಮಯ, ಸ್ಥಿತಿ " +
    "ಮತ್ತು ಕ್ಯಾಟಲಾಗ್‌ಗೆ ಯಾವುದೇ ಪಾವತಿ ಬೇಕಿಲ್ಲ.",
  "wp.status.AVAILABLE": "ಲಭ್ಯ",
  "wp.status.BUSY": "ಕಾರ್ಯನಿರತ",
  "wp.status.UNAVAILABLE": "ಲಭ್ಯವಿಲ್ಲ",
  "wp.profile.title": "ವ್ಯಾಪಾರದ ವಿವರ",
  "wp.profile.name": "ವ್ಯಾಪಾರದ ಹೆಸರು",
  "wp.profile.nameKn": "ಕನ್ನಡದಲ್ಲಿ ಹೆಸರು",
  "wp.profile.description": "ವಿವರಣೆ",
  "wp.profile.counter": "{max} ರಲ್ಲಿ {count} ಅಕ್ಷರಗಳು",
  "wp.profile.website": "ವೆಬ್‌ಸೈಟ್ (https:// ಇಂದ ಆರಂಭವಾಗಬೇಕು)",
  "wp.profile.categories": "ವರ್ಗಗಳು",
  "wp.profile.categoriesReadOnly": "ನಿಮ್ಮ ವರ್ಗಗಳನ್ನು ಬದಲಾಯಿಸಲು ಸಹಾಯ ತಂಡವನ್ನು ಸಂಪರ್ಕಿಸಿ.",
  "wp.profile.readOnly": "ಈ ವಿವರಗಳನ್ನು ಮಾಲೀಕರು ಮಾತ್ರ ಬದಲಾಯಿಸಬಹುದು.",
  "wp.profile.draftNew": "ಪ್ರಕಟಿಸಿಲ್ಲ – ನಿಮ್ಮ ವ್ಯಾಪಾರ ಪರಿಶೀಲನೆಯಾದ ನಂತರ ಗ್ರಾಹಕರಿಗೆ ಕಾಣಿಸುತ್ತದೆ.",
  "wp.profile.renamePending":
    "ಹೊಸ ಹೆಸರು {name} ಅನ್ನು ನಮ್ಮ ತಂಡ ಪರಿಶೀಲಿಸಬೇಕಿದೆ. ಅಲ್ಲಿಯವರೆಗೆ ಗ್ರಾಹಕರಿಗೆ {current} ಕಾಣಿಸುತ್ತದೆ.",
  "wp.profile.renameWithdraw": "ಈಗಿನ ಹೆಸರನ್ನೇ ಇಡಿ",
  "wp.profile.renameNote":
    "ಪರಿಶೀಲಿಸಿದ ವ್ಯಾಪಾರದ ಹೊಸ ಹೆಸರನ್ನು ಗ್ರಾಹಕರು " + "ನೋಡುವ ಮೊದಲು ನಮ್ಮ ತಂಡ ಪರಿಶೀಲಿಸುತ್ತದೆ.",
  // English until Kannada work resumes (owner, 2026-12-13: Kannada is deferred).
  "wp.profile.websitePending": englishProvider["wp.profile.websitePending"],
  "wp.profile.websitePendingNew": englishProvider["wp.profile.websitePendingNew"],
  "wp.profile.websiteWithdraw": englishProvider["wp.profile.websiteWithdraw"],
  "wp.profile.claimDraft.title": englishProvider["wp.profile.claimDraft.title"],
  "wp.profile.claimDraft.body": englishProvider["wp.profile.claimDraft.body"],
  "wp.profile.claimDraft.discard": englishProvider["wp.profile.claimDraft.discard"],
  "wp.profile.state.title": "ನಿಮ್ಮ ವ್ಯಾಪಾರ ತೆರೆದಿದೆಯೇ?",
  "wp.profile.state.ACTIVE": "ವ್ಯಾಪಾರ ನಡೆಯುತ್ತಿದೆ",
  "wp.profile.state.reopensOn": "ಮತ್ತೆ ತೆರೆಯುವ ದಿನಾಂಕ (ಐಚ್ಛಿಕ)",
  "wp.profile.state.notAccount": "ಇವು ನಿಮ್ಮ ಖಾತೆಯನ್ನು ಮುಚ್ಚುವುದಕ್ಕಿಂತ ಬೇರೆ.",
  "wp.profile.state.permanentReadOnly":
    "ಶಾಶ್ವತವಾಗಿ ಮುಚ್ಚಲಾಗಿದೆ ಎಂದು ಗುರುತಿಸಲಾಗಿದೆ. ಮತ್ತೆ ತೆರೆಯಲು ಸಹಾಯ ತಂಡವನ್ನು ಸಂಪರ್ಕಿಸಿ.",
  "wp.profile.state.reasonLegend": "ಯಾಕೆ? (ಕಡ್ಡಾಯ)",
  "wp.profile.state.save": "ವ್ಯಾಪಾರದ ಸ್ಥಿತಿ ಉಳಿಸಿ",
  "wp.profile.reason.RENOVATION": "ನವೀಕರಣ ಅಥವಾ ದುರಸ್ತಿ",
  "wp.profile.reason.HOLIDAY": "ರಜೆ",
  "wp.profile.reason.SEASONAL": "ಈ ಋತುವಿನಲ್ಲಿ ಮುಚ್ಚಿದೆ",
  "wp.profile.reason.PERSONAL": "ವೈಯಕ್ತಿಕ ಕಾರಣಗಳು",
  "wp.profile.reason.CLOSED_BY_OWNER": "ನಾನು ವ್ಯಾಪಾರವನ್ನು ಮುಚ್ಚಿದ್ದೇನೆ",
  "wp.profile.reason.MOVED": "ಹೊಸ ಸ್ಥಳಕ್ಕೆ ಸ್ಥಳಾಂತರಗೊಂಡಿದೆ",
  "wp.profile.reason.OTHER": "ಬೇರೆ",
  "wp.profile.closeSheet.title": "{business} ಅನ್ನು ಶಾಶ್ವತವಾಗಿ ಮುಚ್ಚಲಾಗಿದೆ ಎಂದು ಗುರುತಿಸಬೇಕೇ?",
  "wp.profile.closeSheet.body":
    "ಗ್ರಾಹಕರಿಗೆ {count, plural, one {ನಿಮ್ಮ ಶಾಖೆಯಲ್ಲಿ} other {ನಿಮ್ಮ ಎಲ್ಲ # ಶಾಖೆಗಳಲ್ಲಿ}} " +
    "“ಶಾಶ್ವತವಾಗಿ ಮುಚ್ಚಲಾಗಿದೆ” ಎಂದು ಕಾಣಿಸುತ್ತದೆ, ಕರೆ ಮತ್ತು ದಾರಿ ಬಂದ್ ಆಗುತ್ತವೆ. ಇದನ್ನು ನೀವೇ " +
    "ರದ್ದುಮಾಡಲು ಆಗುವುದಿಲ್ಲ – ಮತ್ತೆ ತೆರೆಯಲು ಸಹಾಯ ತಂಡವನ್ನು ಸಂಪರ್ಕಿಸಿ.",
  "wp.profile.closeSheet.account": `ಇದರಿಂದ ನಿಮ್ಮ ${BRAND_NAME} ಖಾತೆ ಮುಚ್ಚುವುದಿಲ್ಲ.`,
  "wp.profile.closeSheet.reason": "ಕಾರಣ (ಕಡ್ಡಾಯ)",
  "wp.profile.closeSheet.keep": "ತೆರೆದೇ ಇರಲಿ",
  "wp.profile.closeSheet.confirm": "ಶಾಶ್ವತವಾಗಿ ಮುಚ್ಚಲಾಗಿದೆ ಎಂದು ಗುರುತಿಸಿ",
  "wp.error.contactDetails":
    "ಫೋನ್ ಸಂಖ್ಯೆ, ಇಮೇಲ್ ಮತ್ತು ಚಾಟ್ " +
    "ಲಿಂಕ್‌ಗಳನ್ನು ತೆಗೆಯಿರಿ – ಅವನ್ನು ಸಂಪರ್ಕಗಳಾಗಿ ಸೇರಿಸಿ.",
  "wp.error.tooLong": "ಗರಿಷ್ಠ {max} ಅಕ್ಷರಗಳನ್ನು ಬಳಸಿ.",
  "wp.error.tooShort": "ಕನಿಷ್ಠ {min} ಅಕ್ಷರಗಳನ್ನು ಬಳಸಿ.",
  "wp.error.websiteHttps": "https:// ಇಂದ ಆರಂಭವಾಗುವ ವೆಬ್ ವಿಳಾಸ ನಮೂದಿಸಿ",
  "wp.error.invalid": "ಈ ಮಾಹಿತಿಯನ್ನು ಪರಿಶೀಲಿಸಿ.",
  "wp.error.hiddenText":
    "ಇದರಲ್ಲಿ ಕಾಣದ ಅಕ್ಷರಗಳಿವೆ; ನಕಲಿಸಿದ ಪಠ್ಯದಲ್ಲಿ ಹೀಗಾಗುತ್ತದೆ. " + "ದಯವಿಟ್ಟು ಮತ್ತೆ ಟೈಪ್ ಮಾಡಿ.",
  "wp.error.summary": "ಬದಲಾವಣೆಗಳನ್ನು ಉಳಿಸಲಾಗಿಲ್ಲ. {count} ವಿವರಗಳನ್ನು ಸರಿಪಡಿಸಿ:",
};

const dictionaries: Record<Locale, Record<ProviderCopyKey, string>> = {
  en: {
    ...englishProvider,
    ...englishClaims,
    ...englishClosedKinds,
    ...englishBranches,
    ...englishBranchSettings,
    ...englishBranchHours,
    ...englishCatalog,
    ...englishOffer,
    ...englishOfferEdit,
    ...englishOfferErrors,
    ...englishOwnerKinds,
    ...englishRental,
    ...englishShopReports,
    ...englishStayForm,
    ...englishStandee,
    ...englishSuspension,
  },
  kn: {
    ...kannadaProvider,
    ...kannadaClaims,
    ...kannadaClosedKinds,
    ...kannadaBranches,
    ...kannadaBranchSettings,
    ...kannadaBranchHours,
    ...kannadaCatalog,
    ...kannadaOffer,
    ...kannadaOfferEdit,
    ...kannadaOfferErrors,
    ...kannadaOwnerKinds,
    ...kannadaRental,
    ...kannadaShopReports,
    ...kannadaStayForm,
    ...kannadaStandee,
    ...kannadaSuspension,
  },
};

/** Whether a key built from an API value (a status, a role) is one this copy holds. */
export function isProviderCopyKey(key: string): key is ProviderCopyKey {
  return Object.hasOwn(dictionaries.en, key);
}

/** `{name, plural, one {…} other {…}}`, with `#` for the number (ICU's two English forms). */
const PLURAL = /\{(\w+), plural, one \{([^{}]*)\} other \{([^{}]*)\}\}/g;

/**
 * Provider copy with its plurals chosen and its {placeholders} filled, e.g.
 * tp("en", "wp.error.summary", { count: 2 }). A plural whose number is missing stays as written.
 */
export function tp(
  locale: Locale,
  key: ProviderCopyKey,
  values: Record<string, string | number> = {},
): string {
  const chosen = dictionaries[locale][key].replace(
    PLURAL,
    (written, name: string, one: string, other: string) => {
      const count = values[name];
      if (typeof count !== "number") return written;
      return (count === 1 ? one : other).replaceAll("#", String(count));
    },
  );
  return format(chosen, values);
}
