import { BRAND_NAME } from "./brand";

// The QR standee's copy (ST-098, DEC-083). `wp.standee.print.*` is what the paper says; it is
// printed in English while Kannada isn't offered (DEC-071). Kannada strings are drafts (DEC-031).

export const englishStandee = {
  "wp.standee.title": "QR standee",
  "wp.standee.pageTitle": `QR standee – {branch} – {business} – ${BRAND_NAME}`,
  "wp.standee.about":
    "Print a page for your counter or wall. Customers scan it to see your prices and hours.",
  "wp.standee.make": "Make a QR standee",
  "wp.standee.notYet":
    "You can make one once we have verified your business and customers can see this branch.",
  "wp.standee.size": "Size",
  "wp.standee.size.A5": "A5, for the counter",
  "wp.standee.size.A4": "A4, for the wall",
  "wp.standee.print": "Print or save as PDF",
  "wp.standee.printHint":
    "Print in colour at 100 %. Scan the code with your phone before you put it up.",
  "wp.standee.preview": "Your standee: {name}. {line}.",
  "wp.standee.nameHint":
    "The code keeps working if you change your business name. Print a new page to show the new " +
    "name.",
  "wp.standee.print.tagline": "Know your neighbour",
  "wp.standee.print.verified": "Verified business",
  "wp.standee.print.menu": "Scan for menu",
  "wp.standee.print.rental": "Scan for rental prices",
  "wp.standee.print.rooms": "Scan for rooms and rent",
  "wp.standee.print.shop": "Scan for prices and hours",
  "wp.standee.print.service": "Scan for services and prices",
  "wp.standee.print.poweredBy": "Powered by",
} as const;

export type StandeeCopyKey = keyof typeof englishStandee;

// prettier-ignore
export const kannadaStandee: Record<StandeeCopyKey, string> = {
  "wp.standee.title": "QR ಸ್ಟ್ಯಾಂಡೀ",
  "wp.standee.pageTitle": `QR ಸ್ಟ್ಯಾಂಡೀ – {branch} – {business} – ${BRAND_NAME}`,
  "wp.standee.about":
    "ನಿಮ್ಮ ಕೌಂಟರ್ ಅಥವಾ ಗೋಡೆಗೆ ಒಂದು ಪುಟ ಮುದ್ರಿಸಿ. ಗ್ರಾಹಕರು ಸ್ಕ್ಯಾನ್ ಮಾಡಿ ಬೆಲೆ ಮತ್ತು ಸಮಯ ನೋಡುತ್ತಾರೆ.",
  "wp.standee.make": "QR ಸ್ಟ್ಯಾಂಡೀ ಮಾಡಿ",
  "wp.standee.notYet":
    "ನಾವು ನಿಮ್ಮ ವ್ಯಾಪಾರವನ್ನು ಪರಿಶೀಲಿಸಿ, ಗ್ರಾಹಕರಿಗೆ ಈ ಶಾಖೆ ಕಾಣುವಂತಾದ ನಂತರ ಮಾಡಬಹುದು.",
  "wp.standee.size": "ಗಾತ್ರ",
  "wp.standee.size.A5": "A5, ಕೌಂಟರ್‌ಗೆ",
  "wp.standee.size.A4": "A4, ಗೋಡೆಗೆ",
  "wp.standee.print": "ಮುದ್ರಿಸಿ ಅಥವಾ PDF ಆಗಿ ಉಳಿಸಿ",
  "wp.standee.printHint":
    "ಬಣ್ಣದಲ್ಲಿ, 100 % ಗಾತ್ರದಲ್ಲಿ ಮುದ್ರಿಸಿ. ಹಾಕುವ ಮೊದಲು ನಿಮ್ಮ ಫೋನ್‌ನಿಂದ ಕೋಡ್ ಸ್ಕ್ಯಾನ್ ಮಾಡಿ ನೋಡಿ.",
  "wp.standee.preview": "ನಿಮ್ಮ ಸ್ಟ್ಯಾಂಡೀ: {name}. {line}.",
  "wp.standee.nameHint":
    "ವ್ಯಾಪಾರದ ಹೆಸರು ಬದಲಿಸಿದರೂ ಕೋಡ್ ಕೆಲಸ ಮಾಡುತ್ತದೆ. ಹೊಸ ಹೆಸರು ತೋರಿಸಲು ಹೊಸ ಪುಟ ಮುದ್ರಿಸಿ.",
  "wp.standee.print.tagline": "ನಿಮ್ಮ ನೆರೆಯವರನ್ನು ತಿಳಿಯಿರಿ",
  "wp.standee.print.verified": "ಪರಿಶೀಲಿಸಿದ ವ್ಯಾಪಾರ",
  "wp.standee.print.menu": "ಮೆನುಗಾಗಿ ಸ್ಕ್ಯಾನ್ ಮಾಡಿ",
  "wp.standee.print.rental": "ಬಾಡಿಗೆ ದರಗಳಿಗಾಗಿ ಸ್ಕ್ಯಾನ್ ಮಾಡಿ",
  // English until Kannada work resumes (DEC-071).
  "wp.standee.print.rooms": englishStandee["wp.standee.print.rooms"],
  "wp.standee.print.shop": "ಬೆಲೆ ಮತ್ತು ಸಮಯಕ್ಕಾಗಿ ಸ್ಕ್ಯಾನ್ ಮಾಡಿ",
  "wp.standee.print.service": "ಸೇವೆ ಮತ್ತು ಬೆಲೆಗಾಗಿ ಸ್ಕ್ಯಾನ್ ಮಾಡಿ",
  "wp.standee.print.poweredBy": "ಸೇವೆ:",
};
