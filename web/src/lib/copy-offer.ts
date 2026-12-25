// The offer editor's form (ST-053 slice e2; SCR-WP-10; design §41.9, §41.10), as `wp.offer.*`.
// The words are the UX review's (§41.9); the Kannada are drafts under DEC-031 until a fluent
// reader confirms them (ST-106). Stock words are the list's (`wp.catalog.stock.*`, DEC-065), and
// price words the customer site's (`trust.*`, D-E17).

import { BRAND_NAME } from "./brand";

export const englishOffer = {
  "wp.offer.new.title": "Add a product or service",
  "wp.offer.new.pageTitle": `Add a product or service – {branch} – {business} – ${BRAND_NAME}`,
  "wp.offer.new.unverified": "Until your business is verified, you can't add products or services.",
  "wp.offer.new.notManaged":
    `Your business isn't managed by its owner on ${BRAND_NAME} right now, so products and ` +
    "services " +
    "can't be added.",
  "wp.offer.new.noRole": "You can see this branch's products and services, but not add them.",
  "wp.offer.category.legend": "Category",
  "wp.offer.category.hint": "Choose the most specific category that fits. Customers find it there.",
  "wp.offer.category.search": "Search categories",
  "wp.offer.category.find": "Search",
  "wp.offer.category.yours": "Your business's categories",
  "wp.offer.category.others": "Other categories",
  "wp.offer.category.none": "No category matches. Try other words.",
  "wp.offer.category.failed": "We couldn't load categories. Try again.",
  "wp.offer.category.choose": "Choose {category}",
  "wp.offer.category.parent": "{category} has more specific categories. Choose one of them.",
  "wp.offer.category.open": "See categories in {category}",
  "wp.offer.category.up": "Back to {category}",
  "wp.offer.category.top": "Back to all categories",
  "wp.offer.category.chosen": "Category: {path}",
  "wp.offer.category.change": "Change category",
  "wp.offer.category.readFailed": "We couldn't load this category's details. Try again.",
  "wp.offer.category.gone": "This category is no longer available. Choose another.",
  "wp.offer.category.directoryOnly":
    "This category lists businesses only – products and services can't be added in it. Choose " +
    "another category.",
  "wp.offer.category.restricted":
    "We don't take products or services in this category yet. Choose another category.",
  "wp.offer.category.noPriceProduct":
    "This category doesn't take products with a price. Choose another category.",
  "wp.offer.category.noPriceService":
    "This category doesn't take services with a price. Choose another category.",
  "wp.offer.category.cleared":
    "Changed to {category}. These no longer apply and were cleared: {fields}.",
  "wp.offer.cleared.kind": "product or service",
  "wp.offer.cleared.priceType": "how you charge",
  "wp.offer.cleared.maxAmount": "the upper price",
  "wp.offer.cleared.unit": "what the price is for",
  "wp.offer.cleared.mrp": "MRP",
  "wp.offer.cleared.stock": "stock",
  "wp.offer.cleared.batches": "class batches",
  "wp.offer.cleared.brand": "brand and model",
  "wp.offer.cleared.details": "{count, plural, one {1 detail} other {# details}}",
  "wp.offer.category.attrSkipped":
    "{count, plural, one {One detail of this category} other {# details of this category}} " +
    "can't be filled in here yet.",
  "wp.offer.kind.legend": "Is this a product or a service?",
  "wp.offer.kind.PRODUCT": "A product – something you sell",
  "wp.offer.kind.SERVICE": "A service – work you do for customers",
  "wp.offer.kind.hint": "You can't change this after saving.",
  "wp.offer.price.legend": "Price",
  "wp.offer.price.type": "How do you charge?",
  "wp.offer.price.type.FIXED": "Fixed price",
  "wp.offer.price.type.FIXED.hint": "One price, e.g. ₹2,499",
  "wp.offer.price.type.STARTING_AT": "Starting price",
  "wp.offer.price.type.STARTING_AT.hint":
    "The lowest price; the final price depends on the job or the choice",
  "wp.offer.price.type.HOURLY": "Per hour",
  "wp.offer.price.type.HOURLY.hint": "Always per hour, with no other unit",
  "wp.offer.price.type.QUOTE": "Price on enquiry",
  "wp.offer.price.type.QUOTE.hint": "No amount is shown. Customers contact you for the price.",
  "wp.offer.price.amount": "Price (₹)",
  "wp.offer.price.amountFrom": "Starting from (₹)",
  "wp.offer.price.amountHourly": "Price per hour (₹)",
  "wp.offer.price.amountHint":
    "Up to two decimals, e.g. 1,499 or 1499.50. Kannada digits are fine.",
  "wp.offer.price.max": "Up to (₹, optional)",
  "wp.offer.price.maxHint": "More than the starting price. Customers see ₹299–₹999.",
  "wp.offer.price.unit": "Per (optional)",
  "wp.offer.price.unitHint":
    "What the price is for, e.g. kg, month, visit. Leave empty for a single price.",
  "wp.offer.price.unitKn": "Per, in Kannada (optional)",
  "wp.offer.price.unitKnHint": "Shown on Kannada pages, e.g. ಕೆಜಿ, ತಿಂಗಳು",
  "wp.offer.price.minHours": "Minimum hours (optional)",
  "wp.offer.price.minHoursHint": "1 to 24",
  "wp.offer.price.mrp": "MRP (₹, optional)",
  "wp.offer.price.mrpHint": "The price printed on the pack; not below your price",
  "wp.offer.price.preview": "Customers will see: {price}",
  "wp.offer.price.confirms": "Saving confirms this price as correct today.",
  "wp.offer.stock.legend": "Stock",
  "wp.offer.stock.status": "Stock now",
  "wp.offer.stock.hint": "Needed to publish. Saving confirms it as correct today.",
  "wp.offer.stock.quantity": "How many (optional)",
  "wp.offer.stock.quantityHint":
    "0 to 10,00,000. Customers never see the number; the people who manage this branch's " +
    "products do.",
  "wp.offer.stock.notTracked": "This category doesn't ask for stock.",
  "wp.offer.batches.legend": "Class batches (optional)",
  "wp.offer.batches.info": "Information only – customers can't book.",
  "wp.offer.batches.full": "You've added {max} batches, the most allowed.",
  "wp.offer.batch.legend": "Batch {n}",
  "wp.offer.batch.add": "Add a batch",
  "wp.offer.batch.remove": "Remove batch {n}",
  "wp.offer.batch.removed": "Batch {n} removed.",
  "wp.offer.batch.days": "Days",
  "wp.offer.batch.start": "Starts at",
  "wp.offer.batch.end": "Ends at",
  "wp.offer.batch.ageGroup": "Age group (optional)",
  "wp.offer.batch.level": "Level (optional)",
  "wp.offer.batch.note": "Note (optional)",
  "wp.offer.batch.noteHint": "Up to 100 characters, e.g. Bring your own mat",
  "wp.offer.age.UNDER_5": "Under 5",
  "wp.offer.age.AGE_5_TO_12": "5 to 12 years",
  "wp.offer.age.AGE_13_TO_17": "13 to 17 years",
  "wp.offer.age.ADULTS": "Adults",
  "wp.offer.age.ALL_AGES": "All ages",
  "wp.offer.level.BEGINNER": "Beginner",
  "wp.offer.level.INTERMEDIATE": "Intermediate",
  "wp.offer.level.ADVANCED": "Advanced",
  "wp.offer.level.ALL_LEVELS": "All levels",
  "wp.offer.attrs.legend": "Details",
  "wp.offer.attrs.identity": "What makes it this product",
  "wp.offer.attrs.identityService": "What makes it this service",
  "wp.offer.attrs.identityHint":
    "The name, brand, model and these details decide which product it is.",
  "wp.offer.field.required": "Required",
  "wp.offer.field.optional": "optional",
  "wp.offer.attr.yes": "Yes",
  "wp.offer.attr.no": "No",
  "wp.offer.attr.notSaid": "Not said",
  "wp.offer.attr.choose": "Choose",
  "wp.offer.attr.withUnit": "{label} ({unit})",
  "wp.offer.stock.choose": "Choose stock",
  "wp.offer.attr.numberHint": "Up to two decimals",
  "wp.offer.attr.textHint": "Up to 100 characters",
  "wp.offer.name": "Name",
  "wp.offer.nameHint": "As customers would search for it, e.g. Usha ceiling fan 1200 mm",
  "wp.offer.nameKn": "Name in Kannada (optional)",
  "wp.offer.nameKnHint": "Shown on Kannada pages",
  "wp.offer.brand": "Brand (optional)",
  "wp.offer.model": "Model (optional)",
  "wp.offer.description": "Description (optional)",
  "wp.offer.descriptionKn": "Description in Kannada (optional)",
  "wp.offer.counter": "{count} of {max} characters",
  "wp.offer.more.legend": "More",
  "wp.offer.sku": "SKU – your own code (optional)",
  "wp.offer.skuHint":
    "English letters, digits and . _ / - only. Customers never see this; the people who manage " +
    "this branch's products do.",
  "wp.offer.validUntil": "Valid until (optional)",
  "wp.offer.validUntilHint":
    "Up to one year from today. After this day customers don't see it. Leave empty for no end " +
    "date.",
  "wp.offer.validUntilChosen": "Once published, customers see it until the end of {date}.",
  "wp.offer.hint.noContacts": "No phone numbers, emails or links.",
  "wp.offer.hint.noContactsDescription":
    "No phone numbers, emails or links, including chat or call links.",
  "wp.offer.hint.homeAddress": "Don't type your home address: customers see this.",
} as const;

export type OfferCopyKey = keyof typeof englishOffer;

// Prettier counts Kannada's vowel signs as no width, so it joins lines that are over 100 characters
// (CS-31) back into one; this table is wrapped by hand.
// prettier-ignore
export const kannadaOffer: Record<OfferCopyKey, string> = {
  "wp.offer.new.title": "ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆ ಸೇರಿಸಿ",
  "wp.offer.new.pageTitle": `ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆ ಸೇರಿಸಿ – {branch} – {business} – ${BRAND_NAME}`,
  "wp.offer.new.unverified":
    "ನಿಮ್ಮ ವ್ಯಾಪಾರ ಪರಿಶೀಲನೆಯಾಗುವವರೆಗೆ " +
    "ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆಗಳನ್ನು ಸೇರಿಸಲು ಆಗುವುದಿಲ್ಲ.",
  "wp.offer.new.notManaged":
    `ನಿಮ್ಮ ವ್ಯಾಪಾರವನ್ನು ಈಗ ${BRAND_NAME} ನಲ್ಲಿ ಅದರ ಮಾಲೀಕರು ` +
    "ನಿರ್ವಹಿಸುತ್ತಿಲ್ಲ, ಹಾಗಾಗಿ ಉತ್ಪನ್ನ ಅಥವಾ " +
    "ಸೇವೆಗಳನ್ನು ಸೇರಿಸಲು ಆಗುವುದಿಲ್ಲ.",
  "wp.offer.new.noRole":
    "ಈ ಶಾಖೆಯ ಉತ್ಪನ್ನ ಮತ್ತು ಸೇವೆಗಳನ್ನು ನೀವು " +
    "ನೋಡಬಹುದು, ಆದರೆ ಸೇರಿಸಲು ಆಗುವುದಿಲ್ಲ.",
  "wp.offer.category.legend": "ವರ್ಗ",
  "wp.offer.category.hint":
    "ಹೊಂದುವ ಅತ್ಯಂತ ನಿರ್ದಿಷ್ಟ ವರ್ಗವನ್ನು ಆರಿಸಿ. " +
    "ಗ್ರಾಹಕರು ಅದನ್ನು ಅಲ್ಲಿ ಹುಡುಕುತ್ತಾರೆ.",
  "wp.offer.category.search": "ವರ್ಗಗಳನ್ನು ಹುಡುಕಿ",
  "wp.offer.category.find": "ಹುಡುಕಿ",
  "wp.offer.category.yours": "ನಿಮ್ಮ ವ್ಯಾಪಾರದ ವರ್ಗಗಳು",
  "wp.offer.category.others": "ಇತರ ವರ್ಗಗಳು",
  "wp.offer.category.none": "ಯಾವ ವರ್ಗವೂ ಹೊಂದುತ್ತಿಲ್ಲ. ಬೇರೆ ಪದಗಳಿಂದ ಹುಡುಕಿ.",
  "wp.offer.category.failed": "ವರ್ಗಗಳನ್ನು ತರಲಾಗಲಿಲ್ಲ. ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ.",
  "wp.offer.category.choose": "{category} ಆರಿಸಿ",
  "wp.offer.category.parent":
    "{category} ಒಳಗೆ ಇನ್ನಷ್ಟು ನಿರ್ದಿಷ್ಟ ವರ್ಗಗಳಿವೆ. " +
    "ಅವುಗಳಲ್ಲಿ ಒಂದನ್ನು ಆರಿಸಿ.",
  "wp.offer.category.open": "{category} ಒಳಗಿನ ವರ್ಗಗಳನ್ನು ನೋಡಿ",
  "wp.offer.category.up": "{category}ಗೆ ಹಿಂತಿರುಗಿ",
  "wp.offer.category.top": "ಎಲ್ಲಾ ವರ್ಗಗಳಿಗೆ ಹಿಂತಿರುಗಿ",
  "wp.offer.category.chosen": "ವರ್ಗ: {path}",
  "wp.offer.category.change": "ವರ್ಗ ಬದಲಿಸಿ",
  "wp.offer.category.readFailed":
    "ಈ ವರ್ಗದ ವಿವರಗಳನ್ನು ತರಲಾಗಲಿಲ್ಲ. " +
    "ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ.",
  "wp.offer.category.gone": "ಈ ವರ್ಗ ಇನ್ನು ಲಭ್ಯವಿಲ್ಲ. ಬೇರೆಯದನ್ನು ಆರಿಸಿ.",
  "wp.offer.category.directoryOnly":
    "ಈ ವರ್ಗದಲ್ಲಿ ವ್ಯಾಪಾರಗಳನ್ನು ಮಾತ್ರ ಪಟ್ಟಿ ಮಾಡಲಾಗುತ್ತದೆ – " +
    "ಇಲ್ಲಿ ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆ ಸೇರಿಸಲು ಆಗುವುದಿಲ್ಲ. " +
    "ಬೇರೆ ವರ್ಗ ಆರಿಸಿ.",
  "wp.offer.category.restricted":
    "ಈ ವರ್ಗದಲ್ಲಿ ನಾವು ಇನ್ನೂ ಉತ್ಪನ್ನ ಅಥವಾ " +
    "ಸೇವೆಗಳನ್ನು ತೆಗೆದುಕೊಳ್ಳುತ್ತಿಲ್ಲ. ಬೇರೆ ವರ್ಗ ಆರಿಸಿ.",
  "wp.offer.category.noPriceProduct":
    "ಈ ವರ್ಗ ಬೆಲೆಯಿರುವ ಉತ್ಪನ್ನಗಳನ್ನು " +
    "ತೆಗೆದುಕೊಳ್ಳುವುದಿಲ್ಲ. ಬೇರೆ ವರ್ಗ ಆರಿಸಿ.",
  "wp.offer.category.noPriceService":
    "ಈ ವರ್ಗ ಬೆಲೆಯಿರುವ ಸೇವೆಗಳನ್ನು " +
    "ತೆಗೆದುಕೊಳ್ಳುವುದಿಲ್ಲ. ಬೇರೆ ವರ್ಗ ಆರಿಸಿ.",
  "wp.offer.category.cleared":
    "{category}ಗೆ ಬದಲಿಸಲಾಗಿದೆ. ಇವು ಇನ್ನು ಅನ್ವಯಿಸುವುದಿಲ್ಲ, " +
    "ಹಾಗಾಗಿ ತೆರವುಗೊಳಿಸಲಾಗಿದೆ: {fields}.",
  "wp.offer.cleared.kind": "ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆ",
  "wp.offer.cleared.priceType": "ಬೆಲೆಯ ರೀತಿ",
  "wp.offer.cleared.maxAmount": "ಗರಿಷ್ಠ ಬೆಲೆ",
  "wp.offer.cleared.unit": "ಬೆಲೆಯ ಘಟಕ",
  "wp.offer.cleared.mrp": "ಎಂಆರ್‌ಪಿ",
  "wp.offer.cleared.stock": "ಸ್ಟಾಕ್",
  "wp.offer.cleared.batches": "ತರಗತಿ ಬ್ಯಾಚ್‌ಗಳು",
  "wp.offer.cleared.brand": "ಬ್ರ್ಯಾಂಡ್ ಮತ್ತು ಮಾಡೆಲ್",
  "wp.offer.cleared.details": "{count} ವಿವರ(ಗಳು)",
  "wp.offer.category.attrSkipped":
    "ಈ ವರ್ಗದ {count} ವಿವರವನ್ನು ಇನ್ನೂ " +
    "ಇಲ್ಲಿ ತುಂಬಲು ಆಗುವುದಿಲ್ಲ.",
  "wp.offer.kind.legend": "ಇದು ಉತ್ಪನ್ನವೇ ಅಥವಾ ಸೇವೆಯೇ?",
  "wp.offer.kind.PRODUCT": "ಉತ್ಪನ್ನ – ನೀವು ಮಾರುವ ವಸ್ತು",
  "wp.offer.kind.SERVICE": "ಸೇವೆ – ಗ್ರಾಹಕರಿಗಾಗಿ ನೀವು ಮಾಡುವ ಕೆಲಸ",
  "wp.offer.kind.hint": "ಉಳಿಸಿದ ನಂತರ ಇದನ್ನು ಬದಲಿಸಲು ಆಗುವುದಿಲ್ಲ.",
  "wp.offer.price.legend": "ಬೆಲೆ",
  "wp.offer.price.type": "ನೀವು ಹೇಗೆ ಬೆಲೆ ಹಾಕುತ್ತೀರಿ?",
  "wp.offer.price.type.FIXED": "ನಿಗದಿತ ಬೆಲೆ",
  "wp.offer.price.type.FIXED.hint": "ಒಂದೇ ಬೆಲೆ, ಉದಾ: ₹2,499",
  "wp.offer.price.type.STARTING_AT": "ಆರಂಭಿಕ ಬೆಲೆ",
  "wp.offer.price.type.STARTING_AT.hint":
    "ಕನಿಷ್ಠ ಬೆಲೆ; ಅಂತಿಮ ಬೆಲೆ ಕೆಲಸ ಅಥವಾ " +
    "ಆಯ್ಕೆಯ ಮೇಲೆ ಬದಲಾಗುತ್ತದೆ",
  "wp.offer.price.type.HOURLY": "ಗಂಟೆಗೆ",
  "wp.offer.price.type.HOURLY.hint": "ಯಾವಾಗಲೂ ಗಂಟೆಗೆ, ಬೇರೆ ಘಟಕವಿಲ್ಲ",
  "wp.offer.price.type.QUOTE": "ಬೆಲೆಗೆ ವಿಚಾರಿಸಿ",
  "wp.offer.price.type.QUOTE.hint":
    "ಯಾವುದೇ ಮೊತ್ತ ತೋರಿಸುವುದಿಲ್ಲ. ಬೆಲೆಗಾಗಿ " +
    "ಗ್ರಾಹಕರು ನಿಮ್ಮನ್ನು ಸಂಪರ್ಕಿಸುತ್ತಾರೆ.",
  "wp.offer.price.amount": "ಬೆಲೆ (₹)",
  "wp.offer.price.amountFrom": "ಇಲ್ಲಿಂದ ಆರಂಭ (₹)",
  "wp.offer.price.amountHourly": "ಗಂಟೆಗೆ ಬೆಲೆ (₹)",
  "wp.offer.price.amountHint":
    "ಎರಡು ದಶಮಾಂಶಗಳವರೆಗೆ, ಉದಾ: 1,499 ಅಥವಾ 1499.50. " +
    "ಕನ್ನಡ ಅಂಕಿಗಳೂ ಸರಿ.",
  "wp.offer.price.max": "ಇಲ್ಲಿಯವರೆಗೆ (₹, ಐಚ್ಛಿಕ)",
  "wp.offer.price.maxHint":
    "ಆರಂಭಿಕ ಬೆಲೆಗಿಂತ ಹೆಚ್ಚು. ಗ್ರಾಹಕರಿಗೆ " +
    "₹299–₹999 ಎಂದು ಕಾಣುತ್ತದೆ.",
  "wp.offer.price.unit": "ಪ್ರತಿ, ಇಂಗ್ಲಿಷ್‌ನಲ್ಲಿ (ಐಚ್ಛಿಕ)",
  "wp.offer.price.unitHint":
    "ಬೆಲೆ ಯಾವುದಕ್ಕೆ, ಇಂಗ್ಲಿಷ್‌ನಲ್ಲಿ, ಉದಾ: kg, month, visit. " +
    "ಒಂದೇ ಬೆಲೆಯಾದರೆ ಖಾಲಿ ಬಿಡಿ.",
  "wp.offer.price.unitKn": "ಪ್ರತಿ, ಕನ್ನಡದಲ್ಲಿ (ಐಚ್ಛಿಕ)",
  "wp.offer.price.unitKnHint": "ಕನ್ನಡ ಪುಟಗಳಲ್ಲಿ ತೋರಿಸಲಾಗುತ್ತದೆ, ಉದಾ: ಕೆಜಿ, ತಿಂಗಳು",
  "wp.offer.price.minHours": "ಕನಿಷ್ಠ ಗಂಟೆಗಳು (ಐಚ್ಛಿಕ)",
  "wp.offer.price.minHoursHint": "1 ರಿಂದ 24",
  "wp.offer.price.mrp": "ಎಂಆರ್‌ಪಿ (₹, ಐಚ್ಛಿಕ)",
  "wp.offer.price.mrpHint":
    "ಪೊಟ್ಟಣದ ಮೇಲೆ ಮುದ್ರಿಸಿದ ಬೆಲೆ; ನಿಮ್ಮ " +
    "ಬೆಲೆಗಿಂತ ಕಡಿಮೆ ಇರಬಾರದು",
  "wp.offer.price.preview": "ಗ್ರಾಹಕರಿಗೆ ಹೀಗೆ ಕಾಣುತ್ತದೆ: {price}",
  "wp.offer.price.confirms":
    "ಉಳಿಸುವುದರಿಂದ ಈ ಬೆಲೆ ಇಂದಿಗೆ ಸರಿಯಿದೆ " +
    "ಎಂದು ದೃಢೀಕರಿಸಲಾಗುತ್ತದೆ.",
  "wp.offer.stock.legend": "ಸ್ಟಾಕ್",
  "wp.offer.stock.status": "ಈಗಿನ ಸ್ಟಾಕ್",
  "wp.offer.stock.hint":
    "ಪ್ರಕಟಿಸಲು ಇದು ಬೇಕು. ಉಳಿಸುವುದರಿಂದ ಇದು " +
    "ಇಂದಿಗೆ ಸರಿಯಿದೆ ಎಂದು ದೃಢೀಕರಿಸಲಾಗುತ್ತದೆ.",
  "wp.offer.stock.quantity": "ಎಷ್ಟು ಇವೆ (ಐಚ್ಛಿಕ)",
  "wp.offer.stock.quantityHint":
    "0 ರಿಂದ 10,00,000. ಗ್ರಾಹಕರಿಗೆ ಈ ಸಂಖ್ಯೆ ಎಂದೂ " +
    "ಕಾಣುವುದಿಲ್ಲ; ಈ ಶಾಖೆಯ ಉತ್ಪನ್ನಗಳನ್ನು " +
    "ನಿರ್ವಹಿಸುವವರಿಗೆ ಕಾಣುತ್ತದೆ.",
  "wp.offer.stock.notTracked": "ಈ ವರ್ಗದಲ್ಲಿ ಸ್ಟಾಕ್ ಕೇಳುವುದಿಲ್ಲ.",
  "wp.offer.batches.legend": "ತರಗತಿ ಬ್ಯಾಚ್‌ಗಳು (ಐಚ್ಛಿಕ)",
  "wp.offer.batches.info":
    "ಮಾಹಿತಿಗಾಗಿ ಮಾತ್ರ – ಗ್ರಾಹಕರು " +
    "ಬುಕ್ ಮಾಡಲು ಆಗುವುದಿಲ್ಲ.",
  "wp.offer.batches.full": "ನೀವು {max} ಬ್ಯಾಚ್‌ಗಳನ್ನು ಸೇರಿಸಿದ್ದೀರಿ, ಇದೇ ಗರಿಷ್ಠ.",
  "wp.offer.batch.legend": "ಬ್ಯಾಚ್ {n}",
  "wp.offer.batch.add": "ಬ್ಯಾಚ್ ಸೇರಿಸಿ",
  "wp.offer.batch.remove": "ಬ್ಯಾಚ್ {n} ತೆಗೆದುಹಾಕಿ",
  "wp.offer.batch.removed": "ಬ್ಯಾಚ್ {n} ತೆಗೆದುಹಾಕಲಾಗಿದೆ.",
  "wp.offer.batch.days": "ದಿನಗಳು",
  "wp.offer.batch.start": "ಆರಂಭ ಸಮಯ",
  "wp.offer.batch.end": "ಮುಕ್ತಾಯ ಸಮಯ",
  "wp.offer.batch.ageGroup": "ವಯೋಮಾನ (ಐಚ್ಛಿಕ)",
  "wp.offer.batch.level": "ಹಂತ (ಐಚ್ಛಿಕ)",
  "wp.offer.batch.note": "ಟಿಪ್ಪಣಿ (ಐಚ್ಛಿಕ)",
  "wp.offer.batch.noteHint": "100 ಅಕ್ಷರಗಳವರೆಗೆ, ಉದಾ: ನಿಮ್ಮ ಮ್ಯಾಟ್ ತನ್ನಿ",
  "wp.offer.age.UNDER_5": "5 ವರ್ಷದೊಳಗೆ",
  "wp.offer.age.AGE_5_TO_12": "5 ರಿಂದ 12 ವರ್ಷ",
  "wp.offer.age.AGE_13_TO_17": "13 ರಿಂದ 17 ವರ್ಷ",
  "wp.offer.age.ADULTS": "ವಯಸ್ಕರು",
  "wp.offer.age.ALL_AGES": "ಎಲ್ಲಾ ವಯಸ್ಸಿನವರು",
  "wp.offer.level.BEGINNER": "ಆರಂಭಿಕ",
  "wp.offer.level.INTERMEDIATE": "ಮಧ್ಯಮ",
  "wp.offer.level.ADVANCED": "ಮುಂದುವರಿದ",
  "wp.offer.level.ALL_LEVELS": "ಎಲ್ಲಾ ಹಂತಗಳು",
  "wp.offer.attrs.legend": "ವಿವರಗಳು",
  "wp.offer.attrs.identity": "ಇದು ಯಾವ ಉತ್ಪನ್ನ ಎಂದು ತಿಳಿಸುವ ವಿವರಗಳು",
  "wp.offer.attrs.identityService": "ಇದು ಯಾವ ಸೇವೆ ಎಂದು ತಿಳಿಸುವ ವಿವರಗಳು",
  "wp.offer.attrs.identityHint":
    "ಹೆಸರು, ಬ್ರ್ಯಾಂಡ್, ಮಾಡೆಲ್ ಮತ್ತು ಈ ವಿವರಗಳು " +
    "ಇದು ಯಾವ ಉತ್ಪನ್ನ ಎಂದು ನಿರ್ಧರಿಸುತ್ತವೆ.",
  "wp.offer.field.required": "ಅಗತ್ಯ",
  "wp.offer.field.optional": "ಐಚ್ಛಿಕ",
  "wp.offer.attr.yes": "ಹೌದು",
  "wp.offer.attr.no": "ಇಲ್ಲ",
  "wp.offer.attr.notSaid": "ಹೇಳಿಲ್ಲ",
  "wp.offer.attr.choose": "ಆರಿಸಿ",
  "wp.offer.attr.withUnit": "{label} ({unit})",
  "wp.offer.stock.choose": "ಸ್ಟಾಕ್ ಆರಿಸಿ",
  "wp.offer.attr.numberHint": "ಎರಡು ದಶಮಾಂಶಗಳವರೆಗೆ",
  "wp.offer.attr.textHint": "100 ಅಕ್ಷರಗಳವರೆಗೆ",
  "wp.offer.name": "ಹೆಸರು",
  "wp.offer.nameHint": "ಗ್ರಾಹಕರು ಹುಡುಕುವಂತೆ, ಉದಾ: Usha ಸೀಲಿಂಗ್ ಫ್ಯಾನ್ 1200 mm",
  "wp.offer.nameKn": "ಕನ್ನಡದಲ್ಲಿ ಹೆಸರು (ಐಚ್ಛಿಕ)",
  "wp.offer.nameKnHint": "ಕನ್ನಡ ಪುಟಗಳಲ್ಲಿ ತೋರಿಸಲಾಗುತ್ತದೆ",
  "wp.offer.brand": "ಬ್ರ್ಯಾಂಡ್ (ಐಚ್ಛಿಕ)",
  "wp.offer.model": "ಮಾಡೆಲ್ (ಐಚ್ಛಿಕ)",
  "wp.offer.description": "ವಿವರಣೆ (ಐಚ್ಛಿಕ)",
  "wp.offer.descriptionKn": "ಕನ್ನಡದಲ್ಲಿ ವಿವರಣೆ (ಐಚ್ಛಿಕ)",
  "wp.offer.counter": "{max} ರಲ್ಲಿ {count} ಅಕ್ಷರ",
  "wp.offer.more.legend": "ಇನ್ನಷ್ಟು",
  "wp.offer.sku": "SKU – ನಿಮ್ಮದೇ ಕೋಡ್ (ಐಚ್ಛಿಕ)",
  "wp.offer.skuHint":
    "ಇಂಗ್ಲಿಷ್ ಅಕ್ಷರ, ಅಂಕಿ ಮತ್ತು . _ / - ಮಾತ್ರ. ಗ್ರಾಹಕರಿಗೆ " +
    "ಇದು ಎಂದೂ ಕಾಣುವುದಿಲ್ಲ; ಈ ಶಾಖೆಯ ಉತ್ಪನ್ನಗಳನ್ನು " +
    "ನಿರ್ವಹಿಸುವವರಿಗೆ ಕಾಣುತ್ತದೆ.",
  "wp.offer.validUntil": "ಈ ದಿನಾಂಕದವರೆಗೆ ಮಾನ್ಯ (ಐಚ್ಛಿಕ)",
  "wp.offer.validUntilHint":
    "ಇಂದಿನಿಂದ ಒಂದು ವರ್ಷದವರೆಗೆ. ಈ ದಿನದ ನಂತರ " +
    "ಗ್ರಾಹಕರಿಗೆ ಕಾಣುವುದಿಲ್ಲ. ಕೊನೆಯ ದಿನಾಂಕ " +
    "ಬೇಡವಾದರೆ ಖಾಲಿ ಬಿಡಿ.",
  "wp.offer.validUntilChosen":
    "ಪ್ರಕಟಿಸಿದ ನಂತರ, {date} ರ ಕೊನೆಯವರೆಗೆ " +
    "ಗ್ರಾಹಕರಿಗೆ ಕಾಣುತ್ತದೆ.",
  "wp.offer.hint.noContacts": "ಫೋನ್ ಸಂಖ್ಯೆ, ಇಮೇಲ್ ಅಥವಾ ಲಿಂಕ್ ಬೇಡ.",
  "wp.offer.hint.noContactsDescription":
    "ಫೋನ್ ಸಂಖ್ಯೆ, ಇಮೇಲ್ ಅಥವಾ ಲಿಂಕ್ ಬೇಡ – " +
    "ಚಾಟ್ ಅಥವಾ ಕರೆ ಲಿಂಕ್‌ಗಳೂ ಬೇಡ.",
  "wp.offer.hint.homeAddress": "ನಿಮ್ಮ ಮನೆಯ ವಿಳಾಸ ಬರೆಯಬೇಡಿ: ಇದು ಗ್ರಾಹಕರಿಗೆ ಕಾಣುತ್ತದೆ.",
};
