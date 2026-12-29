import { BRAND_NAME } from "./brand";

// "Your data" (ST-115, DEC-092 item 4; 02 SCR-MC-15): a person's file, and closing their account.
// What is said to go or stay is what the code does; the design's §5 names each line's test.

export const englishAccount = {
  "account.title": "Your data",
  "account.signedInAs": "Signed in as {phone}",
  "account.signIn": "Sign in to see your data",
  "account.loading": "Loading…",
  "account.failed": "We couldn't load this. Check your connection and try again.",
  "account.retry": "Try again",
  "account.file.title": "Download your data",
  "account.file.body":
    "One file with everything we hold about you: your account, recent searches, claims, shops " +
    "and complaints.",
  "account.file.leftOut":
    "Our staff's private notes and the photos and papers you sent are not in it. The file says " +
    "how to ask for a copy of your papers.",
  "account.file.get": "Get my data",
  "account.file.preparing": "Preparing your file…",
  "account.file.slow":
    "This takes longer than usual. Come back in a few minutes, or ask for it again.",
  "account.file.again": "Ask again",
  "account.file.ready": "Your file is ready until {date}",
  "account.file.download": "Download",
  "account.file.stays":
    "The file stays in this device's Downloads. Delete it there if others use this device.",
  "account.file.notYou": "Didn't ask for this file? Sign out of all devices from the Account menu.",
  "account.file.gone": "This file is no longer here. You can get a new one.",
  "account.delete.title": "Delete your account",
  "account.delete.body":
    "Your phone number, name, searches and complaints are deleted, and you are signed out " +
    "everywhere.",
  "account.delete.shops": "Your shops",
  "account.delete.STAYS_UNMANAGED":
    `Stays on ${BRAND_NAME} as "not managed by its owner". Its phone numbers are removed, and ` +
    "someone else may claim it.",
  "account.delete.fromHome":
    "You run it from home: its name and area stay too. After this, you can ask us to remove them.",
  "account.delete.STAYS_WITH_CO_OWNER": "Stays with its other owner.",
  "account.delete.STAYS_SUSPENDED": "Stays suspended, and nobody sees it.",
  "account.delete.REMOVED": "It was never published. It is removed.",
  "account.delete.stays": "What stays, and for how long",
  "account.delete.stays.shop": "Your shop's public page, with its name, texts and photos",
  "account.delete.stays.papers": "Papers and messages of a claim you submitted: 1 to 3 years",
  "account.delete.stays.claim":
    "That you claimed a business, when, and the result, without your name or number",
  "account.delete.stays.agreed":
    "That you agreed to our terms and deleted your account, without your name or number",
  "account.delete.stays.log": "A security record without your name: 3 years",
  "account.delete.stays.codes": "Your number in the record of sign-in codes: 1 day",
  "account.delete.button": "Delete my account",
  "account.delete.ask": "Delete your account?",
  "account.delete.forGood": "This can't be undone.",
  "account.delete.noOwner": `This can't be undone. {names} will have no owner on ${BRAND_NAME}.`,
  "account.delete.keep": "Keep my account",
  "account.delete.sendCode": "Send me a code to delete it",
  "account.delete.lastAdmin":
    "You are the only admin. Make someone else an admin first, then delete your account.",
  "account.delete.leaving": "Deleting your account…",
  "account.code.title": "Confirm it's you",
  "account.code.DATA_EXPORT": "We sent a code to {phone}. It gets your file and does nothing else.",
  "account.code.ACCOUNT_DELETION":
    "We sent a code to {phone}. It deletes your account and does nothing else.",
  "account.code.DATA_EXPORT.confirm": "Get my file",
  "account.code.ACCOUNT_DELETION.confirm": "Delete my account",
  "account.code.close": "Close",
  "account.terms.title": "Accept our terms to continue",
  "account.terms.body":
    "To go on using your account, read and accept our current Terms of Use and Privacy Notice.",
  "account.terms.continue": "Continue",
  "account.terms.close": "Close",
  "account.terms.tryAgain": "This didn't go through yet. Try again.",
  "account.deleted.title": "Your account is being deleted",
  "account.deleted.body":
    "It takes a few minutes. You are signed out on every device, and your phone number is removed.",
  "account.deleted.search": `You can still search ${BRAND_NAME} without an account.`,
  "account.deleted.home": "Go to the home page",
} as const;

export type AccountCopyKey = keyof typeof englishAccount;

/** English until Kannada comes back with its native-speaker review (DEC-071, ST-106). */
export const kannadaAccount: Record<AccountCopyKey, string> = englishAccount;
