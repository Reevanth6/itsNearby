// The owner's rental form (ST-110, DEC-085); `copy-provider.ts` spreads it into its tables. Kannada
// strings are drafts under DEC-031, wrapped by hand (CS-31).

export const englishRental = {
  "wp.rental.legend": "Rent",
  "wp.rental.per": "Per",
  "wp.rental.per.hour": "Hour",
  "wp.rental.per.day": "Day",
  "wp.rental.per.week": "Week",
  "wp.rental.per.month": "Month",
  "wp.rental.amount": "Rent (₹)",
  "wp.rental.isLowest": "This is the lowest rent; it can be more",
  "wp.rental.terms": "Shortest rental and deposit",
  "wp.rental.minimum": "Shortest rental (optional)",
  "wp.rental.minimumPeriod": "Counted in",
  "wp.rental.minimumPeriod.choose": "Choose",
  "wp.rental.deposit": "Deposit (optional)",
  "wp.rental.depositHint": "You collect it yourself. {brand} never takes a deposit.",
  "wp.rental.bringLegend": "What the customer must bring",
  "wp.rental.drivingLicence": "Driving licence",
  "wp.rental.idProof": "ID proof (such as Aadhaar or passport)",
  "wp.rental.addressProof": "Address proof",
  "wp.rental.bring": "Anything else (optional)",
} as const;

export type RentalCopyKey = keyof typeof englishRental;

// prettier-ignore
export const kannadaRental: Record<RentalCopyKey, string> = {
  "wp.rental.legend": "ಬಾಡಿಗೆ",
  "wp.rental.per": "ಪ್ರತಿ",
  "wp.rental.per.hour": "ಗಂಟೆ",
  "wp.rental.per.day": "ದಿನ",
  "wp.rental.per.week": "ವಾರ",
  "wp.rental.per.month": "ತಿಂಗಳು",
  "wp.rental.amount": "ಬಾಡಿಗೆ (₹)",
  "wp.rental.isLowest": "ಇದು ಕನಿಷ್ಠ ಬಾಡಿಗೆ; ಹೆಚ್ಚೂ ಆಗಬಹುದು",
  "wp.rental.terms": "ಕನಿಷ್ಠ ಅವಧಿ ಮತ್ತು ಠೇವಣಿ",
  "wp.rental.minimum": "ಕನಿಷ್ಠ ಬಾಡಿಗೆ ಅವಧಿ (ಐಚ್ಛಿಕ)",
  "wp.rental.minimumPeriod": "ಅಳತೆ",
  "wp.rental.minimumPeriod.choose": "ಆರಿಸಿ",
  "wp.rental.deposit": "ಠೇವಣಿ (ಐಚ್ಛಿಕ)",
  "wp.rental.depositHint": "ಠೇವಣಿಯನ್ನು ನೀವೇ ಪಡೆಯುತ್ತೀರಿ. {brand} ಎಂದೂ ಠೇವಣಿ ಪಡೆಯುವುದಿಲ್ಲ.",
  "wp.rental.bringLegend": "ಗ್ರಾಹಕರು ತರಬೇಕಾದದ್ದು",
  "wp.rental.drivingLicence": "ಚಾಲನಾ ಪರವಾನಗಿ",
  "wp.rental.idProof": "ಗುರುತಿನ ಪುರಾವೆ (ಆಧಾರ್ ಅಥವಾ ಪಾಸ್‌ಪೋರ್ಟ್‌ನಂತಹ)",
  "wp.rental.addressProof": "ವಿಳಾಸದ ಪುರಾವೆ",
  "wp.rental.bring": "ಬೇರೆ ಏನಾದರೂ (ಐಚ್ಛಿಕ)",
};
