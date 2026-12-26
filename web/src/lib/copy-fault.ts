// Copy for a page that failed (ST-088) and for an address that no page has (ST-092), which i18n.ts
// spreads into its tables. Kannada strings are drafts under DEC-031.

export const englishFault = {
  "fault.title": "Something went wrong",
  "fault.text": "We couldn't show this page. The fault is ours, not yours.",
  "fault.unsaved": "Changes you hadn't saved may be lost.",
  "fault.home": "Go to the home page",
  "missing.title": "We can't find this page",
  "missing.text": "The address may be wrong, or the page is no longer here.",
  "missing.search": "Go to search",
} as const;

export const kannadaFault: Record<keyof typeof englishFault, string> = {
  "fault.title": "ಏನೋ ತಪ್ಪಾಗಿದೆ",
  "fault.text": "ಈ ಪುಟವನ್ನು ತೋರಿಸಲಾಗಲಿಲ್ಲ. ತಪ್ಪು ನಮ್ಮದು, ನಿಮ್ಮದಲ್ಲ.",
  "fault.unsaved": "ನೀವು ಉಳಿಸದ ಬದಲಾವಣೆಗಳು ಕಳೆದುಹೋಗಿರಬಹುದು.",
  "fault.home": "ಮುಖಪುಟಕ್ಕೆ ಹೋಗಿ",
  "missing.title": "ಈ ಪುಟ ಸಿಗಲಿಲ್ಲ",
  "missing.text": "ವಿಳಾಸ ತಪ್ಪಾಗಿರಬಹುದು, ಅಥವಾ ಪುಟ ಈಗ ಇಲ್ಲಿ ಇಲ್ಲ.",
  "missing.search": "ಹುಡುಕಾಟಕ್ಕೆ ಹೋಗಿ",
};
