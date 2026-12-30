// The branch page's slice c2 copy (ST-053; design §12 SCR-WP-06, §33.3, §33.10 items 6–8): the
// service area, contacts, publishing and the preview. Kept apart from copy-branches.ts for its
// size; copy-provider.ts spreads it into its tables, so a missing Kannada key fails the type check
// (NFR-11.4). Kannada strings are drafts under DEC-031 until a fluent reader confirms them
// (ST-106). Prettier counts Kannada's vowel signs as no width and would join lines over 100
// characters (CS-31), so the Kannada table is wrapped by hand and left to Prettier unformatted.

export const englishBranchSettings = {
  "wp.area.title": "Areas you serve",
  "wp.area.hint": "Customers see these localities and the distance, never your address.",
  "wp.area.hintDistance": "Customers see your locality and this distance, never your address.",
  "wp.area.none": "No areas set yet.",
  "wp.area.radius": "Distance around your locality (km)",
  "wp.area.radiusHint": "From {min} to {max} km. Leave it empty to list localities only.",
  "wp.area.radiusOnlyHint": "From {min} to {max} km.",
  "wp.area.aroundLocality": "About {km} km around {locality}",
  "wp.area.around": "About {km} km around your locality",
  "wp.area.localities": "Localities you serve",
  "wp.area.unnamed": "A locality you chose",
  "wp.area.remove": "Remove {locality}",
  "wp.area.drawn":
    "You drew an area in the app. Saving a distance or localities here replaces the drawn area.",
  "wp.area.trimmed":
    "Part of your area is outside Bengaluru, so customers see only the part inside it.",
  "wp.area.replaceTitle": "Replace your drawn area?",
  "wp.area.replaceBody":
    "The area you drew is removed, and customers see the distance and localities you chose " +
    "instead. You can draw it again only in the app.",
  "wp.area.keep": "Keep the drawn area",
  "wp.area.replace": "Replace it",
  "wp.area.boundaryMissing":
    "One of these localities can't be used as an area yet. Remove it, or choose a distance " +
    "around your locality instead.",
  "wp.area.error.needed": "Choose a distance, localities, or both.",
  "wp.area.error.radius": "Enter a distance from {min} to {max} km.",
  "wp.area.error.tooMany": "Choose up to {max} localities.",
  "wp.contacts.title": "Contacts",
  "wp.contacts.hint": "Customers can call and message your phone numbers. Keep at least one.",
  "wp.contacts.phone": "Phone number {number}",
  "wp.contacts.phoneHint": "A 10-digit mobile number, or a Bengaluru landline starting with 80.",
  "wp.contacts.primaryLegend": "Which number should customers call first?",
  "wp.contacts.addPhone": "Add another phone",
  "wp.contacts.removePhone": "Remove phone number {number}",
  "wp.contacts.whatsApp": "WhatsApp number",
  "wp.contacts.whatsAppNone": "No WhatsApp",
  "wp.contacts.whatsAppUnmatched":
    "Your saved WhatsApp number {number} isn't one of these phones. To keep it, add it as a " +
    "phone and choose it here; a save without it removes it.",
  "wp.contacts.email": "Email (optional)",
  "wp.contacts.emailPublic": "Show this email to customers",
  "wp.contacts.error.phoneMissing": "Enter a phone number.",
  "wp.contacts.error.phone": "Enter a 10-digit mobile number or a Bengaluru landline.",
  "wp.contacts.error.phoneTwice": "This number is already listed.",
  "wp.contacts.error.email": "Enter an email address like name@example.com.",
  "wp.publish.title": "Before you publish",
  "wp.publish.ready": "Everything customers need is here.",
  "wp.publish.checks": "Fix these first:",
  "wp.publish.check.business_not_verified": "Your business needs to be verified.",
  "wp.publish.check.business_not_publishable": "Your business is hidden or suspended.",
  "wp.publish.check.branch_not_publishable":
    "Our team has suspended this branch. Contact support to ask why.",
  "wp.publish.check.public_phone_missing": "Add a phone number customers can call.",
  "wp.publish.check.public_location_missing": "Set this branch's location.",
  "wp.publish.check.service_area_missing": "Set the areas you serve.",
  "wp.publish.check.location_under_review": "Your location is waiting for a check by our team.",
  "wp.publish.check.other": "Something else needs fixing. Reload the page to see what.",
  "wp.publish.hoursMissing":
    "Add opening hours so customers know when to come. You can publish without them.",
  "wp.publish.status": "Now: {status}",
  "wp.publish.publish": "Publish branch",
  "wp.publish.published": "Published. Customers can find this branch now.",
  "wp.publish.ownerOnly": "Only the business's owner can publish, hide or archive this branch.",
  "wp.publish.refused": "This branch can't be published yet:",
  "wp.publish.manageTitle": "Hide or archive",
  "wp.publish.hide": "Hide from customers",
  "wp.publish.hideTitle": "Hide {branch} from customers?",
  "wp.publish.hideBody": "Customers won't find this branch until you publish it again.",
  "wp.publish.hideConfirm": "Hide branch",
  "wp.publish.hidden": "Hidden. Customers can't find this branch now.",
  "wp.publish.reasonLegend": "Why?",
  "wp.publish.reason.TEMPORARILY_CLOSED": "Closed for a while",
  "wp.publish.reason.UPDATING_DETAILS": "Updating its details",
  "wp.publish.reason.OTHER": "Another reason",
  "wp.publish.archive": "Archive branch",
  "wp.publish.archiveTitle": "Archive {branch}?",
  "wp.publish.archiveBody":
    "The branch is removed for customers and from your dashboard, and its private address is " +
    "deleted. This can't be undone.",
  "wp.publish.archiveConfirm": "Archive for good",
  "wp.publish.archiveReason.CLOSED_PERMANENTLY": "Closed for good",
  "wp.publish.archiveReason.MOVED": "Moved to a new place",
  "wp.publish.archiveReason.DUPLICATE": "Added twice",
  "wp.publish.archiveReason.OTHER": "Another reason",
  "wp.publish.keep": "Keep it as it is",
  "wp.preview.title": "What customers will see",
  "wp.preview.notPublic":
    "Customers can't see this branch yet. This is how it will look once it is published.",
  "wp.preview.waiting":
    "Your new location is waiting for a check by our team. Customers see the one below meanwhile.",
  "wp.preview.noAddress": "Customers never see your address: only the areas you serve.",
  "wp.preview.contacts": "Contacts customers see",
  "wp.preview.noContacts": "No contacts customers can see yet.",
  "wp.preview.contact.PHONE": "Phone",
  "wp.preview.contact.WHATSAPP": "WhatsApp",
  "wp.preview.contact.EMAIL": "Email",
};

export type BranchSettingsCopyKey = keyof typeof englishBranchSettings;

// prettier-ignore
export const kannadaBranchSettings: Record<BranchSettingsCopyKey, string> = {
  "wp.area.title": "ನೀವು ಸೇವೆ ನೀಡುವ ಪ್ರದೇಶಗಳು",
  "wp.area.hint": "ಗ್ರಾಹಕರಿಗೆ ಈ ಪ್ರದೇಶಗಳು ಮತ್ತು ದೂರ ಮಾತ್ರ ಕಾಣಿಸುತ್ತದೆ, ನಿಮ್ಮ ವಿಳಾಸ ಎಂದಿಗೂ ಇಲ್ಲ.",
  "wp.area.hintDistance":
    "ಗ್ರಾಹಕರಿಗೆ ನಿಮ್ಮ ಪ್ರದೇಶ ಮತ್ತು ಈ ದೂರ ಮಾತ್ರ ಕಾಣಿಸುತ್ತದೆ, ನಿಮ್ಮ ವಿಳಾಸ ಎಂದಿಗೂ ಇಲ್ಲ.",
  "wp.area.none": "ಇನ್ನೂ ಯಾವ ಪ್ರದೇಶವನ್ನೂ ಸೇರಿಸಿಲ್ಲ.",
  "wp.area.radius": "ನಿಮ್ಮ ಪ್ರದೇಶದ ಸುತ್ತಲಿನ ದೂರ (ಕಿ.ಮೀ.)",
  "wp.area.radiusHint": "{min} ರಿಂದ {max} ಕಿ.ಮೀ. ಪ್ರದೇಶಗಳನ್ನು ಮಾತ್ರ ಪಟ್ಟಿ ಮಾಡಲು ಖಾಲಿ ಬಿಡಿ.",
  "wp.area.radiusOnlyHint": "{min} ರಿಂದ {max} ಕಿ.ಮೀ.",
  "wp.area.aroundLocality": "{locality} ಸುತ್ತ ಸುಮಾರು {km} ಕಿ.ಮೀ.",
  "wp.area.around": "ನಿಮ್ಮ ಪ್ರದೇಶದ ಸುತ್ತ ಸುಮಾರು {km} ಕಿ.ಮೀ.",
  "wp.area.localities": "ನೀವು ಸೇವೆ ನೀಡುವ ಪ್ರದೇಶಗಳು (ಲೊಕಾಲಿಟಿಗಳು)",
  "wp.area.unnamed": "ನೀವು ಆಯ್ಕೆ ಮಾಡಿದ ಒಂದು ಪ್ರದೇಶ",
  "wp.area.remove": "{locality} ತೆಗೆದುಹಾಕಿ",
  "wp.area.drawn":
    "ನೀವು ಆ್ಯಪ್‌ನಲ್ಲಿ ಒಂದು ಪ್ರದೇಶವನ್ನು ಬರೆದಿದ್ದೀರಿ. ಇಲ್ಲಿ ದೂರ ಅಥವಾ ಪ್ರದೇಶಗಳನ್ನು ಉಳಿಸಿದರೆ ಬರೆದ " +
    "ಪ್ರದೇಶ ಬದಲಾಗುತ್ತದೆ.",
  "wp.area.trimmed":
    "ನಿಮ್ಮ ಪ್ರದೇಶದ ಒಂದು ಭಾಗ ಬೆಂಗಳೂರಿನ ಹೊರಗಿದೆ, ಹಾಗಾಗಿ ಗ್ರಾಹಕರಿಗೆ ಒಳಗಿನ ಭಾಗ ಮಾತ್ರ ಕಾಣಿಸುತ್ತದೆ.",
  "wp.area.replaceTitle": "ಬರೆದ ಪ್ರದೇಶವನ್ನು ಬದಲಿಸಬೇಕೇ?",
  "wp.area.replaceBody":
    "ನೀವು ಬರೆದ ಪ್ರದೇಶ ತೆಗೆದುಹೋಗುತ್ತದೆ, ಮತ್ತು ಗ್ರಾಹಕರಿಗೆ ನೀವು ಆಯ್ಕೆ ಮಾಡಿದ ದೂರ ಮತ್ತು ಪ್ರದೇಶಗಳು " +
    "ಕಾಣಿಸುತ್ತವೆ. ಅದನ್ನು ಮತ್ತೆ ಆ್ಯಪ್‌ನಲ್ಲಿ ಮಾತ್ರ ಬರೆಯಬಹುದು.",
  "wp.area.keep": "ಬರೆದ ಪ್ರದೇಶವನ್ನೇ ಇಡಿ",
  "wp.area.replace": "ಬದಲಿಸಿ",
  "wp.area.boundaryMissing":
    "ಈ ಪ್ರದೇಶಗಳಲ್ಲಿ ಒಂದನ್ನು ಇನ್ನೂ ಬಳಸಲು ಆಗುವುದಿಲ್ಲ. ಅದನ್ನು ತೆಗೆದುಹಾಕಿ, ಅಥವಾ ನಿಮ್ಮ ಪ್ರದೇಶದ " +
    "ಸುತ್ತಲಿನ ದೂರವನ್ನು ಆಯ್ಕೆ ಮಾಡಿ.",
  "wp.area.error.needed": "ದೂರ, ಪ್ರದೇಶಗಳು ಅಥವಾ ಎರಡನ್ನೂ ಆಯ್ಕೆ ಮಾಡಿ.",
  "wp.area.error.radius": "{min} ರಿಂದ {max} ಕಿ.ಮೀ. ದೂರ ನಮೂದಿಸಿ.",
  "wp.area.error.tooMany": "ಗರಿಷ್ಠ {max} ಪ್ರದೇಶಗಳನ್ನು ಆಯ್ಕೆ ಮಾಡಿ.",
  "wp.contacts.title": "ಸಂಪರ್ಕಗಳು",
  "wp.contacts.hint":
    "ಗ್ರಾಹಕರು ನಿಮ್ಮ ಫೋನ್ ಸಂಖ್ಯೆಗಳಿಗೆ ಕರೆ ಮಾಡಬಹುದು ಮತ್ತು ಸಂದೇಶ ಕಳುಹಿಸಬಹುದು. ಕನಿಷ್ಠ ಒಂದು ಇರಲಿ.",
  "wp.contacts.phone": "ಫೋನ್ ಸಂಖ್ಯೆ {number}",
  "wp.contacts.phoneHint": "10 ಅಂಕಿಯ ಮೊಬೈಲ್ ಸಂಖ್ಯೆ, ಅಥವಾ 80 ರಿಂದ ಶುರುವಾಗುವ ಬೆಂಗಳೂರಿನ ಲ್ಯಾಂಡ್‌ಲೈನ್.",
  "wp.contacts.primaryLegend": "ಗ್ರಾಹಕರು ಮೊದಲು ಯಾವ ಸಂಖ್ಯೆಗೆ ಕರೆ ಮಾಡಬೇಕು?",
  "wp.contacts.addPhone": "ಇನ್ನೊಂದು ಫೋನ್ ಸೇರಿಸಿ",
  "wp.contacts.removePhone": "ಫೋನ್ ಸಂಖ್ಯೆ {number} ತೆಗೆದುಹಾಕಿ",
  "wp.contacts.whatsApp": "ವಾಟ್ಸ್‌ಆ್ಯಪ್ ಸಂಖ್ಯೆ",
  "wp.contacts.whatsAppNone": "ವಾಟ್ಸ್‌ಆ್ಯಪ್ ಇಲ್ಲ",
  "wp.contacts.whatsAppUnmatched":
    "ನೀವು ಉಳಿಸಿದ ವಾಟ್ಸ್‌ಆ್ಯಪ್ ಸಂಖ್ಯೆ {number} ಈ ಫೋನ್‌ಗಳಲ್ಲಿ ಇಲ್ಲ. " +
    "ಅದನ್ನು ಉಳಿಸಲು ಫೋನ್ ಆಗಿ ಸೇರಿಸಿ ಇಲ್ಲಿ ಆಯ್ಕೆ ಮಾಡಿ; " +
    "ಅದಿಲ್ಲದೆ ಉಳಿಸಿದರೆ ಅದು ತೆಗೆದುಹಾಕಲ್ಪಡುತ್ತದೆ.",
  "wp.contacts.email": "ಇಮೇಲ್ (ಐಚ್ಛಿಕ)",
  "wp.contacts.emailPublic": "ಈ ಇಮೇಲ್ ಅನ್ನು ಗ್ರಾಹಕರಿಗೆ ತೋರಿಸಿ",
  "wp.contacts.error.phoneMissing": "ಫೋನ್ ಸಂಖ್ಯೆ ನಮೂದಿಸಿ.",
  "wp.contacts.error.phone": "10 ಅಂಕಿಯ ಮೊಬೈಲ್ ಸಂಖ್ಯೆ ಅಥವಾ ಬೆಂಗಳೂರಿನ ಲ್ಯಾಂಡ್‌ಲೈನ್ ನಮೂದಿಸಿ.",
  "wp.contacts.error.phoneTwice": "ಈ ಸಂಖ್ಯೆ ಈಗಾಗಲೇ ಪಟ್ಟಿಯಲ್ಲಿದೆ.",
  "wp.contacts.error.email": "name@example.com ರೀತಿಯ ಇಮೇಲ್ ವಿಳಾಸ ನಮೂದಿಸಿ.",
  "wp.publish.title": "ಪ್ರಕಟಿಸುವ ಮೊದಲು",
  "wp.publish.ready": "ಗ್ರಾಹಕರಿಗೆ ಬೇಕಾದ ಎಲ್ಲವೂ ಇಲ್ಲಿದೆ.",
  "wp.publish.checks": "ಮೊದಲು ಇವುಗಳನ್ನು ಸರಿಪಡಿಸಿ:",
  "wp.publish.check.business_not_verified": "ನಿಮ್ಮ ವ್ಯಾಪಾರ ಪರಿಶೀಲನೆ ಆಗಬೇಕಿದೆ.",
  "wp.publish.check.business_not_publishable":
    "ನಿಮ್ಮ ವ್ಯಾಪಾರವನ್ನು ಮರೆಮಾಡಲಾಗಿದೆ ಅಥವಾ ಅಮಾನತುಗೊಳಿಸಲಾಗಿದೆ.",
  "wp.publish.check.branch_not_publishable":
    "ನಮ್ಮ ತಂಡ ಈ ಶಾಖೆಯನ್ನು ಅಮಾನತುಗೊಳಿಸಿದೆ. ಕಾರಣ ತಿಳಿಯಲು ಸಹಾಯ ತಂಡವನ್ನು ಸಂಪರ್ಕಿಸಿ.",
  "wp.publish.check.public_phone_missing": "ಗ್ರಾಹಕರು ಕರೆ ಮಾಡಬಹುದಾದ ಫೋನ್ ಸಂಖ್ಯೆ ಸೇರಿಸಿ.",
  "wp.publish.check.public_location_missing": "ನಿಮ್ಮ ಅಂಗಡಿಯ ಸ್ಥಳವನ್ನು ಹೊಂದಿಸಿ.",
  "wp.publish.check.service_area_missing": "ನೀವು ಸೇವೆ ನೀಡುವ ಪ್ರದೇಶಗಳನ್ನು ಹೊಂದಿಸಿ.",
  "wp.publish.check.location_under_review": "ನಿಮ್ಮ ಸ್ಥಳವನ್ನು ನಮ್ಮ ತಂಡ ಪರಿಶೀಲಿಸಬೇಕಿದೆ.",
  "wp.publish.check.other": "ಇನ್ನೇನೋ ಸರಿಪಡಿಸಬೇಕಿದೆ. ಏನೆಂದು ನೋಡಲು ಪುಟವನ್ನು ಮರುಲೋಡ್ ಮಾಡಿ.",
  "wp.publish.hoursMissing":
    "ಗ್ರಾಹಕರಿಗೆ ಯಾವಾಗ ಬರಬೇಕೆಂದು ತಿಳಿಯಲು ತೆರೆಯುವ ಸಮಯ ಸೇರಿಸಿ. ಅವಿಲ್ಲದೆಯೂ ಪ್ರಕಟಿಸಬಹುದು.",
  "wp.publish.status": "ಈಗ: {status}",
  "wp.publish.publish": "ಶಾಖೆಯನ್ನು ಪ್ರಕಟಿಸಿ",
  "wp.publish.published": "ಪ್ರಕಟಿಸಲಾಗಿದೆ. ಗ್ರಾಹಕರು ಈಗ ಈ ಶಾಖೆಯನ್ನು ಹುಡುಕಬಹುದು.",
  "wp.publish.ownerOnly":
    "ವ್ಯಾಪಾರದ ಮಾಲೀಕರು ಮಾತ್ರ ಈ ಶಾಖೆಯನ್ನು ಪ್ರಕಟಿಸಬಹುದು, ಮರೆಮಾಡಬಹುದು ಅಥವಾ ಆರ್ಕೈವ್ ಮಾಡಬಹುದು.",
  "wp.publish.refused": "ಈ ಶಾಖೆಯನ್ನು ಇನ್ನೂ ಪ್ರಕಟಿಸಲು ಆಗುವುದಿಲ್ಲ:",
  "wp.publish.manageTitle": "ಮರೆಮಾಡಿ ಅಥವಾ ಆರ್ಕೈವ್ ಮಾಡಿ",
  "wp.publish.hide": "ಗ್ರಾಹಕರಿಂದ ಮರೆಮಾಡಿ",
  "wp.publish.hideTitle": "{branch} ಅನ್ನು ಗ್ರಾಹಕರಿಂದ ಮರೆಮಾಡಬೇಕೇ?",
  "wp.publish.hideBody": "ನೀವು ಮತ್ತೆ ಪ್ರಕಟಿಸುವವರೆಗೆ ಗ್ರಾಹಕರಿಗೆ ಈ ಶಾಖೆ ಸಿಗುವುದಿಲ್ಲ.",
  "wp.publish.hideConfirm": "ಶಾಖೆಯನ್ನು ಮರೆಮಾಡಿ",
  "wp.publish.hidden": "ಮರೆಮಾಡಲಾಗಿದೆ. ಗ್ರಾಹಕರಿಗೆ ಈಗ ಈ ಶಾಖೆ ಸಿಗುವುದಿಲ್ಲ.",
  "wp.publish.reasonLegend": "ಏಕೆ?",
  "wp.publish.reason.TEMPORARILY_CLOSED": "ಸ್ವಲ್ಪ ಸಮಯ ಮುಚ್ಚಿದೆ",
  "wp.publish.reason.UPDATING_DETAILS": "ವಿವರಗಳನ್ನು ಬದಲಿಸುತ್ತಿದ್ದೇವೆ",
  "wp.publish.reason.OTHER": "ಬೇರೆ ಕಾರಣ",
  "wp.publish.archive": "ಶಾಖೆಯನ್ನು ಆರ್ಕೈವ್ ಮಾಡಿ",
  "wp.publish.archiveTitle": "{branch} ಅನ್ನು ಆರ್ಕೈವ್ ಮಾಡಬೇಕೇ?",
  "wp.publish.archiveBody":
    "ಶಾಖೆ ಗ್ರಾಹಕರಿಗೂ ನಿಮ್ಮ ಡ್ಯಾಶ್‌ಬೋರ್ಡ್‌ನಲ್ಲೂ ಇರುವುದಿಲ್ಲ, ಮತ್ತು ಅದರ ಖಾಸಗಿ ವಿಳಾಸ ಅಳಿಸಲಾಗುತ್ತದೆ. " +
    "ಇದನ್ನು ಹಿಂತಿರುಗಿಸಲು ಆಗುವುದಿಲ್ಲ.",
  "wp.publish.archiveConfirm": "ಶಾಶ್ವತವಾಗಿ ಆರ್ಕೈವ್ ಮಾಡಿ",
  "wp.publish.archiveReason.CLOSED_PERMANENTLY": "ಶಾಶ್ವತವಾಗಿ ಮುಚ್ಚಿದೆ",
  "wp.publish.archiveReason.MOVED": "ಹೊಸ ಸ್ಥಳಕ್ಕೆ ಸ್ಥಳಾಂತರವಾಗಿದೆ",
  "wp.publish.archiveReason.DUPLICATE": "ಎರಡು ಬಾರಿ ಸೇರಿಸಲಾಗಿದೆ",
  "wp.publish.archiveReason.OTHER": "ಬೇರೆ ಕಾರಣ",
  "wp.publish.keep": "ಹಾಗೆಯೇ ಇಡಿ",
  "wp.preview.title": "ಗ್ರಾಹಕರಿಗೆ ಕಾಣಿಸುವುದು",
  "wp.preview.notPublic":
    "ಗ್ರಾಹಕರಿಗೆ ಈ ಶಾಖೆ ಇನ್ನೂ ಕಾಣಿಸುವುದಿಲ್ಲ. ಪ್ರಕಟಿಸಿದ ನಂತರ ಇದು ಹೀಗೆ ಕಾಣಿಸುತ್ತದೆ.",
  "wp.preview.waiting":
    "ನಿಮ್ಮ ಹೊಸ ಸ್ಥಳವನ್ನು ನಮ್ಮ ತಂಡ ಪರಿಶೀಲಿಸಬೇಕಿದೆ. ಅಲ್ಲಿಯವರೆಗೆ ಗ್ರಾಹಕರಿಗೆ ಕೆಳಗಿನದೇ ಕಾಣಿಸುತ್ತದೆ.",
  "wp.preview.noAddress":
    "ಗ್ರಾಹಕರಿಗೆ ನಿಮ್ಮ ವಿಳಾಸ ಎಂದಿಗೂ ಕಾಣಿಸುವುದಿಲ್ಲ: ನೀವು ಸೇವೆ ನೀಡುವ ಪ್ರದೇಶಗಳು ಮಾತ್ರ.",
  "wp.preview.contacts": "ಗ್ರಾಹಕರಿಗೆ ಕಾಣಿಸುವ ಸಂಪರ್ಕಗಳು",
  "wp.preview.noContacts": "ಗ್ರಾಹಕರಿಗೆ ಕಾಣಿಸುವ ಯಾವ ಸಂಪರ್ಕವೂ ಇನ್ನೂ ಇಲ್ಲ.",
  "wp.preview.contact.PHONE": "ಫೋನ್",
  "wp.preview.contact.WHATSAPP": "ವಾಟ್ಸ್‌ಆ್ಯಪ್",
  "wp.preview.contact.EMAIL": "ಇಮೇಲ್",
};
