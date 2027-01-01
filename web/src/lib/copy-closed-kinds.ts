// Who can't join yet, why, and who close to them can (BUG-081; DEC-078, 08 §5): one set of
// words for the "For businesses" page and for the form's category search. The Kannada is a draft
// (ST-106).

export const englishClosedKinds = {
  "wp.closed.MEDICAL.names": "Doctors' clinics, dentists, hospitals, Ayurveda and homeopathy",
  "wp.closed.MEDICAL.why": "We can't check a medical registration yet.",
  "wp.closed.MEDICAL.instead": "Medicine shops, opticians and vets can join.",
  "wp.closed.HOME_FOOD.names": "Home-made food and tiffin",
  "wp.closed.HOME_FOOD.why": "We can't check a food licence (FSSAI) yet.",
  "wp.closed.HOME_FOOD.instead": "Restaurants, bakeries and caterers can join.",
  "wp.closed.HOME_HELP.names": "Maids, cooks, nannies, elder care and personal drivers",
  "wp.closed.HOME_HELP.why": "We can't check the identity of people in these jobs yet.",
  "wp.closed.HOME_HELP.instead": "Day care centres and manpower agencies can join.",
  "wp.closed.TUTORS.names": "Home tutors",
  "wp.closed.TUTORS.why": "We can't check the identity of home tutors yet.",
  "wp.closed.TUTORS.instead": "Tuition centres and other classes can join.",
  "wp.closed.SPA.names": "Spas and massage",
  "wp.closed.SPA.why": "They need extra checks that we can't make yet.",
  "wp.closed.SPA.instead": "Salons, beauty parlours and gyms can join.",
  "wp.closed.REAL_ESTATE.names": "Real-estate agents",
  "wp.closed.REAL_ESTATE.why": "We can't check a RERA registration yet.",
  "wp.closed.REAL_ESTATE.instead": "PGs, hostels and service apartments can join.",
  "wp.closed.MONEY.names": "Banks, money exchange and gold loans",
  "wp.closed.MONEY.why": "We can't check an RBI licence yet.",
  "wp.closed.MONEY.instead": "Tax consultants and insurance agents can join.",
  "wp.closed.LAWYERS.names": "Lawyers and notaries",
  "wp.closed.LAWYERS.why": "We're checking how the rules for lawyers let us list them.",
  "wp.closed.LAWYERS.instead": "Insurance agents and translators can join.",
  "wp.closed.DOCUMENTS.names": "RTO and other document agents",
  "wp.closed.DOCUMENTS.why":
    "Their page must say that they aren't a government office, and ours can't say it yet.",
  "wp.closed.DOCUMENTS.instead": "Driving schools can join.",
  "wp.closed.seeWho": "See who can join (opens in a new tab)",
} as const;

export type ClosedKindsCopyKey = keyof typeof englishClosedKinds;

// Prettier counts Kannada's vowel signs as no width, so it joins lines that are over 100 characters
// (CS-31) back into one; this table is wrapped by hand.
// prettier-ignore
export const kannadaClosedKinds: Record<ClosedKindsCopyKey, string> = {
  "wp.closed.MEDICAL.names": "ವೈದ್ಯರ ಕ್ಲಿನಿಕ್, ದಂತ ವೈದ್ಯರು, ಆಸ್ಪತ್ರೆ, ಆಯುರ್ವೇದ ಮತ್ತು ಹೋಮಿಯೋಪತಿ",
  "wp.closed.MEDICAL.why": "ವೈದ್ಯಕೀಯ ನೋಂದಣಿಯನ್ನು ನಾವು ಇನ್ನೂ ಪರಿಶೀಲಿಸಲು ಆಗುವುದಿಲ್ಲ.",
  "wp.closed.MEDICAL.instead": "ಔಷಧಿ ಅಂಗಡಿ, ಕನ್ನಡಕದ ಅಂಗಡಿ ಮತ್ತು ಪಶುವೈದ್ಯರು ಸೇರಬಹುದು.",
  "wp.closed.HOME_FOOD.names": "ಮನೆಯಲ್ಲಿ ಮಾಡಿದ ಊಟ ಮತ್ತು ಟಿಫಿನ್",
  "wp.closed.HOME_FOOD.why": "ಆಹಾರ ಪರವಾನಗಿಯನ್ನು (FSSAI) ನಾವು ಇನ್ನೂ ಪರಿಶೀಲಿಸಲು ಆಗುವುದಿಲ್ಲ.",
  "wp.closed.HOME_FOOD.instead": "ಹೋಟೆಲ್, ಬೇಕರಿ ಮತ್ತು ಕೇಟರಿಂಗ್ ಸೇರಬಹುದು.",
  "wp.closed.HOME_HELP.names": "ಮನೆಗೆಲಸದವರು, ಅಡುಗೆಯವರು, ಮಕ್ಕಳ ಮತ್ತು ಹಿರಿಯರ ಆರೈಕೆ, ಖಾಸಗಿ ಚಾಲಕರು",
  "wp.closed.HOME_HELP.why": "ಈ ಕೆಲಸ ಮಾಡುವವರ ಗುರುತನ್ನು ನಾವು ಇನ್ನೂ ಪರಿಶೀಲಿಸಲು ಆಗುವುದಿಲ್ಲ.",
  "wp.closed.HOME_HELP.instead": "ಡೇ ಕೇರ್ ಮತ್ತು ಮ್ಯಾನ್‌ಪವರ್ ಏಜೆನ್ಸಿಗಳು ಸೇರಬಹುದು.",
  "wp.closed.TUTORS.names": "ಮನೆ ಪಾಠದ ಶಿಕ್ಷಕರು",
  "wp.closed.TUTORS.why": "ಮನೆ ಪಾಠದ ಶಿಕ್ಷಕರ ಗುರುತನ್ನು ನಾವು ಇನ್ನೂ ಪರಿಶೀಲಿಸಲು ಆಗುವುದಿಲ್ಲ.",
  "wp.closed.TUTORS.instead": "ಟ್ಯೂಷನ್ ಕೇಂದ್ರ ಮತ್ತು ಇತರ ತರಗತಿಗಳು ಸೇರಬಹುದು.",
  "wp.closed.SPA.names": "ಸ್ಪಾ ಮತ್ತು ಮಸಾಜ್",
  "wp.closed.SPA.why": "ಇವುಗಳಿಗೆ ಬೇಕಾದ ಹೆಚ್ಚಿನ ಪರಿಶೀಲನೆಯನ್ನು ನಾವು ಇನ್ನೂ ಮಾಡಲು ಆಗುವುದಿಲ್ಲ.",
  "wp.closed.SPA.instead": "ಸಲೂನ್, ಬ್ಯೂಟಿ ಪಾರ್ಲರ್ ಮತ್ತು ಜಿಮ್ ಸೇರಬಹುದು.",
  "wp.closed.REAL_ESTATE.names": "ರಿಯಲ್ ಎಸ್ಟೇಟ್ ಏಜೆಂಟರು",
  "wp.closed.REAL_ESTATE.why": "RERA ನೋಂದಣಿಯನ್ನು ನಾವು ಇನ್ನೂ ಪರಿಶೀಲಿಸಲು ಆಗುವುದಿಲ್ಲ.",
  "wp.closed.REAL_ESTATE.instead": "ಪಿಜಿ, ಹಾಸ್ಟೆಲ್ ಮತ್ತು ಸರ್ವಿಸ್ ಅಪಾರ್ಟ್‌ಮೆಂಟ್ ಸೇರಬಹುದು.",
  "wp.closed.MONEY.names": "ಬ್ಯಾಂಕ್, ಹಣ ವಿನಿಮಯ ಮತ್ತು ಚಿನ್ನದ ಸಾಲ",
  "wp.closed.MONEY.why": "RBI ಪರವಾನಗಿಯನ್ನು ನಾವು ಇನ್ನೂ ಪರಿಶೀಲಿಸಲು ಆಗುವುದಿಲ್ಲ.",
  "wp.closed.MONEY.instead": "ತೆರಿಗೆ ಸಲಹೆಗಾರರು ಮತ್ತು ವಿಮಾ ಏಜೆಂಟರು ಸೇರಬಹುದು.",
  "wp.closed.LAWYERS.names": "ವಕೀಲರು ಮತ್ತು ನೋಟರಿಗಳು",
  "wp.closed.LAWYERS.why": "ವಕೀಲರ ನಿಯಮಗಳ ಪ್ರಕಾರ ಅವರನ್ನು ಹೇಗೆ ಪಟ್ಟಿ ಮಾಡಬಹುದು ಎಂದು ಪರಿಶೀಲಿಸುತ್ತಿದ್ದೇವೆ.",
  "wp.closed.LAWYERS.instead": "ವಿಮಾ ಏಜೆಂಟರು ಮತ್ತು ಅನುವಾದಕರು ಸೇರಬಹುದು.",
  "wp.closed.DOCUMENTS.names": "RTO ಮತ್ತು ಇತರ ದಾಖಲೆ ಏಜೆಂಟರು",
  "wp.closed.DOCUMENTS.why":
    "ಇದು ಸರ್ಕಾರಿ ಕಚೇರಿ ಅಲ್ಲ ಎಂದು ಇವರ ಪುಟದಲ್ಲಿ ಹೇಳಬೇಕು, ಅದು ಇನ್ನೂ ಸಾಧ್ಯವಿಲ್ಲ.",
  "wp.closed.DOCUMENTS.instead": "ಡ್ರೈವಿಂಗ್ ಸ್ಕೂಲ್ ಸೇರಬಹುದು.",
  "wp.closed.seeWho": "ಯಾರು ಸೇರಬಹುದು ನೋಡಿ (ಹೊಸ ಟ್ಯಾಬ್‌ನಲ್ಲಿ ತೆರೆಯುತ್ತದೆ)",
};
