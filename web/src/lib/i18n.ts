// English + Kannada copy (D013, 02 §2). Keys mirror the copy keys in ReqSec/02.
export const locales = ["en", "kn"] as const;
export type Locale = (typeof locales)[number];

export const isLocale = (value: string): value is Locale =>
  (locales as readonly string[]).includes(value);

const english = {
  "app.name": "itsNearby",
  "home.tagline": "Find products, shops and services near you in Bengaluru",
  "search.placeholder": "Search a product, service or shop",
  "search.button": "Search",
  "search.comingSoon": "Search results are coming soon.",
  "home.categories": "Browse categories",
  "home.noCategories": "Categories will appear once the API is running.",
  "trust.notConfirmed": "Product availability not confirmed",
  "nav.provider": "For businesses",
  "nav.otherLanguage": "ಕನ್ನಡ",
} as const;

export type CopyKey = keyof typeof english;

// Typed against the English keys: a missing Kannada string is a compile error, never a silent fallback.
const kannada: Record<CopyKey, string> = {
  "app.name": "itsNearby",
  "home.tagline": "ಬೆಂಗಳೂರಿನಲ್ಲಿ ನಿಮ್ಮ ಹತ್ತಿರದ ಉತ್ಪನ್ನಗಳು, ಅಂಗಡಿಗಳು ಮತ್ತು ಸೇವೆಗಳನ್ನು ಹುಡುಕಿ",
  "search.placeholder": "ಉತ್ಪನ್ನ, ಸೇವೆ ಅಥವಾ ಅಂಗಡಿಯನ್ನು ಹುಡುಕಿ",
  "search.button": "ಹುಡುಕಿ",
  "search.comingSoon": "ಹುಡುಕಾಟ ಫಲಿತಾಂಶಗಳು ಶೀಘ್ರದಲ್ಲೇ ಬರಲಿವೆ.",
  "home.categories": "ವರ್ಗಗಳನ್ನು ನೋಡಿ",
  "home.noCategories": "API ಚಾಲನೆಯಲ್ಲಿದ್ದಾಗ ವರ್ಗಗಳು ಕಾಣಿಸುತ್ತವೆ.",
  "trust.notConfirmed": "ಉತ್ಪನ್ನದ ಲಭ್ಯತೆ ದೃಢೀಕರಿಸಲಾಗಿಲ್ಲ",
  "nav.provider": "ವ್ಯಾಪಾರಗಳಿಗಾಗಿ",
  "nav.otherLanguage": "English",
};

const dictionaries: Record<Locale, Record<CopyKey, string>> = { en: english, kn: kannada };

export function t(locale: Locale, key: CopyKey): string {
  return dictionaries[locale][key];
}

/** The locale a language switch links to. */
export function otherLocale(locale: Locale): Locale {
  return locale === "en" ? "kn" : "en";
}
