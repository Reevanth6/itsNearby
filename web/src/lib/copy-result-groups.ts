// Copy for the headings the results come under (DEC-114) and what is said with them, which i18n.ts
// spreads into its tables.

export const englishResultGroups = {
  "results.group.NAMED": "Confirmed by providers",
  "results.group.BUSINESS": "Businesses and services",
  "results.group.RELATED": "Related results",
  "results.group.MAY_SELL": "Businesses that may sell this",
  "results.noneConfirmed": "No provider has confirmed this item nearby",
  "results.maySellInfo":
    "These shops sell this kind of product. They have not confirmed this item.",
} as const;

export const kannadaResultGroups: Record<keyof typeof englishResultGroups, string> = {
  "results.group.NAMED": "ಪೂರೈಕೆದಾರರು ದೃಢೀಕರಿಸಿದವು",
  "results.group.BUSINESS": "ವ್ಯಾಪಾರಗಳು ಮತ್ತು ಸೇವೆಗಳು",
  // English until Kannada work resumes (DEC-071)
  "results.group.RELATED": "Related results",
  "results.group.MAY_SELL": "ಇದನ್ನು ಮಾರಬಹುದಾದ ವ್ಯಾಪಾರಗಳು",
  "results.noneConfirmed": "ಹತ್ತಿರದ ಯಾವ ಪೂರೈಕೆದಾರರೂ ಈ ವಸ್ತುವನ್ನು ದೃಢೀಕರಿಸಿಲ್ಲ",
  "results.maySellInfo": "ಈ ಅಂಗಡಿಗಳು ಇಂತಹ ಉತ್ಪನ್ನಗಳನ್ನು ಮಾರುತ್ತವೆ. ಈ ವಸ್ತುವನ್ನು ಅವು ದೃಢೀಕರಿಸಿಲ್ಲ.",
};
