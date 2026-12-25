// A branch's catalog (ST-053 slice e1; SCR-WP-09; design §38.10, UX E-UX3–E-UX5, E-UX14, E-UX15,
// E-UX17), as `wp.catalog.<element>`. Kannada strings are drafts under DEC-031 until a fluent
// reader confirms them (ST-106). Price words are the customer site's `trust.*` (D-E17).

import { BRAND_NAME } from "./brand";

export const englishCatalog = {
  "wp.catalog.title": "Products and services",
  "wp.catalog.pageTitle": `Products and services – {branch} – {business} – ${BRAND_NAME}`,
  "wp.catalog.back": "Back to {branch}",
  "wp.catalog.link": "Products and services",
  "wp.catalog.caption": "Products and services, newest first",
  "wp.catalog.notPublic":
    "Customers can't see this branch yet, so they don't see these either, even when published.",
  "wp.catalog.unmanaged":
    "Until your business is verified, you can only pause or delete these, and customers see " +
    "their prices and stock as not recently confirmed.",
  "wp.catalog.notManaged":
    `Your business isn't managed by its owner on ${BRAND_NAME} right now, so you can only pause ` +
    "or " +
    "delete these, and customers see their prices and stock as not recently confirmed.",
  "wp.catalog.empty": "No products or services here yet.",
  "wp.catalog.addFirst": "Add your first product or service",
  "wp.catalog.add": "Add a product or service",
  "wp.catalog.emptyFiltered": "Nothing here matches these filters.",
  "wp.catalog.clearFilters": "Clear filters",
  "wp.catalog.showMore": "Show more",
  "wp.catalog.moreFailed": "We couldn't load more. Try again.",
  "wp.catalog.backToBranches": "Back to branches",
  "wp.catalog.manage": "Manage this branch's products and services",
  "wp.catalog.catalogOnly":
    "You can manage this branch's products and services; its other details are for its owner and " +
    "managers.",
  "wp.catalog.column.item": "Item",
  "wp.catalog.column.stock": "Stock or service details",
  "wp.catalog.filters": "Filters",
  "wp.catalog.filter.status": "Status",
  "wp.catalog.filter.needs": "Needs confirming",
  "wp.catalog.filter.category": "Category",
  "wp.catalog.filter.stock": "Stock",
  "wp.catalog.filter.any": "Any",
  "wp.catalog.search": "Search by name, brand, model or SKU",
  "wp.catalog.searchGo": "Search",
  "wp.catalog.status.DRAFT": "Draft",
  "wp.catalog.status.PUBLISHED": "Published",
  "wp.catalog.status.PAUSED": "Paused",
  "wp.catalog.status.EXPIRED": "Ended",
  "wp.catalog.status.SUSPENDED": "Suspended",
  "wp.catalog.needs.STALE_PRICE": "Price needs confirming",
  "wp.catalog.needs.STALE_STOCK": "Stock needs confirming",
  "wp.catalog.needs.STALE_DETAILS": "Service details need confirming",
  "wp.catalog.stock.IN_STOCK": "In stock",
  "wp.catalog.stock.LOW_STOCK": "Low stock",
  "wp.catalog.stock.OUT_OF_STOCK": "Out of stock",
  "wp.catalog.stock.ON_ORDER": "More stock on the way",
  "wp.catalog.stock.UNKNOWN": "Not sure",
  "wp.catalog.kind.PRODUCT": "Product",
  "wp.catalog.kind.SERVICE": "Service",
  "wp.catalog.category.gone": "Category no longer available",
  "wp.catalog.price": "Price",
  "wp.catalog.details": "Service details",
  "wp.catalog.fresh.FRESH": "Confirmed {time}",
  "wp.catalog.fresh.AGING": "Confirmed {time} – check it's still right",
  "wp.catalog.fresh.STALE": "Not recently confirmed – customers see it marked so too",
  "wp.catalog.fresh.STALE_STOCK": "Not recently confirmed – customers see “{label}” instead",
  "wp.catalog.fresh.UNKNOWN": "Never confirmed",
  "wp.catalog.fresh.EXPIRED": "Ended on {date} – customers don't see it",
  "wp.catalog.fresh.ended": "Ended – customers don't see it",
  "wp.catalog.lastConfirmedAt": "last confirmed {at}",
  "wp.catalog.justNow": "just now",
  "wp.catalog.priceStillCorrect": "Price still correct",
  "wp.catalog.detailsStillCorrect": "Details still correct",
  "wp.catalog.stockFor": "Stock for {title}",
  "wp.catalog.chooseStock": "Choose stock",
  "wp.catalog.saveStock": "Save stock",
  "wp.catalog.more": "More for {title}",
  "wp.catalog.publish": "Publish",
  "wp.catalog.pause": "Pause",
  "wp.catalog.delete": "Delete",
  "wp.catalog.publishAfterVerification":
    "Drafts can be published once your business's ownership is verified.",
  "wp.catalog.draftsOnly":
    "Until your business's ownership is verified, what you add here stays a draft: customers " +
    "don't see it.",
  "wp.catalog.expired":
    "This has ended. To show it again, set a new end date and confirm its price.",
  "wp.catalog.suspended": "Suspended by our team – it can't be changed or deleted here.",
  "wp.catalog.categoryReadOnly":
    "Its category no longer takes products or services, so it can't be published.",
  "wp.catalog.deleteTitle": "Delete {title}?",
  "wp.catalog.deleteBody": "This can't be undone: it leaves this list for good.",
  "wp.catalog.deleteBodyPause":
    "This can't be undone: customers stop seeing it and it leaves this list. To hide it for now, " +
    "pause it instead.",
  "wp.catalog.keep": "Keep it as it is",
  "wp.catalog.deleteConfirm": "Delete for good",
  "wp.catalog.done.price": "Price confirmed for {title}.",
  "wp.catalog.done.stock": "Stock saved for {title}.",
  "wp.catalog.done.availability": "Availability saved for {title}.",
  "wp.catalog.done.details": "Service details confirmed for {title}.",
  "wp.catalog.done.publish": "{title} is published.",
  "wp.catalog.done.pause": "{title} is paused.",
  "wp.catalog.done.delete": "{title} was deleted.",
  "wp.catalog.saving": "Saving…",
  "wp.catalog.shown": "{count, plural, one {# item shown} other {# items shown}}",
  "wp.catalog.shownMore": "The first {count} shown – Show more lists the rest",
  "wp.catalog.gone": "That item is no longer here.",
  "wp.catalog.changedElsewhere":
    "Someone else changed this – here is the latest. Check it and try again.",
  "wp.catalog.couldntSave": "Couldn't save – try again.",
  "wp.catalog.refused.unmanaged": "Your business must be verified before this can be changed.",
  "wp.catalog.refused.other": "This couldn't be saved. Reload the page and try again.",
  "wp.catalog.blocked": "This can't be published yet:",
  "wp.catalog.check.stock_missing": "Say whether it's in stock.",
  "wp.catalog.check.price_type_not_allowed": "Its category doesn't take this kind of price.",
  "wp.catalog.check.category_not_available": "Its category doesn't take products or services now.",
  "wp.catalog.check.valid_until_passed": "Its end date has passed. Set a new one.",
  "wp.catalog.check.price_not_recently_confirmed": "Confirm its price is still correct first.",
  "wp.catalog.check.owner_required":
    "Drafts can be published once your business's ownership is verified.",
  "wp.catalog.check.other": "Something else needs fixing first.",
} as const;

export type CatalogCopyKey = keyof typeof englishCatalog;

// prettier-ignore
export const kannadaCatalog: Record<CatalogCopyKey, string> = {
  "wp.catalog.title": "ಉತ್ಪನ್ನಗಳು ಮತ್ತು ಸೇವೆಗಳು",
  "wp.catalog.pageTitle": `ಉತ್ಪನ್ನಗಳು ಮತ್ತು ಸೇವೆಗಳು – {branch} – {business} – ${BRAND_NAME}`,
  "wp.catalog.back": "{branch}ಗೆ ಹಿಂತಿರುಗಿ",
  "wp.catalog.link": "ಉತ್ಪನ್ನಗಳು ಮತ್ತು ಸೇವೆಗಳು",
  "wp.catalog.caption": "ಉತ್ಪನ್ನಗಳು ಮತ್ತು ಸೇವೆಗಳು, ಹೊಸದು ಮೊದಲು",
  "wp.catalog.notPublic":
    "ಗ್ರಾಹಕರಿಗೆ ಈ ಶಾಖೆ ಇನ್ನೂ ಕಾಣುವುದಿಲ್ಲ, ಹಾಗಾಗಿ ಪ್ರಕಟಿಸಿದರೂ ಇವುಗಳೂ ಕಾಣುವುದಿಲ್ಲ.",
  "wp.catalog.unmanaged":
    "ನಿಮ್ಮ ವ್ಯಾಪಾರ ಪರಿಶೀಲನೆಯಾಗುವವರೆಗೆ ನೀವು ಇವುಗಳನ್ನು ನಿಲ್ಲಿಸಬಹುದು ಅಥವಾ ಅಳಿಸಬಹುದು ಮಾತ್ರ; ಗ್ರಾಹಕರು " +
    "ಇವುಗಳ ಬೆಲೆ ಮತ್ತು ಸ್ಟಾಕ್ ಅನ್ನು ಇತ್ತೀಚೆಗೆ ದೃಢೀಕರಿಸದವು ಎಂದು ನೋಡುತ್ತಾರೆ.",
  "wp.catalog.notManaged":
    `ನಿಮ್ಮ ವ್ಯಾಪಾರವನ್ನು ಈಗ ${BRAND_NAME} ನಲ್ಲಿ ಅದರ ಮಾಲೀಕರು ನಿರ್ವಹಿಸುತ್ತಿಲ್ಲ, ಹಾಗಾಗಿ ನೀವು ` +
    "ಇವುಗಳನ್ನು " +
    "ನಿಲ್ಲಿಸಬಹುದು ಅಥವಾ ಅಳಿಸಬಹುದು ಮಾತ್ರ; ಗ್ರಾಹಕರು ಇವುಗಳ ಬೆಲೆ ಮತ್ತು ಸ್ಟಾಕ್ ಅನ್ನು ಇತ್ತೀಚೆಗೆ " +
    "ದೃಢೀಕರಿಸದವು ಎಂದು ನೋಡುತ್ತಾರೆ.",
  "wp.catalog.empty": "ಇಲ್ಲಿ ಇನ್ನೂ ಯಾವುದೇ ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆ ಇಲ್ಲ.",
  "wp.catalog.addFirst": "ನಿಮ್ಮ ಮೊದಲ ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆ ಸೇರಿಸಿ",
  "wp.catalog.add": "ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆ ಸೇರಿಸಿ",
  "wp.catalog.emptyFiltered": "ಈ ಫಿಲ್ಟರ್‌ಗಳಿಗೆ ಹೊಂದುವುದು ಇಲ್ಲಿ ಏನೂ ಇಲ್ಲ.",
  "wp.catalog.clearFilters": "ಫಿಲ್ಟರ್‌ಗಳನ್ನು ತೆರವುಗೊಳಿಸಿ",
  "wp.catalog.showMore": "ಇನ್ನಷ್ಟು ತೋರಿಸಿ",
  "wp.catalog.moreFailed": "ಇನ್ನಷ್ಟು ಲೋಡ್ ಮಾಡಲಾಗಲಿಲ್ಲ. ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ.",
  "wp.catalog.backToBranches": "ಶಾಖೆಗಳಿಗೆ ಹಿಂತಿರುಗಿ",
  "wp.catalog.manage": "ಈ ಶಾಖೆಯ ಉತ್ಪನ್ನಗಳು ಮತ್ತು ಸೇವೆಗಳನ್ನು ನಿರ್ವಹಿಸಿ",
  "wp.catalog.catalogOnly":
    "ಈ ಶಾಖೆಯ ಉತ್ಪನ್ನಗಳು ಮತ್ತು ಸೇವೆಗಳನ್ನು ನೀವು ನಿರ್ವಹಿಸಬಹುದು; ಇದರ ಇತರ ವಿವರಗಳು ಅದರ ಮಾಲೀಕರು ಮತ್ತು " +
    "ವ್ಯವಸ್ಥಾಪಕರಿಗೆ.",
  "wp.catalog.column.item": "ವಸ್ತು",
  "wp.catalog.column.stock": "ಸ್ಟಾಕ್ ಅಥವಾ ಸೇವೆಯ ವಿವರಗಳು",
  "wp.catalog.filters": "ಫಿಲ್ಟರ್‌ಗಳು",
  "wp.catalog.filter.status": "ಸ್ಥಿತಿ",
  "wp.catalog.filter.needs": "ದೃಢೀಕರಿಸಬೇಕಾದವು",
  "wp.catalog.filter.category": "ವರ್ಗ",
  "wp.catalog.filter.stock": "ಸ್ಟಾಕ್",
  "wp.catalog.filter.any": "ಯಾವುದಾದರೂ",
  "wp.catalog.search": "ಹೆಸರು, ಬ್ರ್ಯಾಂಡ್, ಮಾಡೆಲ್ ಅಥವಾ SKU ಮೂಲಕ ಹುಡುಕಿ",
  "wp.catalog.searchGo": "ಹುಡುಕಿ",
  "wp.catalog.status.DRAFT": "ಕರಡು",
  "wp.catalog.status.PUBLISHED": "ಪ್ರಕಟಿತ",
  "wp.catalog.status.PAUSED": "ನಿಲ್ಲಿಸಲಾಗಿದೆ",
  "wp.catalog.status.EXPIRED": "ಮುಗಿದಿದೆ",
  "wp.catalog.status.SUSPENDED": "ತಡೆಹಿಡಿಯಲಾಗಿದೆ",
  "wp.catalog.needs.STALE_PRICE": "ಬೆಲೆ ದೃಢೀಕರಿಸಬೇಕು",
  "wp.catalog.needs.STALE_STOCK": "ಸ್ಟಾಕ್ ದೃಢೀಕರಿಸಬೇಕು",
  "wp.catalog.needs.STALE_DETAILS": "ಸೇವೆಯ ವಿವರಗಳನ್ನು ದೃಢೀಕರಿಸಬೇಕು",
  "wp.catalog.stock.IN_STOCK": "ಲಭ್ಯವಿದೆ",
  "wp.catalog.stock.LOW_STOCK": "ಕೆಲವೇ ಉಳಿದಿವೆ",
  "wp.catalog.stock.OUT_OF_STOCK": "ಲಭ್ಯವಿಲ್ಲ",
  "wp.catalog.stock.ON_ORDER": "ಹೊಸ ಸ್ಟಾಕ್ ಬರುತ್ತಿದೆ",
  "wp.catalog.stock.UNKNOWN": "ಖಚಿತವಿಲ್ಲ",
  "wp.catalog.kind.PRODUCT": "ಉತ್ಪನ್ನ",
  "wp.catalog.kind.SERVICE": "ಸೇವೆ",
  "wp.catalog.category.gone": "ವರ್ಗ ಇನ್ನು ಲಭ್ಯವಿಲ್ಲ",
  "wp.catalog.price": "ಬೆಲೆ",
  "wp.catalog.details": "ಸೇವೆಯ ವಿವರಗಳು",
  "wp.catalog.fresh.FRESH": "{time} ದೃಢೀಕರಿಸಲಾಗಿದೆ",
  "wp.catalog.fresh.AGING": "{time} ದೃಢೀಕರಿಸಲಾಗಿದೆ – ಇನ್ನೂ ಸರಿಯಿದೆಯೇ ನೋಡಿ",
  "wp.catalog.fresh.STALE": "ಇತ್ತೀಚೆಗೆ ದೃಢೀಕರಿಸಿಲ್ಲ – ಗ್ರಾಹಕರಿಗೂ ಹಾಗೆಯೇ ಗುರುತಿಸಿ ಕಾಣುತ್ತದೆ",
  "wp.catalog.fresh.STALE_STOCK":
    "ಇತ್ತೀಚೆಗೆ ದೃಢೀಕರಿಸಿಲ್ಲ – ಗ್ರಾಹಕರಿಗೆ ಇದರ ಬದಲು “{label}” ಎಂದು ಕಾಣುತ್ತದೆ",
  "wp.catalog.fresh.UNKNOWN": "ಎಂದೂ ದೃಢೀಕರಿಸಿಲ್ಲ",
  "wp.catalog.fresh.EXPIRED": "{date} ರಂದು ಮುಗಿದಿದೆ – ಗ್ರಾಹಕರಿಗೆ ಕಾಣುವುದಿಲ್ಲ",
  "wp.catalog.fresh.ended": "ಮುಗಿದಿದೆ – ಗ್ರಾಹಕರಿಗೆ ಕಾಣುವುದಿಲ್ಲ",
  "wp.catalog.lastConfirmedAt": "ಕೊನೆಯದಾಗಿ ದೃಢೀಕರಿಸಿದ್ದು {at}",
  "wp.catalog.justNow": "ಈಗಷ್ಟೇ",
  "wp.catalog.priceStillCorrect": "ಬೆಲೆ ಇನ್ನೂ ಸರಿಯಿದೆ",
  "wp.catalog.detailsStillCorrect": "ವಿವರಗಳು ಇನ್ನೂ ಸರಿಯಿವೆ",
  "wp.catalog.stockFor": "{title}: ಸ್ಟಾಕ್",
  "wp.catalog.chooseStock": "ಸ್ಟಾಕ್ ಆರಿಸಿ",
  "wp.catalog.saveStock": "ಸ್ಟಾಕ್ ಉಳಿಸಿ",
  "wp.catalog.more": "{title} – ಇನ್ನಷ್ಟು",
  "wp.catalog.publish": "ಪ್ರಕಟಿಸಿ",
  "wp.catalog.pause": "ನಿಲ್ಲಿಸಿ",
  "wp.catalog.delete": "ಅಳಿಸಿ",
  "wp.catalog.publishAfterVerification":
    "ನಿಮ್ಮ ವ್ಯಾಪಾರದ ಮಾಲೀಕತ್ವ ಪರಿಶೀಲನೆಯಾದ ನಂತರ " +
    "ಕರಡುಗಳನ್ನು ಪ್ರಕಟಿಸಬಹುದು.",
  "wp.catalog.draftsOnly":
    "ನಿಮ್ಮ ವ್ಯಾಪಾರದ ಮಾಲೀಕತ್ವ ಪರಿಶೀಲನೆಯಾಗುವವರೆಗೆ " +
    "ಇಲ್ಲಿ ಸೇರಿಸುವುದು ಕರಡಾಗಿಯೇ ಇರುತ್ತದೆ: " +
    "ಗ್ರಾಹಕರಿಗೆ ಕಾಣುವುದಿಲ್ಲ.",
  "wp.catalog.expired":
    "ಇದು ಮುಗಿದಿದೆ. ಮತ್ತೆ ತೋರಿಸಲು, ಹೊಸ ಕೊನೆಯ ದಿನಾಂಕ ಹಾಕಿ ಮತ್ತು ಅದರ ಬೆಲೆ ದೃಢೀಕರಿಸಿ.",
  "wp.catalog.suspended":
    "ನಮ್ಮ ತಂಡ ಇದನ್ನು ತಡೆಹಿಡಿದಿದೆ – ಇದನ್ನು ಇಲ್ಲಿ ಬದಲಿಸಲು ಅಥವಾ ಅಳಿಸಲು ಆಗುವುದಿಲ್ಲ.",
  "wp.catalog.categoryReadOnly":
    "ಇದರ ವರ್ಗ ಇನ್ನು ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆಗಳನ್ನು ತೆಗೆದುಕೊಳ್ಳುವುದಿಲ್ಲ, ಹಾಗಾಗಿ ಇದನ್ನು ಪ್ರಕಟಿಸಲು " +
    "ಆಗುವುದಿಲ್ಲ.",
  "wp.catalog.deleteTitle": "{title} – ಅಳಿಸಬೇಕೇ?",
  "wp.catalog.deleteBody": "ಇದನ್ನು ಹಿಂಪಡೆಯಲು ಆಗುವುದಿಲ್ಲ: ಇದು ಈ ಪಟ್ಟಿಯಿಂದ ಶಾಶ್ವತವಾಗಿ ಹೋಗುತ್ತದೆ.",
  "wp.catalog.deleteBodyPause":
    "ಇದನ್ನು ಹಿಂಪಡೆಯಲು ಆಗುವುದಿಲ್ಲ: ಗ್ರಾಹಕರಿಗೆ ಇದು ಕಾಣುವುದಿಲ್ಲ ಮತ್ತು ಈ ಪಟ್ಟಿಯಿಂದ ಹೋಗುತ್ತದೆ. " +
    "ಸದ್ಯಕ್ಕೆ ಮರೆಮಾಡಲು, ಬದಲಿಗೆ ನಿಲ್ಲಿಸಿ.",
  "wp.catalog.keep": "ಹಾಗೆಯೇ ಇಡಿ",
  "wp.catalog.deleteConfirm": "ಶಾಶ್ವತವಾಗಿ ಅಳಿಸಿ",
  "wp.catalog.done.price": "{title}: ಬೆಲೆ ದೃಢೀಕರಿಸಲಾಗಿದೆ.",
  "wp.catalog.done.stock": "{title}: ಸ್ಟಾಕ್ ಉಳಿಸಲಾಗಿದೆ.",
  "wp.catalog.done.availability": "{title}: ಲಭ್ಯತೆ ಉಳಿಸಲಾಗಿದೆ.",
  "wp.catalog.done.details": "{title}: ಸೇವೆಯ ವಿವರಗಳನ್ನು ದೃಢೀಕರಿಸಲಾಗಿದೆ.",
  "wp.catalog.done.publish": "{title}: ಪ್ರಕಟಿಸಲಾಗಿದೆ.",
  "wp.catalog.done.pause": "{title}: ನಿಲ್ಲಿಸಲಾಗಿದೆ.",
  "wp.catalog.done.delete": "{title}: ಅಳಿಸಲಾಗಿದೆ.",
  "wp.catalog.saving": "ಉಳಿಸಲಾಗುತ್ತಿದೆ…",
  "wp.catalog.shown": "{count} ತೋರಿಸಲಾಗಿದೆ",
  "wp.catalog.shownMore": "ಮೊದಲ {count} ತೋರಿಸಲಾಗಿದೆ – ಉಳಿದವು “ಇನ್ನಷ್ಟು ತೋರಿಸಿ” ಯಲ್ಲಿ",
  "wp.catalog.gone": "ಅದು ಇನ್ನು ಇಲ್ಲಿ ಇಲ್ಲ.",
  "wp.catalog.changedElsewhere":
    "ಬೇರೆಯವರು ಇದನ್ನು ಬದಲಿಸಿದ್ದಾರೆ – ಇದು ಇತ್ತೀಚಿನದು. ನೋಡಿ, ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ.",
  "wp.catalog.couldntSave": "ಉಳಿಸಲು ಆಗಲಿಲ್ಲ – ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ.",
  "wp.catalog.refused.unmanaged": "ಇದನ್ನು ಬದಲಿಸುವ ಮೊದಲು ನಿಮ್ಮ ವ್ಯಾಪಾರ ಪರಿಶೀಲನೆಯಾಗಬೇಕು.",
  "wp.catalog.refused.other": "ಇದನ್ನು ಉಳಿಸಲು ಆಗಲಿಲ್ಲ. ಪುಟವನ್ನು ಮತ್ತೆ ತೆರೆದು ಪ್ರಯತ್ನಿಸಿ.",
  "wp.catalog.blocked": "ಇದನ್ನು ಇನ್ನೂ ಪ್ರಕಟಿಸಲು ಆಗುವುದಿಲ್ಲ:",
  "wp.catalog.check.stock_missing": "ಇದು ಲಭ್ಯವಿದೆಯೇ ಎಂದು ತಿಳಿಸಿ.",
  "wp.catalog.check.price_type_not_allowed": "ಇದರ ವರ್ಗ ಈ ರೀತಿಯ ಬೆಲೆಯನ್ನು ತೆಗೆದುಕೊಳ್ಳುವುದಿಲ್ಲ.",
  "wp.catalog.check.category_not_available":
    "ಇದರ ವರ್ಗ ಈಗ ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆಗಳನ್ನು ತೆಗೆದುಕೊಳ್ಳುವುದಿಲ್ಲ.",
  "wp.catalog.check.valid_until_passed": "ಇದರ ಕೊನೆಯ ದಿನಾಂಕ ಕಳೆದಿದೆ. ಹೊಸದನ್ನು ಹಾಕಿ.",
  "wp.catalog.check.price_not_recently_confirmed": "ಮೊದಲು ಇದರ ಬೆಲೆ ಇನ್ನೂ ಸರಿಯಿದೆ ಎಂದು ದೃಢೀಕರಿಸಿ.",
  "wp.catalog.check.owner_required":
    "ನಿಮ್ಮ ವ್ಯಾಪಾರದ ಮಾಲೀಕತ್ವ ಪರಿಶೀಲನೆಯಾದ ನಂತರ " +
    "ಕರಡುಗಳನ್ನು ಪ್ರಕಟಿಸಬಹುದು.",
  "wp.catalog.check.other": "ಮೊದಲು ಬೇರೆ ಏನೋ ಸರಿಪಡಿಸಬೇಕು.",
};
