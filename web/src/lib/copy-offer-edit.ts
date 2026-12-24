// Editing an offer (ST-053 slice e3a; SCR-WP-10's edit half; design §43.10, §43.11), as
// `wp.offer.edit.*` and the few list and form keys the edit adds. The words are the UX review's
// (§43.10); the Kannada are drafts under DEC-031 until a fluent reader confirms them (ST-106).

import { BRAND_NAME } from "./brand";

export const englishOfferEdit = {
  "wp.offer.edit.title": "Edit {title}",
  "wp.offer.edit.pageTitle": `Edit a product or service – {branch} – {business} – ${BRAND_NAME}`,
  "wp.offer.edit.notFound": "This product or service wasn't found. It may have been deleted.",
  "wp.offer.edit.readFailed": "We couldn't load this product or service. Try again.",
  "wp.offer.kind.is": "Kind: {kind}",
  "wp.offer.edit.fixedHint":
    "The category and kind can't be changed. To list it in another category, add it there as new.",
  "wp.offer.edit.readOnly.category":
    "Its category no longer takes products or services, so it can't be changed. You can still " +
    "pause or delete it from the list.",
  "wp.offer.edit.readOnly.noRights":
    "You can see this, but your role doesn't let you change it. The business owner can give you " +
    "permission to manage products and services.",
  "wp.offer.edit.lockedNow": "Nothing was saved.",
  "wp.offer.edit.suspendedNow":
    "Our team suspended this while you were editing. Nothing was saved, and it can't be changed " +
    "here.",
  "wp.offer.edit.save": "Save changes",
  "wp.offer.edit.hint.PUBLISHED": "Customers see your changes shortly after you save.",
  "wp.offer.edit.hint.DRAFT": "It stays a draft: customers don't see it until it's published.",
  "wp.offer.edit.hint.PAUSED":
    "It stays paused: customers don't see it until it's published again.",
  "wp.offer.edit.hint.EXPIRED": "It has ended: customers don't see it until it's published again.",
  "wp.offer.edit.confirmsOnlyChanged":
    "Saving confirms only what you changed. To confirm something you didn't change, use “Still " +
    "correct” beside it.",
  "wp.offer.edit.confirms.price": "Saving confirms the new price as correct today.",
  "wp.offer.edit.confirms.stock": "Saving confirms the new stock as correct today.",
  "wp.offer.edit.confirms.details": "Saving confirms the service details as correct today.",
  "wp.offer.edit.stock.hint": "Needed to publish.",
  "wp.catalog.stockStillCorrect": "Stock still correct",
  "wp.offer.edit.serviceDetails.together":
    "The description, details and class batches are confirmed together: changing any of them " +
    "confirms all of them as correct today.",
  "wp.offer.edit.names.legend": "Name",
  "wp.offer.edit.description.legend": "Description",
  "wp.offer.edit.identityHint":
    "The brand, model and these details decide which product it is. Changing any of them lists " +
    "it as a different product.",
  "wp.offer.edit.identityHintService":
    "The brand, model and these details decide which service it is. Changing any of them lists " +
    "it as a different service.",
  "wp.offer.edit.identityChanged":
    "You changed what makes it this product. Saving lists it as a different product.",
  "wp.offer.edit.identityChangedService":
    "You changed what makes it this service. Saving lists it as a different service.",
  "wp.offer.err.conflict.catalogItemIdEdit":
    "Another product or service at this branch already has this brand, model and details. Change " +
    "one of them, or edit that one from your list.",
  "wp.catalog.changePrice": "Change price",
  "wp.catalog.renew": "Renew",
  "wp.offer.edit.renew.title": "To show it to customers again:",
  "wp.offer.edit.renew.step1": "Choose a new end date, or leave it empty for no end date.",
  "wp.offer.edit.renew.step2": "Confirm the price is still correct, or change it.",
  "wp.offer.edit.renew.step3": "Once steps 1 and 2 are done, press “Save and publish”.",
  "wp.offer.edit.renew.step3Draft":
    "Save your changes. It can be published once your business's ownership is verified.",
  "wp.offer.edit.renew.done": "(done)",
  "wp.offer.edit.renew.toDate": "Go to the end date",
  "wp.offer.edit.renew.toPrice": "Go to the price",
  "wp.offer.edit.validUntil.ended": "Ended on {date}.",
  "wp.offer.edit.notSaid": "Not given",
  "wp.offer.edit.valueWithUnit": "{value} {unit}",
  "wp.offer.edit.cleared": "Its category no longer takes these, so saving clears them: {fields}.",
  "wp.offer.edit.attrsDropped":
    "This category no longer asks for {count, plural, one {1 detail} other {# details}} saved " +
    "here. {count, plural, one {It isn't shown, and saving removes it.} other {They aren't " +
    "shown, and saving removes them.}}",
  "wp.offer.edit.nothingChanged": "Nothing has changed, so there's nothing to save.",
  "wp.offer.edit.conflict.title": "This was changed elsewhere while you had it open.",
  "wp.offer.edit.conflict.titleLost":
    "We couldn't tell whether your changes were saved, so we loaded the latest version.",
  "wp.offer.edit.conflict.kept":
    "{group}: changed elsewhere. Your version is kept – check it, then save.",
  "wp.offer.edit.conflict.updated": "{group}: updated to what's saved now.",
  "wp.offer.edit.conflict.landed": "{group}: your change is already saved.",
  "wp.offer.edit.conflict.footer":
    "Nothing else has been saved yet. Press “Save changes” when you're ready.",
  "wp.offer.edit.flag": "Changed elsewhere since you opened it – check it before saving.",
  "wp.offer.edit.flag.savedNow": "Saved now: {value}",
  "wp.offer.edit.flag.useSaved": "Use the saved version",
  "wp.offer.edit.flag.usedSaved": "{group} now shows what's saved.",
  "wp.offer.edit.reread.title": "We couldn't load the latest version.",
  "wp.offer.edit.reread.body412":
    "Your changes are still here, and nothing has been saved. Try again to load the latest " +
    "version.",
  "wp.offer.edit.reread.bodyLost":
    "Your changes are still here. They may already be saved: Try again loads the latest version " +
    "to check.",
  "wp.offer.edit.savedNotPublished": "Your changes were saved, but it can't be published yet:",
  "wp.offer.edit.savedNotPublishedYet":
    "Your changes were saved, but it isn't published yet. Press “Save and publish” to publish it.",
  "wp.offer.edit.saved.PUBLISHED": "Saved your changes to {title}. Customers see them shortly.",
  "wp.offer.edit.saved.DRAFT":
    "Saved your changes to {title}. It's still a draft – customers don't see it.",
  "wp.offer.edit.saved.PAUSED":
    "Saved your changes to {title}. It's still paused – customers don't see it.",
  "wp.offer.edit.saved.EXPIRED":
    "Saved your changes to {title}. It has ended, so customers still don't see it – publish " +
    "it to show it again.",
  "wp.offer.edit.saved.other": "Saved your changes to {title}.",
  "wp.offer.edit.saved.published": "Saved your changes to {title}, and it's published.",
  "wp.offer.edit.saved.confirmed": "Confirmed as correct today: {parts}.",
  "wp.offer.edit.part.price": "price",
  "wp.offer.edit.part.stock": "stock",
  "wp.offer.edit.part.details": "service details",
  "wp.offer.edit.leave.body": "Your changes here will be lost.",
} as const;

export type OfferEditCopyKey = keyof typeof englishOfferEdit;

// Prettier counts Kannada's vowel signs as no width, so it joins lines that are over 100 characters
// (CS-31) back into one; this table is wrapped by hand.
// prettier-ignore
export const kannadaOfferEdit: Record<OfferEditCopyKey, string> = {
  "wp.offer.edit.title": "{title} ತಿದ್ದಿ",
  "wp.offer.edit.pageTitle":
    `ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆಯನ್ನು ತಿದ್ದಿ – {branch} – {business} – ${BRAND_NAME}`,
  "wp.offer.edit.notFound": "ಈ ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆ ಸಿಗಲಿಲ್ಲ. ಅದನ್ನು ಅಳಿಸಿರಬಹುದು.",
  "wp.offer.edit.readFailed": "ಈ ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆಯನ್ನು ತರಲಾಗಲಿಲ್ಲ. ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ.",
  "wp.offer.kind.is": "ಬಗೆ: {kind}",
  "wp.offer.edit.fixedHint":
    "ವರ್ಗ ಮತ್ತು ಬಗೆಯನ್ನು ಬದಲಿಸಲು ಆಗುವುದಿಲ್ಲ. ಬೇರೆ ವರ್ಗದಲ್ಲಿ ಪಟ್ಟಿ ಮಾಡಲು, " +
    "ಅಲ್ಲಿ ಇದನ್ನು ಹೊಸದಾಗಿ ಸೇರಿಸಿ.",
  "wp.offer.edit.readOnly.category":
    "ಇದರ ವರ್ಗ ಇನ್ನು ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆಗಳನ್ನು ತೆಗೆದುಕೊಳ್ಳುವುದಿಲ್ಲ, ಹಾಗಾಗಿ ಇದನ್ನು " +
    "ಬದಲಿಸಲು ಆಗುವುದಿಲ್ಲ. ಪಟ್ಟಿಯಿಂದ ಇದನ್ನು ನಿಲ್ಲಿಸಬಹುದು ಅಥವಾ ಅಳಿಸಬಹುದು.",
  "wp.offer.edit.readOnly.noRights":
    "ನೀವು ಇದನ್ನು ನೋಡಬಹುದು, ಆದರೆ ನಿಮ್ಮ ಪಾತ್ರದಲ್ಲಿ ಇದನ್ನು ಬದಲಿಸಲು ಆಗುವುದಿಲ್ಲ. " +
    "ಉತ್ಪನ್ನ ಮತ್ತು ಸೇವೆಗಳನ್ನು ನಿರ್ವಹಿಸುವ ಅನುಮತಿಯನ್ನು ವ್ಯಾಪಾರದ ಮಾಲೀಕರು ನೀಡಬಹುದು.",
  "wp.offer.edit.lockedNow": "ಏನನ್ನೂ ಉಳಿಸಿಲ್ಲ.",
  "wp.offer.edit.suspendedNow":
    "ನೀವು ತಿದ್ದುತ್ತಿದ್ದಾಗ ನಮ್ಮ ತಂಡ ಇದನ್ನು ತಡೆಹಿಡಿದಿದೆ. ಏನನ್ನೂ ಉಳಿಸಿಲ್ಲ, ಮತ್ತು " +
    "ಇದನ್ನು ಇಲ್ಲಿ ಬದಲಿಸಲು ಆಗುವುದಿಲ್ಲ.",
  "wp.offer.edit.save": "ಬದಲಾವಣೆಗಳನ್ನು ಉಳಿಸಿ",
  "wp.offer.edit.hint.PUBLISHED":
    "ನೀವು ಉಳಿಸಿದ ಸ್ವಲ್ಪ ಹೊತ್ತಿನಲ್ಲಿ ಗ್ರಾಹಕರಿಗೆ ಬದಲಾವಣೆಗಳು ಕಾಣುತ್ತವೆ.",
  "wp.offer.edit.hint.DRAFT":
    "ಇದು ಕರಡಾಗಿಯೇ ಇರುತ್ತದೆ: ಪ್ರಕಟಿಸುವವರೆಗೆ ಗ್ರಾಹಕರಿಗೆ ಕಾಣುವುದಿಲ್ಲ.",
  "wp.offer.edit.hint.PAUSED":
    "ಇದು ನಿಲ್ಲಿಸಿದ ಸ್ಥಿತಿಯಲ್ಲೇ ಇರುತ್ತದೆ: ಮತ್ತೆ ಪ್ರಕಟಿಸುವವರೆಗೆ ಗ್ರಾಹಕರಿಗೆ ಕಾಣುವುದಿಲ್ಲ.",
  "wp.offer.edit.hint.EXPIRED":
    "ಇದು ಮುಗಿದಿದೆ: ಮತ್ತೆ ಪ್ರಕಟಿಸುವವರೆಗೆ ಗ್ರಾಹಕರಿಗೆ ಕಾಣುವುದಿಲ್ಲ.",
  "wp.offer.edit.confirmsOnlyChanged":
    "ಉಳಿಸಿದಾಗ ನೀವು ಬದಲಿಸಿದ್ದನ್ನು ಮಾತ್ರ ದೃಢೀಕರಿಸಲಾಗುತ್ತದೆ. ಬದಲಿಸದಿರುವುದನ್ನು " +
    "ದೃಢೀಕರಿಸಲು, ಅದರ ಪಕ್ಕದ “ಇನ್ನೂ ಸರಿಯಿದೆ” ಒತ್ತಿ.",
  "wp.offer.edit.confirms.price":
    "ಉಳಿಸಿದಾಗ ಹೊಸ ಬೆಲೆ ಇಂದಿಗೆ ಸರಿಯಿದೆ ಎಂದು ದೃಢೀಕರಿಸಲಾಗುತ್ತದೆ.",
  "wp.offer.edit.confirms.stock":
    "ಉಳಿಸಿದಾಗ ಹೊಸ ಸ್ಟಾಕ್ ಇಂದಿಗೆ ಸರಿಯಿದೆ ಎಂದು ದೃಢೀಕರಿಸಲಾಗುತ್ತದೆ.",
  "wp.offer.edit.confirms.details":
    "ಉಳಿಸಿದಾಗ ಸೇವೆಯ ವಿವರಗಳು ಇಂದಿಗೆ ಸರಿಯಿವೆ ಎಂದು ದೃಢೀಕರಿಸಲಾಗುತ್ತದೆ.",
  "wp.offer.edit.stock.hint": "ಪ್ರಕಟಿಸಲು ಇದು ಬೇಕು.",
  "wp.catalog.stockStillCorrect": "ಸ್ಟಾಕ್ ಇನ್ನೂ ಸರಿಯಿದೆ",
  "wp.offer.edit.serviceDetails.together":
    "ವಿವರಣೆ, ವಿವರಗಳು ಮತ್ತು ತರಗತಿ ಬ್ಯಾಚ್‌ಗಳನ್ನು ಒಟ್ಟಿಗೆ ದೃಢೀಕರಿಸಲಾಗುತ್ತದೆ: " +
    "ಯಾವುದನ್ನಾದರೂ ಬದಲಿಸಿದರೆ ಎಲ್ಲವನ್ನೂ ಇಂದಿಗೆ ಸರಿಯಿದೆ ಎಂದು ದೃಢೀಕರಿಸಲಾಗುತ್ತದೆ.",
  "wp.offer.edit.names.legend": "ಹೆಸರು",
  "wp.offer.edit.description.legend": "ವಿವರಣೆ",
  "wp.offer.edit.identityHint":
    "ಬ್ರ್ಯಾಂಡ್, ಮಾಡೆಲ್ ಮತ್ತು ಈ ವಿವರಗಳು ಇದು ಯಾವ ಉತ್ಪನ್ನ ಎಂದು ನಿರ್ಧರಿಸುತ್ತವೆ. ಇವುಗಳಲ್ಲಿ " +
    "ಯಾವುದನ್ನಾದರೂ ಬದಲಿಸಿದರೆ ಇದನ್ನು ಬೇರೆ ಉತ್ಪನ್ನವಾಗಿ ಪಟ್ಟಿ ಮಾಡಲಾಗುತ್ತದೆ.",
  "wp.offer.edit.identityHintService":
    "ಬ್ರ್ಯಾಂಡ್, ಮಾಡೆಲ್ ಮತ್ತು ಈ ವಿವರಗಳು ಇದು ಯಾವ ಸೇವೆ ಎಂದು ನಿರ್ಧರಿಸುತ್ತವೆ. ಇವುಗಳಲ್ಲಿ " +
    "ಯಾವುದನ್ನಾದರೂ ಬದಲಿಸಿದರೆ ಇದನ್ನು ಬೇರೆ ಸೇವೆಯಾಗಿ ಪಟ್ಟಿ ಮಾಡಲಾಗುತ್ತದೆ.",
  "wp.offer.edit.identityChanged":
    "ಇದು ಯಾವ ಉತ್ಪನ್ನ ಎಂದು ತಿಳಿಸುವ ವಿವರಗಳನ್ನು ನೀವು ಬದಲಿಸಿದ್ದೀರಿ. ಉಳಿಸಿದರೆ ಇದನ್ನು ಬೇರೆ " +
    "ಉತ್ಪನ್ನವಾಗಿ ಪಟ್ಟಿ ಮಾಡಲಾಗುತ್ತದೆ.",
  "wp.offer.edit.identityChangedService":
    "ಇದು ಯಾವ ಸೇವೆ ಎಂದು ತಿಳಿಸುವ ವಿವರಗಳನ್ನು ನೀವು ಬದಲಿಸಿದ್ದೀರಿ. ಉಳಿಸಿದರೆ ಇದನ್ನು ಬೇರೆ " +
    "ಸೇವೆಯಾಗಿ ಪಟ್ಟಿ ಮಾಡಲಾಗುತ್ತದೆ.",
  "wp.offer.err.conflict.catalogItemIdEdit":
    "ಈ ಶಾಖೆಯ ಇನ್ನೊಂದು ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆಗೆ ಈಗಾಗಲೇ ಇದೇ ಬ್ರ್ಯಾಂಡ್, ಮಾಡೆಲ್ ಮತ್ತು ವಿವರಗಳಿವೆ. " +
    "ಇವುಗಳಲ್ಲಿ ಒಂದನ್ನು ಬದಲಿಸಿ, ಅಥವಾ ನಿಮ್ಮ ಪಟ್ಟಿಯಿಂದ ಅದನ್ನೇ ತಿದ್ದಿ.",
  "wp.catalog.changePrice": "ಬೆಲೆ ಬದಲಿಸಿ",
  "wp.catalog.renew": "ನವೀಕರಿಸಿ",
  "wp.offer.edit.renew.title": "ಗ್ರಾಹಕರಿಗೆ ಮತ್ತೆ ತೋರಿಸಲು:",
  "wp.offer.edit.renew.step1": "ಹೊಸ ಕೊನೆಯ ದಿನಾಂಕ ಆರಿಸಿ, ಅಥವಾ ಕೊನೆಯ ದಿನಾಂಕ ಬೇಡವಾದರೆ ಖಾಲಿ ಬಿಡಿ.",
  "wp.offer.edit.renew.step2": "ಬೆಲೆ ಇನ್ನೂ ಸರಿಯಿದೆ ಎಂದು ದೃಢೀಕರಿಸಿ, ಅಥವಾ ಅದನ್ನು ಬದಲಿಸಿ.",
  "wp.offer.edit.renew.step3": "1 ಮತ್ತು 2ನೇ ಹಂತಗಳು ಆದ ನಂತರ, “ಉಳಿಸಿ ಮತ್ತು ಪ್ರಕಟಿಸಿ” ಒತ್ತಿ.",
  "wp.offer.edit.renew.step3Draft":
    "ನಿಮ್ಮ ಬದಲಾವಣೆಗಳನ್ನು ಉಳಿಸಿ. ನಿಮ್ಮ ವ್ಯಾಪಾರದ ಮಾಲೀಕತ್ವ ಪರಿಶೀಲನೆಯಾದ ನಂತರ ಇದನ್ನು " +
    "ಪ್ರಕಟಿಸಬಹುದು.",
  "wp.offer.edit.renew.done": "(ಆಗಿದೆ)",
  "wp.offer.edit.renew.toDate": "ಕೊನೆಯ ದಿನಾಂಕಕ್ಕೆ ಹೋಗಿ",
  "wp.offer.edit.renew.toPrice": "ಬೆಲೆಗೆ ಹೋಗಿ",
  "wp.offer.edit.validUntil.ended": "{date} ರಂದು ಮುಗಿದಿದೆ.",
  "wp.offer.edit.notSaid": "ನೀಡಿಲ್ಲ",
  "wp.offer.edit.valueWithUnit": "{value} {unit}",
  "wp.offer.edit.cleared":
    "ಇದರ ವರ್ಗ ಇನ್ನು ಇವುಗಳನ್ನು ತೆಗೆದುಕೊಳ್ಳುವುದಿಲ್ಲ, ಹಾಗಾಗಿ ಉಳಿಸಿದಾಗ ಇವು " +
    "ಅಳಿಸಿಹೋಗುತ್ತವೆ: {fields}.",
  "wp.offer.edit.attrsDropped":
    "ಇಲ್ಲಿ ಉಳಿಸಿರುವ {count, plural, one {1 ವಿವರವನ್ನು} other {# ವಿವರಗಳನ್ನು}} ಈ ವರ್ಗ ಇನ್ನು " +
    "ಕೇಳುವುದಿಲ್ಲ. {count, plural, one {ಅದು ಇಲ್ಲಿ ಕಾಣುವುದಿಲ್ಲ, ಮತ್ತು ಉಳಿಸಿದಾಗ " +
    "ಅಳಿಸಿಹೋಗುತ್ತದೆ.} other {ಅವು ಇಲ್ಲಿ ಕಾಣುವುದಿಲ್ಲ, ಮತ್ತು ಉಳಿಸಿದಾಗ ಅಳಿಸಿಹೋಗುತ್ತವೆ.}}",
  "wp.offer.edit.nothingChanged": "ಏನೂ ಬದಲಾಗಿಲ್ಲ, ಹಾಗಾಗಿ ಉಳಿಸಲು ಏನೂ ಇಲ್ಲ.",
  "wp.offer.edit.conflict.title": "ನೀವು ಇದನ್ನು ತೆರೆದಿದ್ದಾಗ ಬೇರೆಡೆ ಇದನ್ನು ಬದಲಿಸಲಾಗಿದೆ.",
  "wp.offer.edit.conflict.titleLost":
    "ನಿಮ್ಮ ಬದಲಾವಣೆಗಳು ಉಳಿದವೇ ಎಂದು ತಿಳಿಯಲಾಗಲಿಲ್ಲ, ಹಾಗಾಗಿ ಇತ್ತೀಚಿನ ಆವೃತ್ತಿಯನ್ನು " +
    "ತರಲಾಗಿದೆ.",
  "wp.offer.edit.conflict.kept":
    "{group}: ಬೇರೆಡೆ ಬದಲಾಗಿದೆ. ನಿಮ್ಮ ಆವೃತ್ತಿ ಹಾಗೆಯೇ ಇದೆ – ಪರಿಶೀಲಿಸಿ, ನಂತರ ಉಳಿಸಿ.",
  "wp.offer.edit.conflict.updated": "{group}: ಈಗ ಉಳಿಸಿರುವಂತೆ ನವೀಕರಿಸಲಾಗಿದೆ.",
  "wp.offer.edit.conflict.landed": "{group}: ನಿಮ್ಮ ಬದಲಾವಣೆ ಈಗಾಗಲೇ ಉಳಿದಿದೆ.",
  "wp.offer.edit.conflict.footer":
    "ಬೇರೆ ಏನನ್ನೂ ಇನ್ನೂ ಉಳಿಸಿಲ್ಲ. ಸಿದ್ಧವಾದಾಗ “ಬದಲಾವಣೆಗಳನ್ನು ಉಳಿಸಿ” ಒತ್ತಿ.",
  "wp.offer.edit.flag": "ನೀವು ತೆರೆದ ನಂತರ ಬೇರೆಡೆ ಬದಲಾಗಿದೆ – ಉಳಿಸುವ ಮೊದಲು ಪರಿಶೀಲಿಸಿ.",
  "wp.offer.edit.flag.savedNow": "ಈಗ ಉಳಿಸಿರುವುದು: {value}",
  "wp.offer.edit.flag.useSaved": "ಉಳಿಸಿರುವ ಆವೃತ್ತಿಯನ್ನೇ ಬಳಸಿ",
  "wp.offer.edit.flag.usedSaved": "{group}: ಈಗ ಉಳಿಸಿರುವುದನ್ನು ತೋರಿಸುತ್ತಿದೆ.",
  "wp.offer.edit.reread.title": "ಇತ್ತೀಚಿನ ಆವೃತ್ತಿಯನ್ನು ತರಲಾಗಲಿಲ್ಲ.",
  "wp.offer.edit.reread.body412":
    "ನಿಮ್ಮ ಬದಲಾವಣೆಗಳು ಇಲ್ಲೇ ಇವೆ, ಏನನ್ನೂ ಉಳಿಸಿಲ್ಲ. ಇತ್ತೀಚಿನ ಆವೃತ್ತಿಯನ್ನು ತರಲು " +
    "ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ.",
  "wp.offer.edit.reread.bodyLost":
    "ನಿಮ್ಮ ಬದಲಾವಣೆಗಳು ಇಲ್ಲೇ ಇವೆ. ಅವು ಈಗಾಗಲೇ ಉಳಿದಿರಬಹುದು: ಪರಿಶೀಲಿಸಲು “ಮತ್ತೆ " +
    "ಪ್ರಯತ್ನಿಸಿ” ಇತ್ತೀಚಿನ ಆವೃತ್ತಿಯನ್ನು ತರುತ್ತದೆ.",
  "wp.offer.edit.savedNotPublished":
    "ನಿಮ್ಮ ಬದಲಾವಣೆಗಳನ್ನು ಉಳಿಸಲಾಗಿದೆ, ಆದರೆ ಇದನ್ನು ಇನ್ನೂ ಪ್ರಕಟಿಸಲು ಆಗುವುದಿಲ್ಲ:",
  "wp.offer.edit.savedNotPublishedYet":
    "ನಿಮ್ಮ ಬದಲಾವಣೆಗಳನ್ನು ಉಳಿಸಲಾಗಿದೆ, ಆದರೆ ಇದನ್ನು ಇನ್ನೂ ಪ್ರಕಟಿಸಿಲ್ಲ. ಪ್ರಕಟಿಸಲು " +
    "“ಉಳಿಸಿ ಮತ್ತು ಪ್ರಕಟಿಸಿ” ಒತ್ತಿ.",
  "wp.offer.edit.saved.PUBLISHED":
    "{title}: ನಿಮ್ಮ ಬದಲಾವಣೆಗಳನ್ನು ಉಳಿಸಲಾಗಿದೆ. ಸ್ವಲ್ಪ ಹೊತ್ತಿನಲ್ಲಿ ಗ್ರಾಹಕರಿಗೆ ಕಾಣುತ್ತವೆ.",
  "wp.offer.edit.saved.DRAFT":
    "{title}: ನಿಮ್ಮ ಬದಲಾವಣೆಗಳನ್ನು ಉಳಿಸಲಾಗಿದೆ. ಇದು ಇನ್ನೂ ಕರಡು – ಗ್ರಾಹಕರಿಗೆ " +
    "ಕಾಣುವುದಿಲ್ಲ.",
  "wp.offer.edit.saved.PAUSED":
    "{title}: ನಿಮ್ಮ ಬದಲಾವಣೆಗಳನ್ನು ಉಳಿಸಲಾಗಿದೆ. ಇದು ಇನ್ನೂ ನಿಲ್ಲಿಸಿದ ಸ್ಥಿತಿಯಲ್ಲಿದೆ – " +
    "ಗ್ರಾಹಕರಿಗೆ ಕಾಣುವುದಿಲ್ಲ.",
  "wp.offer.edit.saved.EXPIRED":
    "{title}: ನಿಮ್ಮ ಬದಲಾವಣೆಗಳನ್ನು ಉಳಿಸಲಾಗಿದೆ. ಇದು ಇನ್ನೂ ಮುಗಿದ ಸ್ಥಿತಿಯಲ್ಲಿದೆ – " +
    "ಮತ್ತೆ ತೋರಿಸಲು ಪ್ರಕಟಿಸಿ.",
  "wp.offer.edit.saved.other": "{title}: ನಿಮ್ಮ ಬದಲಾವಣೆಗಳನ್ನು ಉಳಿಸಲಾಗಿದೆ.",
  "wp.offer.edit.saved.published": "{title}: ಬದಲಾವಣೆಗಳನ್ನು ಉಳಿಸಿ ಪ್ರಕಟಿಸಲಾಗಿದೆ.",
  "wp.offer.edit.saved.confirmed": "ಇಂದಿಗೆ ಸರಿಯಿದೆ ಎಂದು ದೃಢೀಕರಿಸಲಾಗಿದೆ: {parts}.",
  "wp.offer.edit.part.price": "ಬೆಲೆ",
  "wp.offer.edit.part.stock": "ಸ್ಟಾಕ್",
  "wp.offer.edit.part.details": "ಸೇವೆಯ ವಿವರಗಳು",
  "wp.offer.edit.leave.body": "ಇಲ್ಲಿ ನೀವು ಮಾಡಿದ ಬದಲಾವಣೆಗಳು ಕಳೆದುಹೋಗುತ್ತವೆ.",
};
