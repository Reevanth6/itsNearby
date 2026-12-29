// The offer editor's saving and refusals (ST-053 slice e2; design §41.9, §41.10; S-80), as
// `wp.offer.*`: a word for every code `FieldCodes` and `CatalogErrors` can send the editor, with
// variants by field where the code alone can't say what to do. No value typed is ever repeated.
// The Kannada are drafts under DEC-031 until a fluent reader confirms them (ST-106).

export const englishOfferErrors = {
  "wp.offer.save": "Save as draft",
  "wp.offer.saveAndPublish": "Save and publish",
  "wp.offer.cancel": "Cancel",
  "wp.offer.save.draftHint": "A draft isn't shown to customers.",
  "wp.offer.summary.title":
    "This wasn't saved. Fix {count, plural, one {1 thing} other {# things}}:",
  "wp.offer.summary.notSaved": "Nothing was saved. It can't be published yet:",
  "wp.offer.summary.entry": "{field}: {problem}",
  "wp.offer.summary.batchField": "Batch {n}, {field}",
  "wp.offer.saving": "Saving…",
  "wp.offer.summary.saveDraftInstead": "Save as draft instead",
  "wp.offer.unknown.title": "We couldn't tell whether this was saved.",
  "wp.offer.unknown.body":
    "Try again sends exactly the same again and won't make a second copy. Discard leaves this " +
    "page; your list will show it if it was saved.",
  "wp.offer.unknown.discard": "Discard",
  "wp.offer.unknown.landed": "This was most likely saved the first time. Find it in your list.",
  "wp.offer.unknown.toList": "Go to the list",
  "wp.offer.leave.title": "Leave without saving?",
  "wp.offer.leave.body": "What you typed here will be lost.",
  "wp.offer.leave.signOutBody":
    "You're still signed in. If you leave now, you'll be signed out, and what you typed here " +
    "will be lost.",
  "wp.offer.leave.keep": "Keep editing",
  "wp.offer.leave.confirm": "Leave",
  "wp.offer.saved.draft": "Saved {title} as a draft – customers don't see it until it's published.",
  "wp.offer.saved.draftCreator":
    "Saved {title} as a draft. It can be published once your business's ownership is verified.",
  "wp.offer.saved.published": "{title} is published.",
  "wp.offer.addAnother": "Add another in {category}",
  "wp.offer.refused.keyReused":
    "This was sent twice with different details. Check it and save again.",
  "wp.offer.refused.tooLarge": "This is too long to save. Shorten the descriptions and try again.",
  "wp.offer.refused.offerLimit":
    "This branch has reached its limit of products and services. To add more, delete ones you " +
    "no longer offer.",
  "wp.offer.refused.itemLimit":
    "Your business has reached its limit of its own products and services. Contact support if " +
    "you need more.",
  "wp.offer.refused.priceType": "This category doesn't take this kind of price. Choose another.",
  "wp.offer.refused.categoryUnavailable":
    "This category doesn't take products or services now. Choose another.",
  "wp.offer.err.required": "Fill this in.",
  "wp.offer.err.required.category": "Choose a category.",
  "wp.offer.err.required.kind": "Choose whether it's a product or a service.",
  "wp.offer.err.required.priceType": "Choose how you charge.",
  "wp.offer.err.required.stockStatus": "Choose the stock.",
  "wp.offer.err.required.priceUnit": "Add the unit in English too.",
  "wp.offer.err.required.rentPeriod": "Choose hour, day, week or month.",
  "wp.offer.err.out_of_range.shortestRental": "Enter a whole number from 1 to {max}.",
  "wp.offer.err.required.days": "Choose at least one day.",
  "wp.offer.err.required.time": "Choose a time.",
  "wp.offer.err.required.attribute": "Fill in {label}.",
  "wp.offer.err.required.attributeChoice": "Choose {label}.",
  "wp.offer.err.stock_missing": "Choose the stock – it's needed to publish.",
  "wp.offer.err.invalid": "This doesn't look right. Check it and try again.",
  "wp.offer.err.invalid.amount": "Use digits with up to two decimals, e.g. 1499.50.",
  "wp.offer.err.invalid.unit": "Use letters, digits, spaces and . / - only, and not only digits.",
  "wp.offer.err.invalid.sku": "Use English letters, digits and . _ / - only, with no spaces.",
  "wp.offer.err.invalid.text":
    "Remove the hidden or special characters (they often come from copy and paste).",
  "wp.offer.err.invalid.batchEnd": "End after the start time, on the same day.",
  "wp.offer.err.invalid.number": "Use a number with up to two decimals.",
  "wp.offer.err.too_short": "Use at least {min} characters.",
  "wp.offer.err.too_long": "Use at most {max} characters.",
  "wp.offer.err.too_many.batches": "At most {max} batches.",
  "wp.offer.err.too_many.attributes": "Too many details – at most {max}.",
  "wp.offer.err.out_of_range": "This number is out of range.",
  "wp.offer.err.out_of_range.amount": "Enter more than ₹0 and at most ₹1,00,00,000.",
  "wp.offer.err.out_of_range.minHours": "Enter 1 to 24 hours.",
  "wp.offer.err.out_of_range.quantity": "Enter 0 to 10,00,000.",
  "wp.offer.err.out_of_range.validUntil": "Choose a date from today to {date}.",
  "wp.offer.err.link_not_allowed": "Remove the link – links aren't allowed here.",
  "wp.offer.err.contact_details_not_allowed":
    "Remove the phone number or email – contact details aren't allowed here.",
  "wp.offer.err.read_only": "This can't be changed here.",
  "wp.offer.err.outdated": "Something on this page is out of date. Reload the page and try again.",
  "wp.offer.err.unknown_attribute":
    "This category no longer has this detail. Reload the page and try again.",
  "wp.offer.err.kind_not_allowed":
    "This category doesn't take this kind any more. Reload the page and choose again.",
  "wp.offer.err.stock_not_tracked":
    "This category doesn't ask for stock. Clear the stock and try again.",
  "wp.offer.err.stock_not_applicable_to_service": "A service has no stock.",
  "wp.offer.err.batches_not_allowed": "This category doesn't take class batches.",
  "wp.offer.err.required_for_price_type": "Enter the price.",
  "wp.offer.err.required_for_price_type.rent": "Enter the rent.",
  "wp.offer.err.range_requires_starting_at": "“Up to” goes only with a starting price.",
  "wp.offer.err.range_not_above_amount": "Make “up to” more than the starting price.",
  "wp.offer.err.unit_not_allowed":
    "No unit with this kind of price: per hour is always per hour, and Price on enquiry has none.",
  "wp.offer.err.min_hours_hourly_only": "Minimum hours go only with a per-hour price.",
  "wp.offer.err.mrp_products_only": "An MRP is only for products.",
  "wp.offer.err.mrp_below_amount": "The MRP can't be below your price.",
  "wp.offer.err.price_forbidden_for_quote": "Price on enquiry shows no amount – clear it.",
  "wp.offer.err.not_available": "This isn't available yet.",
  "wp.offer.err.conflict.sku": "Another product or service at this branch has this SKU.",
  "wp.offer.err.conflict.catalogItemId":
    "This branch already lists this, with the same name, brand, model and details. Change one " +
    "of them, or find it in your list.",
  "wp.offer.err.needs_area_only":
    "A women's PG never shows its address. Add a branch that shows only the area, and list this " +
    "room there.",
  "wp.offer.err.fallback": "This couldn't be saved. Check it and try again.",
} as const;

export type OfferErrorsCopyKey = keyof typeof englishOfferErrors;

// Prettier counts Kannada's vowel signs as no width, so it joins lines that are over 100 characters
// (CS-31) back into one; this table is wrapped by hand.
// prettier-ignore
export const kannadaOfferErrors: Record<OfferErrorsCopyKey, string> = {
  "wp.offer.save": "ಕರಡಾಗಿ ಉಳಿಸಿ",
  "wp.offer.saveAndPublish": "ಉಳಿಸಿ ಮತ್ತು ಪ್ರಕಟಿಸಿ",
  "wp.offer.cancel": "ರದ್ದುಮಾಡಿ",
  "wp.offer.save.draftHint": "ಕರಡು ಗ್ರಾಹಕರಿಗೆ ಕಾಣುವುದಿಲ್ಲ.",
  "wp.offer.summary.title": "ಇದನ್ನು ಉಳಿಸಲಾಗಿಲ್ಲ. {count} ವಿಷಯ ಸರಿಪಡಿಸಿ:",
  "wp.offer.summary.notSaved":
    "ಏನನ್ನೂ ಉಳಿಸಲಾಗಿಲ್ಲ. ಇದನ್ನು ಇನ್ನೂ " +
    "ಪ್ರಕಟಿಸಲು ಆಗುವುದಿಲ್ಲ:",
  "wp.offer.summary.entry": "{field}: {problem}",
  "wp.offer.summary.batchField": "ಬ್ಯಾಚ್ {n}, {field}",
  "wp.offer.saving": "ಉಳಿಸಲಾಗುತ್ತಿದೆ…",
  "wp.offer.summary.saveDraftInstead": "ಬದಲಿಗೆ ಕರಡಾಗಿ ಉಳಿಸಿ",
  "wp.offer.unknown.title": "ಇದು ಉಳಿಯಿತೇ ಎಂದು ತಿಳಿಯಲಾಗಲಿಲ್ಲ.",
  "wp.offer.unknown.body":
    "“ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ” ಇದನ್ನೇ ಮತ್ತೆ ಕಳುಹಿಸುತ್ತದೆ, " +
    "ಎರಡನೇ ಪ್ರತಿ ಮಾಡುವುದಿಲ್ಲ. “ಬಿಟ್ಟುಬಿಡಿ” ಈ ಪುಟದಿಂದ " +
    "ಹೊರಹೋಗುತ್ತದೆ; ಉಳಿದಿದ್ದರೆ ನಿಮ್ಮ ಪಟ್ಟಿಯಲ್ಲಿ ಕಾಣುತ್ತದೆ.",
  "wp.offer.unknown.discard": "ಬಿಟ್ಟುಬಿಡಿ",
  "wp.offer.unknown.landed":
    "ಇದು ಮೊದಲ ಬಾರಿಯೇ ಉಳಿದಿರುವ ಸಾಧ್ಯತೆ ಹೆಚ್ಚು. " +
    "ನಿಮ್ಮ ಪಟ್ಟಿಯಲ್ಲಿ ಹುಡುಕಿ.",
  "wp.offer.unknown.toList": "ಪಟ್ಟಿಗೆ ಹೋಗಿ",
  "wp.offer.leave.title": "ಉಳಿಸದೆ ಹೊರಡಬೇಕೇ?",
  "wp.offer.leave.body": "ಇಲ್ಲಿ ನೀವು ಬರೆದದ್ದು ಕಳೆದುಹೋಗುತ್ತದೆ.",
  "wp.offer.leave.signOutBody":
    "ನೀವು ಇನ್ನೂ ಸೈನ್ ಇನ್ ಆಗಿದ್ದೀರಿ. ಈಗ ಹೊರಟರೆ ನೀವು ಸೈನ್ ಔಟ್ ಆಗುತ್ತೀರಿ, " +
    "ಮತ್ತು ಇಲ್ಲಿ ನೀವು ಬರೆದದ್ದು ಕಳೆದುಹೋಗುತ್ತದೆ.",
  "wp.offer.leave.keep": "ತಿದ್ದುವುದನ್ನು ಮುಂದುವರಿಸಿ",
  "wp.offer.leave.confirm": "ಹೊರಡಿ",
  "wp.offer.saved.draft":
    "{title}: ಕರಡಾಗಿ ಉಳಿಸಲಾಗಿದೆ – ಪ್ರಕಟಿಸುವವರೆಗೆ " +
    "ಗ್ರಾಹಕರಿಗೆ ಕಾಣುವುದಿಲ್ಲ.",
  "wp.offer.saved.draftCreator":
    "{title}: ಕರಡಾಗಿ ಉಳಿಸಲಾಗಿದೆ. ನಿಮ್ಮ ವ್ಯಾಪಾರದ " +
    "ಮಾಲೀಕತ್ವ ಪರಿಶೀಲನೆಯಾದ ನಂತರ ಇದನ್ನು ಪ್ರಕಟಿಸಬಹುದು.",
  "wp.offer.saved.published": "{title}: ಪ್ರಕಟಿಸಲಾಗಿದೆ.",
  "wp.offer.addAnother": "{category} ವರ್ಗದಲ್ಲಿ ಇನ್ನೊಂದು ಸೇರಿಸಿ",
  "wp.offer.refused.keyReused":
    "ಇದನ್ನು ಬೇರೆ ವಿವರಗಳೊಂದಿಗೆ ಎರಡು ಬಾರಿ ಕಳುಹಿಸಲಾಗಿದೆ. " +
    "ನೋಡಿ, ಮತ್ತೆ ಉಳಿಸಿ.",
  "wp.offer.refused.tooLarge":
    "ಉಳಿಸಲು ಇದು ತುಂಬಾ ದೊಡ್ಡದಾಗಿದೆ. ವಿವರಣೆಗಳನ್ನು " +
    "ಚಿಕ್ಕದಾಗಿಸಿ ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ.",
  "wp.offer.refused.offerLimit":
    "ಈ ಶಾಖೆ ಉತ್ಪನ್ನ ಮತ್ತು ಸೇವೆಗಳ ಮಿತಿಯನ್ನು ತಲುಪಿದೆ. " +
    "ಇನ್ನಷ್ಟು ಸೇರಿಸಲು, ಈಗ ನೀಡದವುಗಳನ್ನು ಅಳಿಸಿ.",
  "wp.offer.refused.itemLimit":
    "ನಿಮ್ಮ ವ್ಯಾಪಾರ ತನ್ನದೇ ಉತ್ಪನ್ನ ಮತ್ತು ಸೇವೆಗಳ " +
    "ಮಿತಿಯನ್ನು ತಲುಪಿದೆ. ಇನ್ನಷ್ಟು ಬೇಕಿದ್ದರೆ " +
    "ಸಹಾಯ ತಂಡವನ್ನು ಸಂಪರ್ಕಿಸಿ.",
  "wp.offer.refused.priceType":
    "ಈ ವರ್ಗ ಈ ರೀತಿಯ ಬೆಲೆಯನ್ನು ತೆಗೆದುಕೊಳ್ಳುವುದಿಲ್ಲ. " +
    "ಬೇರೆಯದನ್ನು ಆರಿಸಿ.",
  "wp.offer.refused.categoryUnavailable":
    "ಈ ವರ್ಗ ಈಗ ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆಗಳನ್ನು " +
    "ತೆಗೆದುಕೊಳ್ಳುವುದಿಲ್ಲ. ಬೇರೆಯದನ್ನು ಆರಿಸಿ.",
  "wp.offer.err.required": "ಇದನ್ನು ತುಂಬಿಸಿ.",
  "wp.offer.err.required.category": "ವರ್ಗ ಆರಿಸಿ.",
  "wp.offer.err.required.kind": "ಉತ್ಪನ್ನವೇ ಅಥವಾ ಸೇವೆಯೇ ಎಂದು ಆರಿಸಿ.",
  "wp.offer.err.required.priceType": "ನೀವು ಹೇಗೆ ಬೆಲೆ ಹಾಕುತ್ತೀರಿ ಎಂದು ಆರಿಸಿ.",
  "wp.offer.err.required.stockStatus": "ಸ್ಟಾಕ್ ಆರಿಸಿ.",
  "wp.offer.err.required.priceUnit": "ಘಟಕವನ್ನು ಇಂಗ್ಲಿಷ್‌ನಲ್ಲೂ ಬರೆಯಿರಿ.",
  "wp.offer.err.required.rentPeriod": "ಗಂಟೆ, ದಿನ, ವಾರ ಅಥವಾ ತಿಂಗಳು ಆರಿಸಿ.",
  "wp.offer.err.out_of_range.shortestRental": "1 ರಿಂದ {max} ರವರೆಗಿನ ಪೂರ್ಣ ಸಂಖ್ಯೆ ಬರೆಯಿರಿ.",
  "wp.offer.err.required.days": "ಕನಿಷ್ಠ ಒಂದು ದಿನ ಆರಿಸಿ.",
  "wp.offer.err.required.time": "ಸಮಯ ಆರಿಸಿ.",
  "wp.offer.err.required.attribute": "{label} ತುಂಬಿಸಿ.",
  "wp.offer.err.required.attributeChoice": "{label} ಆರಿಸಿ.",
  "wp.offer.err.stock_missing": "ಸ್ಟಾಕ್ ಆರಿಸಿ – ಪ್ರಕಟಿಸಲು ಇದು ಬೇಕು.",
  "wp.offer.err.invalid":
    "ಇದು ಸರಿಯಿದ್ದಂತೆ ಕಾಣುತ್ತಿಲ್ಲ. " +
    "ನೋಡಿ, ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ.",
  "wp.offer.err.invalid.amount":
    "ಎರಡು ದಶಮಾಂಶಗಳವರೆಗಿನ ಅಂಕಿಗಳನ್ನು ಬಳಸಿ, " +
    "ಉದಾ: 1499.50.",
  "wp.offer.err.invalid.unit":
    "ಅಕ್ಷರ, ಅಂಕಿ, ಸ್ಥಳ ಮತ್ತು . / - ಮಾತ್ರ ಬಳಸಿ; " +
    "ಅಂಕಿಗಳು ಮಾತ್ರ ಇರಬಾರದು.",
  "wp.offer.err.invalid.sku":
    "ಇಂಗ್ಲಿಷ್ ಅಕ್ಷರ, ಅಂಕಿ ಮತ್ತು . _ / - ಮಾತ್ರ ಬಳಸಿ; " +
    "ಸ್ಥಳ ಬೇಡ.",
  "wp.offer.err.invalid.text":
    "ಅಡಗಿರುವ ಅಥವಾ ವಿಶೇಷ ಅಕ್ಷರಗಳನ್ನು ತೆಗೆಯಿರಿ " +
    "(ಹೆಚ್ಚಾಗಿ ಕಾಪಿ-ಪೇಸ್ಟ್‌ನಿಂದ ಬರುತ್ತವೆ).",
  "wp.offer.err.invalid.batchEnd": "ಆರಂಭ ಸಮಯದ ನಂತರ, ಅದೇ ದಿನ ಮುಗಿಯಬೇಕು.",
  "wp.offer.err.invalid.number": "ಎರಡು ದಶಮಾಂಶಗಳವರೆಗಿನ ಸಂಖ್ಯೆ ಬಳಸಿ.",
  "wp.offer.err.too_short": "ಕನಿಷ್ಠ {min} ಅಕ್ಷರ ಬಳಸಿ.",
  "wp.offer.err.too_long": "ಗರಿಷ್ಠ {max} ಅಕ್ಷರ ಬಳಸಿ.",
  "wp.offer.err.too_many.batches": "ಗರಿಷ್ಠ {max} ಬ್ಯಾಚ್‌ಗಳು.",
  "wp.offer.err.too_many.attributes": "ವಿವರಗಳು ಹೆಚ್ಚಾಗಿವೆ – ಗರಿಷ್ಠ {max}.",
  "wp.offer.err.out_of_range": "ಈ ಸಂಖ್ಯೆ ಮಿತಿಯ ಹೊರಗಿದೆ.",
  "wp.offer.err.out_of_range.amount": "₹0 ಗಿಂತ ಹೆಚ್ಚು ಮತ್ತು ₹1,00,00,000 ವರೆಗೆ ಹಾಕಿ.",
  "wp.offer.err.out_of_range.minHours": "1 ರಿಂದ 24 ಗಂಟೆ ಹಾಕಿ.",
  "wp.offer.err.out_of_range.quantity": "0 ರಿಂದ 10,00,000 ಹಾಕಿ.",
  "wp.offer.err.out_of_range.validUntil": "ಇಂದಿನಿಂದ {date} ವರೆಗಿನ ದಿನಾಂಕ ಆರಿಸಿ.",
  "wp.offer.err.link_not_allowed": "ಲಿಂಕ್ ತೆಗೆಯಿರಿ – ಇಲ್ಲಿ ಲಿಂಕ್ ಬಳಸುವಂತಿಲ್ಲ.",
  "wp.offer.err.contact_details_not_allowed":
    "ಫೋನ್ ಸಂಖ್ಯೆ ಅಥವಾ ಇಮೇಲ್ ತೆಗೆಯಿರಿ – ಇಲ್ಲಿ " +
    "ಸಂಪರ್ಕ ವಿವರ ಬಳಸುವಂತಿಲ್ಲ.",
  "wp.offer.err.read_only": "ಇದನ್ನು ಇಲ್ಲಿ ಬದಲಿಸಲು ಆಗುವುದಿಲ್ಲ.",
  "wp.offer.err.outdated":
    "ಈ ಪುಟದಲ್ಲಿ ಏನೋ ಹಳೆಯದಾಗಿದೆ. ಪುಟವನ್ನು " +
    "ಮತ್ತೆ ತೆರೆದು ಪ್ರಯತ್ನಿಸಿ.",
  "wp.offer.err.unknown_attribute":
    "ಈ ವರ್ಗದಲ್ಲಿ ಈ ವಿವರ ಇನ್ನು ಇಲ್ಲ. ಪುಟವನ್ನು " +
    "ಮತ್ತೆ ತೆರೆದು ಪ್ರಯತ್ನಿಸಿ.",
  "wp.offer.err.kind_not_allowed":
    "ಈ ವರ್ಗ ಇನ್ನು ಈ ಬಗೆಯನ್ನು ತೆಗೆದುಕೊಳ್ಳುವುದಿಲ್ಲ. " +
    "ಪುಟವನ್ನು ಮತ್ತೆ ತೆರೆದು ಮತ್ತೆ ಆರಿಸಿ.",
  "wp.offer.err.stock_not_tracked":
    "ಈ ವರ್ಗದಲ್ಲಿ ಸ್ಟಾಕ್ ಕೇಳುವುದಿಲ್ಲ. ಸ್ಟಾಕ್ " +
    "ತೆರವುಗೊಳಿಸಿ ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ.",
  "wp.offer.err.stock_not_applicable_to_service": "ಸೇವೆಗೆ ಸ್ಟಾಕ್ ಇರುವುದಿಲ್ಲ.",
  "wp.offer.err.batches_not_allowed": "ಈ ವರ್ಗ ತರಗತಿ ಬ್ಯಾಚ್‌ಗಳನ್ನು ತೆಗೆದುಕೊಳ್ಳುವುದಿಲ್ಲ.",
  "wp.offer.err.required_for_price_type": "ಬೆಲೆ ಹಾಕಿ.",
  "wp.offer.err.required_for_price_type.rent":
    englishOfferErrors["wp.offer.err.required_for_price_type.rent"],
  "wp.offer.err.range_requires_starting_at": "“ಇಲ್ಲಿಯವರೆಗೆ” ಆರಂಭಿಕ ಬೆಲೆಯೊಂದಿಗೆ ಮಾತ್ರ.",
  "wp.offer.err.range_not_above_amount": "“ಇಲ್ಲಿಯವರೆಗೆ” ಆರಂಭಿಕ ಬೆಲೆಗಿಂತ ಹೆಚ್ಚಿರಲಿ.",
  "wp.offer.err.unit_not_allowed":
    "ಈ ರೀತಿಯ ಬೆಲೆಗೆ ಘಟಕ ಬೇಡ: ಗಂಟೆಗೆ ಬೆಲೆ ಯಾವಾಗಲೂ " +
    "ಗಂಟೆಗೆ, “ಬೆಲೆಗೆ ವಿಚಾರಿಸಿ” ಗೆ ಘಟಕವಿಲ್ಲ.",
  "wp.offer.err.min_hours_hourly_only": "ಕನಿಷ್ಠ ಗಂಟೆಗಳು ಗಂಟೆಗೆ ಬೆಲೆಯೊಂದಿಗೆ ಮಾತ್ರ.",
  "wp.offer.err.mrp_products_only": "ಎಂಆರ್‌ಪಿ ಉತ್ಪನ್ನಗಳಿಗೆ ಮಾತ್ರ.",
  "wp.offer.err.mrp_below_amount": "ಎಂಆರ್‌ಪಿ ನಿಮ್ಮ ಬೆಲೆಗಿಂತ ಕಡಿಮೆ ಇರಬಾರದು.",
  "wp.offer.err.price_forbidden_for_quote":
    "“ಬೆಲೆಗೆ ವಿಚಾರಿಸಿ” ಯಲ್ಲಿ ಮೊತ್ತ ಇರುವುದಿಲ್ಲ – " +
    "ಅದನ್ನು ತೆರವುಗೊಳಿಸಿ.",
  "wp.offer.err.not_available": "ಇದು ಇನ್ನೂ ಲಭ್ಯವಿಲ್ಲ.",
  "wp.offer.err.conflict.sku": "ಈ ಶಾಖೆಯ ಇನ್ನೊಂದು ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆಗೆ ಈ SKU ಇದೆ.",
  "wp.offer.err.conflict.catalogItemId":
    "ಈ ಶಾಖೆಯಲ್ಲಿ ಇದು ಈಗಾಗಲೇ ಇದೆ – ಅದೇ ಹೆಸರು, ಬ್ರ್ಯಾಂಡ್, " +
    "ಮಾಡೆಲ್ ಮತ್ತು ವಿವರಗಳೊಂದಿಗೆ. ಇವುಗಳಲ್ಲಿ ಒಂದನ್ನು " +
    "ಬದಲಿಸಿ, ಅಥವಾ ನಿಮ್ಮ ಪಟ್ಟಿಯಲ್ಲಿ ಹುಡುಕಿ.",
  "wp.offer.err.needs_area_only":
    "ಮಹಿಳಾ ಪಿಜಿಯ ವಿಳಾಸವನ್ನು ಎಂದೂ ತೋರಿಸುವುದಿಲ್ಲ. " +
    "ಪ್ರದೇಶ ಮಾತ್ರ ತೋರಿಸುವ ಶಾಖೆ ಸೇರಿಸಿ, " +
    "ಈ ಕೋಣೆಯನ್ನು ಅಲ್ಲಿ ಸೇರಿಸಿ.",
  "wp.offer.err.fallback":
    "ಇದನ್ನು ಉಳಿಸಲು ಆಗಲಿಲ್ಲ. ನೋಡಿ, " +
    "ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ.",
};
