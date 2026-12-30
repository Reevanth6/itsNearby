import { BRAND_NAME } from "./brand";

// The owner's pages in each business's own words (BUG-054, DEC-112): what `tpAs` says instead of
// the general sentence of the same key, for a business (or a category) that is all services, all
// rentals or all places to stay, and for a branch that shows only its area (`areaOnly`). A key
// without its own ending here keeps the general words, which are true of any business.

const NOTES = {
  unmanaged:
    "Until your business is verified, you can only pause or delete these, and customers see " +
    "their prices and details as not recently confirmed.",
  notManaged:
    `Your business isn't managed by its owner on ${BRAND_NAME} right now, so you can only pause ` +
    "or delete these, and customers see their prices and details as not recently confirmed.",
  sku: "Your own code (optional)",
  skuHint:
    "English letters, digits and . _ / - only. Customers never see this; the people who manage " +
    "this branch do.",
  skuTaken: "Something else at this branch already has this code.",
} as const;

const englishServices = {
  "wp.catalog.title.service": "Services",
  "wp.catalog.pageTitle.service": `Services – {branch} – {business} – ${BRAND_NAME}`,
  "wp.catalog.caption.service": "Services, newest first",
  "wp.catalog.unmanaged.service": NOTES.unmanaged,
  "wp.catalog.notManaged.service": NOTES.notManaged,
  "wp.catalog.empty.service": "No services here yet.",
  "wp.catalog.addFirst.service": "Add your first service",
  "wp.catalog.add.service": "Add a service",
  "wp.catalog.manage.service": "Manage this branch's services",
  "wp.catalog.catalogOnly.service":
    "You can manage this branch's services; its other details are for its owner and managers.",
  "wp.catalog.column.stock.service": "Service details",
  "wp.catalog.search.service": "Search by name or your own code",
  "wp.catalog.categoryReadOnly.service":
    "Its category no longer takes services, so it can't be published.",
  "wp.catalog.check.category_not_available.service": "Its category doesn't take services now.",
  "wp.today.allOffers.service": "See all services",
  "wp.offer.new.pageTitle.service": `Add a service – {branch} – {business} – ${BRAND_NAME}`,
  "wp.offer.new.unverified.service": "Until your business is verified, you can't add services.",
  "wp.offer.new.notManaged.service":
    `Your business isn't managed by its owner on ${BRAND_NAME} right now, so services can't be ` +
    "added.",
  "wp.offer.new.noRole.service": "You can see this branch's services, but not add them.",
  "wp.offer.category.directoryOnly.service":
    "This category lists businesses only – services can't be added in it. Choose another category.",
  "wp.offer.category.restricted.service":
    "We don't take services in this category yet. Choose another category.",
  "wp.offer.nameHint.service": "As customers would search for it, e.g. Kitchen tap repair.",
  "wp.offer.attrs.identity.service": "What makes it this service",
  "wp.offer.attrs.identityHint.service": "The name and these details decide which service it is.",
  "wp.offer.sku.service": NOTES.sku,
  "wp.offer.skuHint.service": NOTES.skuHint,
  "wp.offer.refused.offerLimit.service":
    "This branch has reached its limit of services. To add more, delete ones you no longer offer.",
  "wp.offer.refused.itemLimit.service":
    "Your business has reached its limit of its own services. Contact support if you need more.",
  "wp.offer.refused.categoryUnavailable.service":
    "This category doesn't take services now. Choose another.",
  "wp.offer.err.conflict.sku.service": NOTES.skuTaken,
  "wp.offer.err.conflict.catalogItemId.service":
    "This branch already lists a service with this name. Give this one another name.",
  "wp.offer.err.conflict.catalogItemIdEdit.service":
    "Another service at this branch already has this brand and model. Change one of them, or " +
    "edit that one from your list.",
  "wp.offer.edit.pageTitle.service": `Edit a service – {branch} – {business} – ${BRAND_NAME}`,
  "wp.offer.edit.notFound.service": "This service wasn't found. It may have been deleted.",
  "wp.offer.edit.readFailed.service": "We couldn't load this service. Try again.",
  "wp.offer.edit.readOnly.category.service":
    "Its category no longer takes services, so it can't be changed. You can still pause or " +
    "delete it from the list.",
  "wp.offer.edit.readOnly.noRights.service":
    "You can see this, but your role doesn't let you change it. The business owner can give you " +
    "permission to manage services.",
  "wp.offer.edit.identityHint.service":
    "The brand, model and these details decide which service it is. Changing any of them lists " +
    "it as a different service.",
  "wp.offer.edit.identityChanged.service":
    "You changed what makes it this service. Saving lists it as a different service.",
} as const;

const englishRentals = {
  "wp.catalog.title.rental": "Items for rent",
  "wp.catalog.pageTitle.rental": `Items for rent – {branch} – {business} – ${BRAND_NAME}`,
  "wp.catalog.caption.rental": "Items for rent, newest first",
  "wp.catalog.unmanaged.rental": NOTES.unmanaged,
  "wp.catalog.notManaged.rental": NOTES.notManaged,
  "wp.catalog.empty.rental": "No items for rent here yet.",
  "wp.catalog.addFirst.rental": "Add your first item for rent",
  "wp.catalog.add.rental": "Add an item for rent",
  "wp.catalog.manage.rental": "Manage this branch's items for rent",
  "wp.catalog.catalogOnly.rental":
    "You can manage this branch's items for rent; its other details are for its owner and " +
    "managers.",
  "wp.catalog.column.stock.rental": "Availability and details",
  "wp.catalog.search.rental": "Search by name, brand, model or your own code",
  "wp.catalog.needs.STALE_DETAILS.rental": "Rental details need confirming",
  "wp.catalog.kind.SERVICE.rental": "For rent",
  "wp.catalog.details.rental": "Rental details",
  "wp.catalog.categoryReadOnly.rental":
    "Its category no longer takes items for rent, so it can't be published.",
  "wp.catalog.done.details.rental": "Rental details confirmed for {title}.",
  "wp.catalog.check.category_not_available.rental": "Its category doesn't take items for rent now.",
  "wp.today.allOffers.rental": "See all items for rent",
  "wp.offer.new.pageTitle.rental": `Add an item for rent – {branch} – {business} – ${BRAND_NAME}`,
  "wp.offer.new.unverified.rental":
    "Until your business is verified, you can't add items for rent.",
  "wp.offer.new.notManaged.rental":
    `Your business isn't managed by its owner on ${BRAND_NAME} right now, so items for rent ` +
    "can't be added.",
  "wp.offer.new.noRole.rental": "You can see this branch's items for rent, but not add them.",
  "wp.offer.category.directoryOnly.rental":
    "This category lists businesses only – items for rent can't be added in it. Choose another " +
    "category.",
  "wp.offer.category.restricted.rental":
    "We don't take items for rent in this category yet. Choose another category.",
  "wp.offer.nameHint.rental": "As customers would search for it, e.g. Honda Activa 6G scooter.",
  "wp.offer.attrs.identity.rental": "Brand and model",
  "wp.offer.attrs.identityHint.rental":
    "If you give both, list each model once, not every one you have.",
  "wp.offer.sku.rental": NOTES.sku,
  "wp.offer.skuHint.rental": NOTES.skuHint,
  "wp.offer.refused.offerLimit.rental":
    "This branch has reached its limit of items for rent. To add more, delete ones you no " +
    "longer offer.",
  "wp.offer.refused.itemLimit.rental":
    "Your business has reached its limit of its own items for rent. Contact support if you need " +
    "more.",
  "wp.offer.refused.categoryUnavailable.rental":
    "This category doesn't take items for rent now. Choose another.",
  "wp.offer.err.conflict.sku.rental": NOTES.skuTaken,
  "wp.offer.err.conflict.catalogItemId.rental":
    "This branch already lists this item. Change its name, brand or model.",
  "wp.offer.err.conflict.catalogItemIdEdit.rental":
    "Another item at this branch already has this brand and model. Change one of them, or edit " +
    "that one from your list.",
  "wp.offer.edit.pageTitle.rental": `Edit an item for rent – {branch} – {business} – ${BRAND_NAME}`,
  "wp.offer.edit.notFound.rental": "This item wasn't found. It may have been deleted.",
  "wp.offer.edit.readFailed.rental": "We couldn't load this item. Try again.",
  "wp.offer.edit.readOnly.category.rental":
    "Its category no longer takes items for rent, so it can't be changed. You can still pause or " +
    "delete it from the list.",
  "wp.offer.edit.readOnly.noRights.rental":
    "You can see this, but your role doesn't let you change it. The business owner can give you " +
    "permission to manage items for rent.",
  "wp.offer.edit.identityHint.rental":
    "The brand and model decide which item it is. Changing either lists it as a different item.",
  "wp.offer.edit.identityChanged.rental":
    "You changed its brand or model. Saving lists it as a different item.",
  "wp.offer.edit.confirms.details.rental": "Saving confirms the rental details as correct today.",
  "wp.offer.edit.part.details.rental": "rental details",
} as const;

const englishStays = {
  "wp.catalog.title.stay": "Rooms",
  "wp.catalog.pageTitle.stay": `Rooms – {branch} – {business} – ${BRAND_NAME}`,
  "wp.catalog.caption.stay": "Rooms, newest first",
  "wp.catalog.unmanaged.stay": NOTES.unmanaged,
  "wp.catalog.notManaged.stay": NOTES.notManaged,
  "wp.catalog.empty.stay": "No rooms here yet.",
  "wp.catalog.addFirst.stay": "Add your first room type",
  "wp.catalog.add.stay": "Add a room type",
  "wp.catalog.manage.stay": "Manage this branch's rooms",
  "wp.catalog.catalogOnly.stay":
    "You can manage this branch's rooms; its other details are for its owner and managers.",
  "wp.catalog.column.stock.stay": "Availability and details",
  "wp.catalog.search.stay": "Search by name or your own code",
  "wp.catalog.needs.STALE_DETAILS.stay": "Room details need confirming",
  "wp.catalog.kind.SERVICE.stay": "Room",
  "wp.catalog.details.stay": "Room details",
  "wp.catalog.categoryReadOnly.stay":
    "Its category no longer takes rooms, so it can't be published.",
  "wp.catalog.done.details.stay": "Room details confirmed for {title}.",
  "wp.catalog.check.category_not_available.stay": "Its category doesn't take rooms now.",
  "wp.today.allOffers.stay": "See all rooms",
  "wp.rental.seen.never.stay": "Tell customers whether you have a place free in it now.",
  "wp.offer.new.pageTitle.stay": `Add a room type – {branch} – {business} – ${BRAND_NAME}`,
  "wp.offer.new.unverified.stay": "Until your business is verified, you can't add rooms.",
  "wp.offer.new.notManaged.stay":
    `Your business isn't managed by its owner on ${BRAND_NAME} right now, so rooms can't be ` +
    "added.",
  "wp.offer.new.noRole.stay": "You can see this branch's rooms, but not add them.",
  "wp.offer.category.directoryOnly.stay":
    "This category lists businesses only – rooms can't be added in it. Choose another category.",
  "wp.offer.category.restricted.stay":
    "We don't take rooms in this category yet. Choose another category.",
  "wp.offer.nameHint.stay":
    "If you have two of a kind, say what differs, e.g. Double sharing room with AC.",
  "wp.offer.attrs.identity.stay": "Brand and model",
  "wp.offer.attrs.identityHint.stay": "The name and these details decide which room it is.",
  "wp.offer.sku.stay": NOTES.sku,
  "wp.offer.skuHint.stay": NOTES.skuHint,
  "wp.offer.refused.offerLimit.stay":
    "This branch has reached its limit of rooms. To add more, delete ones you no longer offer.",
  "wp.offer.refused.itemLimit.stay":
    "Your business has reached its limit of its own rooms. Contact support if you need more.",
  "wp.offer.refused.categoryUnavailable.stay":
    "This category doesn't take rooms now. Choose another.",
  "wp.offer.err.conflict.sku.stay": NOTES.skuTaken,
  "wp.offer.err.conflict.catalogItemId.stay":
    "This branch already lists a room with this name. Give this one another name, such as " +
    "“Double sharing room with AC”.",
  "wp.offer.err.conflict.catalogItemIdEdit.stay":
    "Another room at this branch already has this brand and model. Change one of them, or edit " +
    "that one from your list.",
  "wp.offer.edit.pageTitle.stay": `Edit a room type – {branch} – {business} – ${BRAND_NAME}`,
  "wp.offer.edit.notFound.stay": "This room type wasn't found. It may have been deleted.",
  "wp.offer.edit.readFailed.stay": "We couldn't load this room type. Try again.",
  "wp.offer.edit.readOnly.category.stay":
    "Its category no longer takes rooms, so it can't be changed. You can still pause or delete " +
    "it from the list.",
  "wp.offer.edit.readOnly.noRights.stay":
    "You can see this, but your role doesn't let you change it. The business owner can give you " +
    "permission to manage rooms.",
  "wp.offer.edit.identityHint.stay":
    "The brand and model decide which room it is. Changing either lists it as a different room.",
  "wp.offer.edit.identityChanged.stay":
    "You changed its brand or model. Saving lists it as a different room.",
  "wp.offer.edit.confirms.details.stay": "Saving confirms the room details as correct today.",
  "wp.offer.edit.part.details.stay": "room details",
  "wp.branches.column.type.stay": "Customers see",
  "wp.branch.typeTitle.stay": "What customers see of your address",
  "wp.branch.type.STOREFRONT.stay": "The address, with directions",
  "wp.branch.type.SERVICE_AREA_ONLY.stay": "Only the area",
  "wp.branch.typeFixed.stay": "This can't be changed. For the other choice, add a new branch.",
  "wp.publish.check.service_area_missing.stay": "Choose where people find you.",
  "wp.preview.noAddress.stay": "Customers never see your address: only your area.",
} as const;

/** A branch whose address customers never see: they call it, and its paper is carried to them. */
const englishAreaOnly = {
  "wp.publish.hoursMissing.areaOnly":
    "Add opening hours so customers know when to call. You can publish without them.",
  "wp.standee.about.areaOnly":
    "Print a page to show or hand out. Customers scan it to see your prices and hours.",
  "wp.standee.size.A5.areaOnly": "A5, small",
  "wp.standee.size.A4.areaOnly": "A4, large",
} as const;

export const englishOwnerKinds = {
  ...englishServices,
  ...englishRentals,
  ...englishStays,
  ...englishAreaOnly,
} as const;

export type OwnerKindsCopyKey = keyof typeof englishOwnerKinds;

// English until Kannada work resumes (DEC-071), but for the words ST-053 and ST-114 had.
// prettier-ignore
export const kannadaOwnerKinds: Record<OwnerKindsCopyKey, string> = {
  ...englishOwnerKinds,
  "wp.offer.attrs.identity.service": "ಇದು ಯಾವ ಸೇವೆ ಎಂದು ತಿಳಿಸುವ ವಿವರಗಳು",
  "wp.offer.edit.identityHint.service":
    "ಬ್ರ್ಯಾಂಡ್, ಮಾಡೆಲ್ ಮತ್ತು ಈ ವಿವರಗಳು ಇದು ಯಾವ ಸೇವೆ ಎಂದು ನಿರ್ಧರಿಸುತ್ತವೆ. ಇವುಗಳಲ್ಲಿ " +
    "ಯಾವುದನ್ನಾದರೂ ಬದಲಿಸಿದರೆ ಇದನ್ನು ಬೇರೆ ಸೇವೆಯಾಗಿ ಪಟ್ಟಿ ಮಾಡಲಾಗುತ್ತದೆ.",
  "wp.offer.edit.identityChanged.service":
    "ಇದು ಯಾವ ಸೇವೆ ಎಂದು ತಿಳಿಸುವ ವಿವರಗಳನ್ನು ನೀವು ಬದಲಿಸಿದ್ದೀರಿ. ಉಳಿಸಿದರೆ ಇದನ್ನು ಬೇರೆ " +
    "ಸೇವೆಯಾಗಿ ಪಟ್ಟಿ ಮಾಡಲಾಗುತ್ತದೆ.",
  "wp.catalog.add.stay": "ಕೋಣೆಯ ವಿಧ ಸೇರಿಸಿ",
  "wp.offer.nameHint.stay":
    "ಒಂದೇ ರೀತಿಯ ಎರಡು ಇದ್ದರೆ, ವ್ಯತ್ಯಾಸ ಹೇಳಿ, " +
    "ಉದಾ: ಎಸಿ ಇರುವ ಇಬ್ಬರ ಹಂಚಿಕೆ ಕೋಣೆ.",
  "wp.offer.err.conflict.catalogItemId.stay":
    "ಈ ಶಾಖೆಯಲ್ಲಿ ಈ ಹೆಸರಿನ ಕೋಣೆ ಈಗಾಗಲೇ ಇದೆ. " +
    "ಇದಕ್ಕೆ ಬೇರೆ ಹೆಸರು ಕೊಡಿ, ಉದಾ: “ಎಸಿ ಇರುವ ಇಬ್ಬರ ಹಂಚಿಕೆ ಕೋಣೆ”.",
};
