import { BRAND_NAME } from "./brand";

// Copy of "For businesses" (SCR-WC-13, BUG-051): what a listing is, that it is free (ENT-01), that
// no payment changes the order of results (D010), and how to start. Only what is built is said
// (design §2; marketing's claims list), but for one sentence: an advertisement, when we add one, is
// marked and stands apart (DEC-114). Kannada is on hold (owner, 2026-12-13): English stands in.

export const englishBusiness = {
  "business.title": "List your shop or service for free",
  "business.intro":
    `${BRAND_NAME} is for businesses in Bengaluru. When people nearby search for what you sell ` +
    "or do, they see your prices and hours, and call you themselves.",
  "business.start": "List your business",
  "business.signIn": "Sign in to list your business",
  "business.manage": "Already run your listing here? Manage your business",
  "business.what": "What you get",
  "business.free.title": "Free, and stays free",
  "business.free.body":
    "Your products and services with prices, your hours, and whether you're open or busy now, " +
    "for up to 5 branches. None of it needs a payment.",
  "business.direct.title": "Customers call you directly",
  "business.direct.body":
    `No commission, and nobody in between. ${BRAND_NAME} takes no orders ` + "and no payments.",
  "business.fair.title": "The order of results can't be bought",
  "business.fair.body":
    "Results are ordered by how well they match, how near they are, how recently the shop " +
    "confirmed its details, whether we checked who runs it and how complete its listing is. " +
    "Payment never changes that order. When we add advertisements, each will be marked “Ad” and " +
    "shown apart from the normal results.",
  // LOC-05: true only of a business that goes to its customers.
  "business.home.title": "Work from home and visit customers? Your address stays private",
  "business.home.body":
    "Customers see the areas you serve, never your address. If they come to you instead, your " +
    "address is shown.",
  "business.how": "How to start",
  "business.step1.title": "Sign in with your mobile number",
  "business.step1.body": "We send a 6-digit code to your WhatsApp. There is no password.",
  "business.step2.title": "Find your business, or add it",
  "business.step2.body":
    `If it is already on ${BRAND_NAME}, claim it. If not, add its name and what you sell or do. ` +
    "Some kinds of business can't join yet, such as doctors' clinics, home tutors and home-made " +
    "food. Who can join is below.",
  "business.step3.title": "Show that you run it",
  "business.step3.body":
    "Upload one document and one photo of your shop front. If you have no shop, for example " +
    "because you work from home or go to your customers, send a photo " +
    "of your tools or of you at work instead. We usually check them within 3 working days.",
  "business.step3.documents":
    "One of these documents: GST certificate, shop and establishment registration, trade " +
    "licence, Udyam registration certificate, or an electricity or water bill with the shop's " +
    "address.",
  "business.step4.title": "Add your details and publish",
  "business.step4.body":
    "Your address or the areas you serve, your phone number, hours and prices. Then customers " +
    "can find you.",
  "business.who": "Who can join",
  "business.who.can":
    "Most shops and services in Bengaluru: shops, repairs, home services, salons, classes, " +
    "restaurants, PGs, rentals and many more.",
  "business.who.notYet": "Who can't join yet, and why",
  "business.who.notYet.body":
    "Please don't list one of these as another kind of business. We'll open them later.",
  "business.who.never": "Never allowed",
  "business.who.never.body":
    "Alcohol, tobacco and vapes, weapons, adult services, gambling, money-lending without a " +
    "licence, and anything illegal.",
};

export const kannadaBusiness: Record<keyof typeof englishBusiness, string> = {
  ...englishBusiness,
};
