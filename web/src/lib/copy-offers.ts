// Copy for a business's products and services as customers see them (ST-066, UX review in the
// design's §10). Kept apart from i18n.ts for its size; i18n.ts spreads both into its dictionaries,
// so a missing Kannada key fails the type check (NFR-11.4). The Kannada strings are drafts until
// the native-speaker review (DEC-031, ST-106).
export const englishOffers = {
  "card.confirmedAging": "Confirmed {time} – may have changed",
  "trust.lastConfirmedPrice": "Last confirmed price ({date})",
  "offers.title": "Products and services",
  "offers.seeAll": "See all",
  "offers.empty": "No products or services listed yet.",
  "offers.showMore": "Show more",
  "offers.loadingMore": "Loading…",
  "offers.moreFailed": "We couldn't load more.",
  "offers.unavailable": "We couldn't load the products and services. Try again shortly.",
  "offers.metaTitle": "Products and services at {name} | itsNearby",
  "offer.listedUntil": "Listed until {date}",
  "a11y.offersSeeAll": "See all products and services from {name}",
  "a11y.offersAdded": "{count} more shown",
} as const;

export type OffersCopyKey = keyof typeof englishOffers;

export const kannadaOffers: Record<OffersCopyKey, string> = {
  "card.confirmedAging": "{time} ದೃಢೀಕರಿಸಲಾಗಿದೆ – ಬದಲಾಗಿರಬಹುದು",
  "trust.lastConfirmedPrice": "ಕೊನೆಯದಾಗಿ ದೃಢೀಕರಿಸಿದ ಬೆಲೆ ({date})",
  "offers.title": "ಉತ್ಪನ್ನಗಳು ಮತ್ತು ಸೇವೆಗಳು",
  "offers.seeAll": "ಎಲ್ಲವನ್ನೂ ನೋಡಿ",
  "offers.empty": "ಇನ್ನೂ ಯಾವುದೇ ಉತ್ಪನ್ನ ಅಥವಾ ಸೇವೆ ಪಟ್ಟಿಯಾಗಿಲ್ಲ.",
  "offers.showMore": "ಇನ್ನಷ್ಟು ತೋರಿಸಿ",
  "offers.loadingMore": "ಲೋಡ್ ಆಗುತ್ತಿದೆ…",
  "offers.moreFailed": "ಇನ್ನಷ್ಟು ತರಲಾಗಲಿಲ್ಲ.",
  "offers.unavailable":
    "ಉತ್ಪನ್ನಗಳು ಮತ್ತು ಸೇವೆಗಳನ್ನು ತರಲಾಗಲಿಲ್ಲ. " +
    "ಸ್ವಲ್ಪ ಸಮಯದ ನಂತರ ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ.",
  "offers.metaTitle": "{name}: ಉತ್ಪನ್ನಗಳು ಮತ್ತು ಸೇವೆಗಳು | itsNearby",
  "offer.listedUntil": "{date} ವರೆಗೆ ಪಟ್ಟಿಯಲ್ಲಿರುತ್ತದೆ",
  // Begins with the words on the link, so a person can say what they see (WCAG 2.5.3).
  "a11y.offersSeeAll": "ಎಲ್ಲವನ್ನೂ ನೋಡಿ: {name}, ಉತ್ಪನ್ನಗಳು ಮತ್ತು ಸೇವೆಗಳು",
  "a11y.offersAdded": "ಹೊಸದಾಗಿ {count} ಸೇರಿಸಲಾಗಿದೆ",
};
