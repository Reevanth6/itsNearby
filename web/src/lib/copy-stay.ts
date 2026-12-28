import { BRAND_NAME } from "./brand";

// Copy for PGs, hostels, co-living and service apartments (ST-114, DEC-091): the customer's words,
// which i18n.ts spreads into its tables, and the owner's, which copy-provider.ts does. Kannada
// strings are drafts under DEC-031, wrapped by hand (CS-31).

export const englishStay = {
  "stay.for.WOMEN": "Women only",
  "stay.for.MEN": "Men only",
  "stay.for.ANYONE": "Women and men",
  "stay.FOOD": "food",
  "stay.WIFI": "Wi-Fi",
  "stay.AC": "AC",
  "stay.ATTACHED_BATHROOM": "attached bathroom",
  "stay.LAUNDRY": "laundry",
  "stay.HOUSEKEEPING": "housekeeping",
  "stay.title": "Staying here",
  "stay.sharing": "Sharing",
  "stay.sharing.SINGLE": "Not shared",
  "stay.sharing.DOUBLE": "Two people share it",
  "stay.sharing.TRIPLE": "Three people share it",
  "stay.sharing.FOUR_OR_MORE": "Four or more people share it",
  "stay.included": "Included in the rent",
  "stay.shortest": "Shortest stay",
  "stay.depositNote": `Paid to the PG, not through ${BRAND_NAME}.`,
  "stay.hostDepositNote": `Paid to the host, not through ${BRAND_NAME}.`,
  "stay.runBy": "Run by",
  "stay.perPerson": "for one person",
  "stay.rooms": "Rooms",
  "stay.callForAddress": "Call for the address",
  "stay.area": "In {locality}. Call for the address.",
} as const;

// prettier-ignore
export const kannadaStay: Record<keyof typeof englishStay, string> = {
  "stay.for.WOMEN": "ಮಹಿಳೆಯರಿಗೆ ಮಾತ್ರ",
  "stay.for.MEN": "ಪುರುಷರಿಗೆ ಮಾತ್ರ",
  "stay.for.ANYONE": "ಮಹಿಳೆಯರು ಮತ್ತು ಪುರುಷರು",
  "stay.FOOD": "ಊಟ",
  "stay.WIFI": "ವೈ-ಫೈ",
  "stay.AC": "ಎಸಿ",
  "stay.ATTACHED_BATHROOM": "ಪ್ರತ್ಯೇಕ ಸ್ನಾನಗೃಹ",
  "stay.LAUNDRY": "ಬಟ್ಟೆ ಒಗೆಯುವ ಸೇವೆ",
  "stay.HOUSEKEEPING": "ಸ್ವಚ್ಛತಾ ಸೇವೆ",
  "stay.title": "ಇಲ್ಲಿ ವಾಸ",
  "stay.sharing": "ಹಂಚಿಕೆ",
  "stay.sharing.SINGLE": "ಹಂಚಿಕೆ ಇಲ್ಲ",
  "stay.sharing.DOUBLE": "ಇಬ್ಬರ ಹಂಚಿಕೆ",
  "stay.sharing.TRIPLE": "ಮೂವರ ಹಂಚಿಕೆ",
  "stay.sharing.FOUR_OR_MORE": "ನಾಲ್ವರು ಅಥವಾ ಹೆಚ್ಚು ಜನರ ಹಂಚಿಕೆ",
  "stay.included": "ಬಾಡಿಗೆಯಲ್ಲಿ ಸೇರಿದೆ",
  "stay.shortest": "ಕನಿಷ್ಠ ವಾಸ",
  "stay.depositNote": `ಪಿಜಿಗೆ ನೇರವಾಗಿ ಪಾವತಿ, ${BRAND_NAME} ಮೂಲಕ ಅಲ್ಲ.`,
  "stay.hostDepositNote": englishStay["stay.hostDepositNote"],
  "stay.runBy": "ನಡೆಸುವವರು",
  "stay.perPerson": "ಒಬ್ಬರಿಗೆ",
  "stay.rooms": "ಕೋಣೆಗಳು",
  "stay.callForAddress": "ವಿಳಾಸಕ್ಕೆ ಕರೆ ಮಾಡಿ",
  "stay.area": "{locality} ಪ್ರದೇಶದಲ್ಲಿ. ವಿಳಾಸಕ್ಕೆ ಕರೆ ಮಾಡಿ.",
};

export const englishStayForm = {
  "wp.stay.newTitle": "Add a room type",
  "wp.stay.once": "Add each kind of room once, not every room.",
  "wp.stay.room": "Room",
  "wp.stay.sharing": "Sharing",
  "wp.stay.guests": "Who can stay",
  "wp.stay.guestsHint":
    "A women's PG shows only its area, never its address. This branch shows its address, so list " +
    "women's rooms in a branch that shows only the area.",
  "wp.stay.nameHint":
    "If you have two of a kind, say what differs, e.g. Double sharing room with AC.",
  "wp.stay.sameName":
    "This branch already lists a room with this name. Give this one another name, such as " +
    "“Double sharing room with AC”.",
  "wp.stay.name.SINGLE": "Single room",
  "wp.stay.name.DOUBLE": "Double sharing room",
  "wp.stay.name.TRIPLE": "Triple sharing room",
  "wp.stay.name.FOUR_OR_MORE": "Room for four or more",
  "wp.stay.rent": "Rent for one person",
  "wp.stay.terms": "Shortest stay and deposit",
  "wp.stay.minimum": "Shortest stay (optional)",
  "wp.stay.included": "Included in the rent",
  "wp.stay.FOOD": "Food",
  "wp.stay.WIFI": "Wi-Fi",
  "wp.stay.AC": "AC",
  "wp.stay.ATTACHED_BATHROOM": "Attached bathroom",
  "wp.stay.LAUNDRY": "Laundry",
  "wp.stay.HOUSEKEEPING": "Housekeeping",
  "wp.stay.bring": "What the person must bring",
  "wp.stay.addressLegend": "What do customers see of your address?",
  "wp.stay.address.STOREFRONT": "The address, with directions",
  "wp.stay.address.SERVICE_AREA_ONLY": "Only the area. Choose this for a women's PG.",
  "wp.stay.privateHint":
    "We use it only to check the place. Customers see your area, not this address, and call you " +
    "for it.",
  "wp.stay.area.title": "Where people find you",
  "wp.stay.area.hint":
    "People looking in these areas see your rooms. They see your locality, never your address.",
} as const;

export type StayFormCopyKey = keyof typeof englishStayForm;

// prettier-ignore
export const kannadaStayForm: Record<StayFormCopyKey, string> = {
  "wp.stay.newTitle": "ಕೋಣೆಯ ವಿಧ ಸೇರಿಸಿ",
  "wp.stay.once": "ಪ್ರತಿ ವಿಧದ ಕೋಣೆಯನ್ನು ಒಮ್ಮೆ ಮಾತ್ರ ಸೇರಿಸಿ, ಪ್ರತಿ ಕೋಣೆಯನ್ನಲ್ಲ.",
  "wp.stay.room": "ಕೋಣೆ",
  "wp.stay.sharing": "ಹಂಚಿಕೆ",
  "wp.stay.guests": "ಯಾರು ಉಳಿಯಬಹುದು",
  "wp.stay.guestsHint":
    "ಮಹಿಳಾ ಪಿಜಿ ತನ್ನ ಪ್ರದೇಶವನ್ನು ಮಾತ್ರ ತೋರಿಸುತ್ತದೆ, ವಿಳಾಸವನ್ನಲ್ಲ. " +
    "ಈ ಶಾಖೆ ವಿಳಾಸ ತೋರಿಸುತ್ತದೆ, ಆದ್ದರಿಂದ " +
    "ಮಹಿಳೆಯರ ಕೋಣೆಗಳನ್ನು ಪ್ರದೇಶ ಮಾತ್ರ ತೋರಿಸುವ ಶಾಖೆಯಲ್ಲಿ ಸೇರಿಸಿ.",
  "wp.stay.nameHint":
    "ಒಂದೇ ರೀತಿಯ ಎರಡು ಇದ್ದರೆ, ವ್ಯತ್ಯಾಸ ಹೇಳಿ, " +
    "ಉದಾ: ಎಸಿ ಇರುವ ಇಬ್ಬರ ಹಂಚಿಕೆ ಕೋಣೆ.",
  "wp.stay.sameName":
    "ಈ ಶಾಖೆಯಲ್ಲಿ ಈ ಹೆಸರಿನ ಕೋಣೆ ಈಗಾಗಲೇ ಇದೆ. " +
    "ಇದಕ್ಕೆ ಬೇರೆ ಹೆಸರು ಕೊಡಿ, ಉದಾ: “ಎಸಿ ಇರುವ ಇಬ್ಬರ ಹಂಚಿಕೆ ಕೋಣೆ”.",
  "wp.stay.name.SINGLE": "ಒಬ್ಬರ ಕೋಣೆ",
  "wp.stay.name.DOUBLE": "ಇಬ್ಬರ ಹಂಚಿಕೆ ಕೋಣೆ",
  "wp.stay.name.TRIPLE": "ಮೂವರ ಹಂಚಿಕೆ ಕೋಣೆ",
  "wp.stay.name.FOUR_OR_MORE": "ನಾಲ್ವರು ಅಥವಾ ಹೆಚ್ಚಿನವರ ಕೋಣೆ",
  "wp.stay.rent": "ಒಬ್ಬರಿಗೆ ಬಾಡಿಗೆ",
  "wp.stay.terms": "ಕನಿಷ್ಠ ವಾಸ ಮತ್ತು ಠೇವಣಿ",
  "wp.stay.minimum": "ಕನಿಷ್ಠ ವಾಸ (ಐಚ್ಛಿಕ)",
  "wp.stay.included": "ಬಾಡಿಗೆಯಲ್ಲಿ ಸೇರಿದೆ",
  "wp.stay.FOOD": "ಊಟ",
  "wp.stay.WIFI": "ವೈ-ಫೈ",
  "wp.stay.AC": "ಎಸಿ",
  "wp.stay.ATTACHED_BATHROOM": "ಪ್ರತ್ಯೇಕ ಸ್ನಾನಗೃಹ",
  "wp.stay.LAUNDRY": "ಬಟ್ಟೆ ಒಗೆಯುವ ಸೇವೆ",
  "wp.stay.HOUSEKEEPING": "ಸ್ವಚ್ಛತಾ ಸೇವೆ",
  "wp.stay.bring": "ಉಳಿಯುವವರು ತರಬೇಕಾದದ್ದು",
  "wp.stay.addressLegend": "ನಿಮ್ಮ ವಿಳಾಸದಲ್ಲಿ ಗ್ರಾಹಕರಿಗೆ ಏನು ಕಾಣಬೇಕು?",
  "wp.stay.address.STOREFRONT": "ವಿಳಾಸ ಮತ್ತು ದಾರಿ",
  "wp.stay.address.SERVICE_AREA_ONLY": "ಪ್ರದೇಶ ಮಾತ್ರ. ಮಹಿಳಾ ಪಿಜಿಗೆ ಇದನ್ನು ಆರಿಸಿ.",
  "wp.stay.privateHint":
    "ಸ್ಥಳವನ್ನು ಪರಿಶೀಲಿಸಲು ಮಾತ್ರ ಬಳಸುತ್ತೇವೆ. " +
    "ಗ್ರಾಹಕರಿಗೆ ನಿಮ್ಮ ಪ್ರದೇಶ ಕಾಣುತ್ತದೆ, ಈ ವಿಳಾಸವಲ್ಲ; " +
    "ಅದಕ್ಕಾಗಿ ಕರೆ ಮಾಡುತ್ತಾರೆ.",
  "wp.stay.area.title": "ಜನರು ನಿಮ್ಮನ್ನು ಎಲ್ಲಿ ಹುಡುಕುತ್ತಾರೆ",
  "wp.stay.area.hint":
    "ಈ ಪ್ರದೇಶಗಳಲ್ಲಿ ಹುಡುಕುವವರಿಗೆ ನಿಮ್ಮ ಕೋಣೆಗಳು ಕಾಣುತ್ತವೆ. ನಿಮ್ಮ ಬಡಾವಣೆ ಕಾಣುತ್ತದೆ, ವಿಳಾಸವಲ್ಲ.",
};
