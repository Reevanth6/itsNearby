// The trust labels and the price words a result card and a provider's catalog show (D012,
// ST-060 §13.6, ST-053 slice e1). Kept apart from i18n.ts for its size; i18n.ts spreads both
// into its dictionaries, so a missing Kannada key still fails the type check (NFR-11.4). The
// Kannada strings are drafts until the native-speaker review (ST-106).
export const englishTrust = {
  "trust.maySell": "May sell – not confirmed",
  "trust.notRecentlyConfirmed": "Not recently confirmed",
  "trust.providerConfirmed": "Provider confirmed",
  "trust.verifiedProvider": "Verified business",
  "trust.verifiedNote":
    "We checked who runs it, not its trade licences or the quality of its work.",
  "trust.verifiedMore": "What this means",
  "trust.unmanaged": "Not managed by owner",
  "trust.priceStartingAt": "Starting at ₹{amount}",
  "trust.priceHourly": "₹{amount}/hour",
  "trust.priceQuote": "Price on enquiry",
  "trust.priceRange": "₹{amount}–₹{max}",
  "trust.pricePerUnit": "{price} / {unit}",
  "trust.minHour": "Minimum 1 hour",
  "trust.minHours": "Minimum {hours} hours",
  "trust.mrp": "MRP ₹{mrp}",
  "trust.notConfirmed": "Product availability not confirmed",
} as const;

export const kannadaTrust: Record<keyof typeof englishTrust, string> = {
  "trust.maySell": "ಮಾರಬಹುದು – ದೃಢೀಕರಿಸಿಲ್ಲ",
  "trust.notRecentlyConfirmed": "ಇತ್ತೀಚೆಗೆ ದೃಢೀಕರಿಸಿಲ್ಲ",
  "trust.providerConfirmed": "ಪೂರೈಕೆದಾರರಿಂದ ದೃಢೀಕರಿಸಲಾಗಿದೆ",
  "trust.verifiedProvider": "ಪರಿಶೀಲಿತ ವ್ಯಾಪಾರ",
  "trust.verifiedNote": "ಇದನ್ನು ಯಾರು ನಡೆಸುತ್ತಾರೆ ಎಂದು ಪರಿಶೀಲಿಸಿದ್ದೇವೆ; ಪರವಾನಗಿಗಳನ್ನಾಗಲಿ ಕೆಲಸದ ಗುಣಮಟ್ಟವನ್ನಾಗಲಿ ಅಲ್ಲ.",
  "trust.verifiedMore": "ಇದರ ಅರ್ಥವೇನು",
  "trust.unmanaged": "ಮಾಲೀಕರಿಂದ ನಿರ್ವಹಿಸಲಾಗುತ್ತಿಲ್ಲ",
  "trust.priceStartingAt": "ಆರಂಭಿಕ ಬೆಲೆ ₹{amount}",
  "trust.priceHourly": "₹{amount}/ಗಂಟೆ",
  "trust.priceQuote": "ಬೆಲೆಗೆ ವಿಚಾರಿಸಿ",
  "trust.priceRange": "₹{amount}–₹{max}",
  "trust.pricePerUnit": "{price} / {unit}",
  "trust.minHour": "ಕನಿಷ್ಠ 1 ಗಂಟೆ",
  "trust.minHours": "ಕನಿಷ್ಠ {hours} ಗಂಟೆ",
  "trust.mrp": "ಎಂಆರ್‌ಪಿ ₹{mrp}",
  "trust.notConfirmed": "ಉತ್ಪನ್ನದ ಲಭ್ಯತೆ ದೃಢೀಕರಿಸಲಾಗಿಲ್ಲ",
};
