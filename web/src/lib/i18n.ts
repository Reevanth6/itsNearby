// English + Kannada copy (D013, 02 §2). Keys mirror the copy keys in ReqSec/02; err.* follow the
// API error codes. Kannada strings are drafts until the native-speaker review (02 §2.1, NFR-11).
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
  "home.allCategories": "All categories",
  "categories.title": "All categories",
  "categories.breadcrumb": "Breadcrumb",
  "categories.search": "Search categories",
  "categories.matching": "Categories matching “{q}”",
  "categories.noMatch": "No categories match “{q}”.",
  "categories.empty": "No categories here yet.",
  "categories.unavailable": "We couldn't load categories. Try again shortly.",
  "trust.notConfirmed": "Product availability not confirmed",
  "nav.provider": "For businesses",
  "nav.otherLanguage": "ಕನ್ನಡ",
  "nav.signIn": "Sign in",
  "nav.signOut": "Sign out",
  "signin.title": "Sign in",
  "signin.intro": "We'll send a 6-digit code to your mobile number.",
  "signin.phone.label": "Mobile number",
  "signin.phone.invalid": "Enter a 10-digit Indian mobile number starting with 6, 7, 8 or 9.",
  "signin.consent.legal": "I accept the Terms of Use and the Privacy Notice",
  "signin.consent.legalRequired": "Accept the Terms of Use and the Privacy Notice to continue.",
  "signin.consent.age": "I am 18 or older",
  "signin.consent.ageRequired":
    "You need to be 18 or older to create an account. You can still search and browse.",
  "signin.link.terms": "Terms of Use",
  "signin.link.privacy": "Privacy Notice",
  "signin.browse": "Continue browsing",
  "signin.sendCode": "Send code",
  "signin.code.label": "6-digit code",
  "signin.code.sentTo": "We sent a code to {phone}.",
  "signin.code.invalidFormat": "Enter the 6-digit code.",
  "signin.verify": "Verify and sign in",
  "signin.resend": "Resend code",
  "signin.resendIn": "Resend code in {seconds} s",
  "signin.newCode": "Get a new code",
  "signin.resent": "A new code is on its way.",
  "signin.changeNumber": "Change number",
  "err.OTP_INVALID": "Incorrect code. {n} attempts left.",
  "err.OTP_INVALID_ONE": "Incorrect code. 1 attempt left.",
  "err.OTP_EXPIRED": "Code expired. Request a new one.",
  "err.OTP_ATTEMPTS_USED": "No attempts left. Request a new code.",
  "err.OTP_RATE_LIMITED": "Too many attempts. Try again in {seconds} s.",
  "err.OTP_DELIVERY_FAILED": "Couldn't send SMS. Try again shortly.",
  "err.ACCOUNT_UNAVAILABLE": "This account can't sign in.",
  "err.NETWORK": "We couldn't reach itsNearby. Check your connection and try again.",
  "err.GENERIC": "Something went wrong. Try again.",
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
  "home.allCategories": "ಎಲ್ಲಾ ವರ್ಗಗಳು",
  "categories.title": "ಎಲ್ಲಾ ವರ್ಗಗಳು",
  "categories.breadcrumb": "ಪುಟದ ಹಾದಿ",
  "categories.search": "ವರ್ಗಗಳನ್ನು ಹುಡುಕಿ",
  "categories.matching": "“{q}” ಗೆ ಹೊಂದುವ ವರ್ಗಗಳು",
  "categories.noMatch": "“{q}” ಗೆ ಹೊಂದುವ ವರ್ಗಗಳಿಲ್ಲ.",
  "categories.empty": "ಇಲ್ಲಿ ಇನ್ನೂ ವರ್ಗಗಳಿಲ್ಲ.",
  "categories.unavailable": "ವರ್ಗಗಳನ್ನು ತೆರೆಯಲಾಗಲಿಲ್ಲ. ಸ್ವಲ್ಪ ಸಮಯದ ನಂತರ ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ.",
  "trust.notConfirmed": "ಉತ್ಪನ್ನದ ಲಭ್ಯತೆ ದೃಢೀಕರಿಸಲಾಗಿಲ್ಲ",
  "nav.provider": "ವ್ಯಾಪಾರಗಳಿಗಾಗಿ",
  "nav.otherLanguage": "English",
  "nav.signIn": "ಸೈನ್ ಇನ್",
  "nav.signOut": "ಸೈನ್ ಔಟ್",
  "signin.title": "ಸೈನ್ ಇನ್ ಮಾಡಿ",
  "signin.intro": "ನಿಮ್ಮ ಮೊಬೈಲ್ ಸಂಖ್ಯೆಗೆ 6 ಅಂಕಿಯ ಕೋಡ್ ಕಳುಹಿಸುತ್ತೇವೆ.",
  "signin.phone.label": "ಮೊಬೈಲ್ ಸಂಖ್ಯೆ",
  "signin.phone.invalid": "6, 7, 8 ಅಥವಾ 9 ರಿಂದ ಆರಂಭವಾಗುವ 10 ಅಂಕಿಯ ಭಾರತೀಯ ಮೊಬೈಲ್ ಸಂಖ್ಯೆಯನ್ನು ನಮೂದಿಸಿ.",
  "signin.consent.legal": "ಬಳಕೆಯ ನಿಯಮಗಳು ಮತ್ತು ಗೌಪ್ಯತಾ ಸೂಚನೆಯನ್ನು ನಾನು ಒಪ್ಪುತ್ತೇನೆ",
  "signin.consent.legalRequired": "ಮುಂದುವರಿಯಲು ಬಳಕೆಯ ನಿಯಮಗಳು ಮತ್ತು ಗೌಪ್ಯತಾ ಸೂಚನೆಯನ್ನು ಒಪ್ಪಿಕೊಳ್ಳಿ.",
  "signin.consent.age": "ನನಗೆ 18 ಅಥವಾ ಅದಕ್ಕಿಂತ ಹೆಚ್ಚು ವಯಸ್ಸಾಗಿದೆ",
  "signin.consent.ageRequired":
    "ಖಾತೆ ತೆರೆಯಲು ನಿಮಗೆ 18 ಅಥವಾ ಅದಕ್ಕಿಂತ ಹೆಚ್ಚು ವಯಸ್ಸಾಗಿರಬೇಕು. ನೀವು ಈಗಲೂ ಹುಡುಕಬಹುದು ಮತ್ತು ನೋಡಬಹುದು.",
  "signin.link.terms": "ಬಳಕೆಯ ನಿಯಮಗಳು",
  "signin.link.privacy": "ಗೌಪ್ಯತಾ ಸೂಚನೆ",
  "signin.browse": "ಬ್ರೌಸ್ ಮಾಡುವುದನ್ನು ಮುಂದುವರಿಸಿ",
  "signin.sendCode": "ಕೋಡ್ ಕಳುಹಿಸಿ",
  "signin.code.label": "6 ಅಂಕಿಯ ಕೋಡ್",
  "signin.code.sentTo": "{phone} ಗೆ ಕೋಡ್ ಕಳುಹಿಸಿದ್ದೇವೆ.",
  "signin.code.invalidFormat": "6 ಅಂಕಿಯ ಕೋಡ್ ನಮೂದಿಸಿ.",
  "signin.verify": "ಪರಿಶೀಲಿಸಿ ಮತ್ತು ಸೈನ್ ಇನ್ ಮಾಡಿ",
  "signin.resend": "ಕೋಡ್ ಮತ್ತೆ ಕಳುಹಿಸಿ",
  "signin.resendIn": "{seconds} ಸೆಕೆಂಡುಗಳಲ್ಲಿ ಕೋಡ್ ಮತ್ತೆ ಕಳುಹಿಸಿ",
  "signin.newCode": "ಹೊಸ ಕೋಡ್ ಪಡೆಯಿರಿ",
  "signin.resent": "ಹೊಸ ಕೋಡ್ ಕಳುಹಿಸಲಾಗುತ್ತಿದೆ.",
  "signin.changeNumber": "ಸಂಖ್ಯೆ ಬದಲಿಸಿ",
  "err.OTP_INVALID": "ತಪ್ಪಾದ ಕೋಡ್. ಇನ್ನೂ {n} ಪ್ರಯತ್ನಗಳು ಉಳಿದಿವೆ.",
  "err.OTP_INVALID_ONE": "ತಪ್ಪಾದ ಕೋಡ್. ಇನ್ನೂ 1 ಪ್ರಯತ್ನ ಉಳಿದಿದೆ.",
  "err.OTP_EXPIRED": "ಕೋಡ್ ಅವಧಿ ಮುಗಿದಿದೆ. ಹೊಸ ಕೋಡ್ ಕೇಳಿ.",
  "err.OTP_ATTEMPTS_USED": "ಪ್ರಯತ್ನಗಳು ಮುಗಿದಿವೆ. ಹೊಸ ಕೋಡ್ ಕೇಳಿ.",
  "err.OTP_RATE_LIMITED": "ಹಲವು ಪ್ರಯತ್ನಗಳು. {seconds} ಸೆಕೆಂಡುಗಳ ನಂತರ ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ.",
  "err.OTP_DELIVERY_FAILED": "SMS ಕಳುಹಿಸಲಾಗಲಿಲ್ಲ. ಸ್ವಲ್ಪ ಸಮಯದ ನಂತರ ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ.",
  "err.ACCOUNT_UNAVAILABLE": "ಈ ಖಾತೆಯಿಂದ ಸೈನ್ ಇನ್ ಮಾಡಲಾಗುವುದಿಲ್ಲ.",
  "err.NETWORK": "itsNearby ಅನ್ನು ತಲುಪಲಾಗಲಿಲ್ಲ. ನಿಮ್ಮ ಸಂಪರ್ಕವನ್ನು ಪರಿಶೀಲಿಸಿ ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ.",
  "err.GENERIC": "ಏನೋ ತಪ್ಪಾಗಿದೆ. ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ.",
};

const dictionaries: Record<Locale, Record<CopyKey, string>> = { en: english, kn: kannada };

export function t(locale: Locale, key: CopyKey): string {
  return dictionaries[locale][key];
}

/** Copy with {placeholders} filled in, e.g. format(t(locale, "err.OTP_INVALID"), { n: 3 }). */
export function format(text: string, values: Record<string, string | number>): string {
  return text.replace(/\{(\w+)\}/g, (placeholder, name: string) =>
    Object.hasOwn(values, name) ? String(values[name]) : placeholder,
  );
}

/** The locale a language switch links to. */
export function otherLocale(locale: Locale): Locale {
  return locale === "en" ? "kn" : "en";
}
