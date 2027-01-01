// The words of the customer pages' frame: the header's list, and the legal pages and the complaint
// form in the footer and at sign-in (LEG-01, LEG-04; BUG-052), which i18n.ts spreads into its
// tables. The pages themselves are in English (DEC-047). Kannada strings are drafts until the
// native-speaker review (ST-106).

export const englishSite = {
  "nav.label": "Main menu",
  "legal.title": "Legal",
  "legal.inEnglish": "These pages are in English.",
  "legal.terms": "Terms of Use",
  "legal.privacy": "Privacy Notice",
  "legal.officer": "Grievance Officer",
  "legal.grievance": "Raise or check a grievance",
  "legal.about": "About and contact",
  "legal.ranking": "How results are ordered",
  "legal.runBy": "Run by {name}",
} as const;

export const kannadaSite: Record<keyof typeof englishSite, string> = {
  "nav.label": "ಮುಖ್ಯ ಮೆನು",
  "legal.title": "ಕಾನೂನು ಮಾಹಿತಿ",
  "legal.inEnglish": "ಈ ಪುಟಗಳು ಇಂಗ್ಲಿಷ್‌ನಲ್ಲಿವೆ.",
  "legal.terms": "ಬಳಕೆಯ ನಿಯಮಗಳು",
  "legal.privacy": "ಗೌಪ್ಯತಾ ಸೂಚನೆ",
  "legal.officer": "ಕುಂದುಕೊರತೆ ಅಧಿಕಾರಿ",
  "legal.grievance": "ದೂರು ಸಲ್ಲಿಸಿ ಅಥವಾ ದೂರಿನ ಸ್ಥಿತಿ ನೋಡಿ",
  "legal.about": "ನಮ್ಮ ಬಗ್ಗೆ ಮತ್ತು ಸಂಪರ್ಕ",
  "legal.ranking": "ಫಲಿತಾಂಶಗಳ ಕ್ರಮ ಹೇಗೆ",
  "legal.runBy": "ನಡೆಸುವವರು: {name}",
};
