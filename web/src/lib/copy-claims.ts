// Onboarding's and the claim page's copy (ST-053 slice f; design §28.5, UX U30–U48, security S-32),
// merged into `tp()`'s dictionaries by copy-provider.ts. Kannada strings are drafts under DEC-031
// until a fluent reader confirms them (ST-106).

import { BRAND_NAME } from "./brand";

export const englishClaims = {
  "wp.onb.title": "Create or claim your business",
  "wp.onb.steps": "Steps",
  "wp.onb.stepCount": "Step {step} of {total}",
  "wp.onb.step.find": "Find your business",
  "wp.onb.step.basics": "Basics",
  "wp.onb.step.relationship": "Your relationship",
  "wp.onb.back": "Back",
  "wp.onb.continue": "Continue",
  "wp.onb.find.name": "Business name",
  "wp.onb.find.nameHint": "As it is written on your shop's board.",
  "wp.onb.find.phone": "Business phone (optional)",
  "wp.onb.find.phoneHint": "The number customers call, with or without +91.",
  "wp.onb.find.phoneInvalid": "Enter a 10-digit Indian phone number.",
  "wp.onb.find.search": "Search",
  "wp.onb.find.results": "Is it one of these?",
  "wp.onb.find.claim": "Claim this",
  "wp.onb.find.claimLabel": "Claim {business}",
  "wp.onb.find.none": "We didn't find your business. You can add it now.",
  "wp.onb.find.notClaimable":
    "This business already has a verified owner. If it's yours, contact support.",
  "wp.onb.find.noneOfThese": "None of these – create new",
  "wp.onb.find.addNew": "Add your business",
  "wp.onb.find.tooMany": "Too many searches. Try again in {time}.",
  "wp.onb.find.tooManyLater": "Too many searches. Try again later.",
  "wp.onb.basics.nameKn": "Name in Kannada (optional)",
  "wp.onb.basics.description": "Description (optional)",
  "wp.onb.basics.categorySearch": "Find a category",
  "wp.onb.basics.categoryFind": "Find",
  "wp.onb.basics.categories": "Categories",
  "wp.onb.basics.primary": "Main category",
  "wp.onb.basics.primaryLabel": "Main category: {category}",
  "wp.onb.basics.also": "Also",
  "wp.onb.basics.alsoLabel": "Also {category}",
  "wp.onb.basics.primaryRequired": "Choose the main category.",
  "wp.onb.basics.more": "More categories (optional)",
  "wp.onb.basics.moreCount": "{count} of {max} chosen",
  "wp.onb.basics.chosen": "Chosen",
  "wp.onb.basics.noCategory": "No category matches. Try another word.",
  "wp.category.closed": "We can't list this kind of business yet.",
  "wp.category.closedNote":
    "If this is your business, please don't choose another category for it. We'll open it later.",
  "wp.onb.basics.categoriesFailed": "We couldn't load categories. Try again.",
  "wp.onb.categoryHint": "Can't find yours? Choose the closest.",
  "wp.onb.basics.duplicates": "We found businesses with this name. Is yours one of them?",
  "wp.onb.rel.claiming": "Claiming: {business}",
  "wp.onb.rel.change": "Change",
  "wp.onb.rel.legend": "How are you related to this business?",
  "wp.onb.rel.required": "Choose one.",
  "wp.onb.rel.OWNER": "I own this business",
  "wp.onb.rel.AUTHORIZED_REPRESENTATIVE": "I run it for the owner, with their permission",
  "wp.onb.rel.note": "Anything our team should know? (optional)",
  "wp.onb.rel.start": "Start verification",
  "wp.claim.alreadyOpen": "You already have a claim for this business.",
  "wp.claim.tooManyOpen": "You have 3 open claims. Withdraw one, or wait for a decision.",
  "wp.claim.seeClaims": "See your claims",
  "wp.shell.homeLink": "Your businesses and claims",
  "wp.claim.title": "Your claim: {business}",
  "wp.claim.pageTitle": "Your claim",
  "wp.claim.statusLine": "Status: {status}",
  "wp.claim.status.DRAFT": "Not submitted yet",
  "wp.claim.status.SUBMITTED": "Submitted – waiting for review",
  "wp.claim.status.IN_REVIEW": "Being reviewed",
  "wp.claim.status.INFO_REQUESTED": "We need more from you",
  "wp.claim.status.APPROVED": "Approved – you're verified",
  "wp.claim.status.REJECTED": "Not approved",
  "wp.claim.status.APPEALED": "Appeal sent – being reviewed again",
  "wp.claim.status.WITHDRAWN": "Withdrawn by you",
  "wp.claim.status.EXPIRED": "Closed – we didn't hear from you in time",
  "wp.claim.status.REVOKED": "Verification withdrawn",
  "wp.claim.history": "What happened",
  "wp.claim.reason.INSUFFICIENT_EVIDENCE":
    "Your documents weren't enough to show you run this business.",
  "wp.claim.reason.MISMATCH": "The details in your documents don't match this business.",
  "wp.claim.reason.SUSPECTED_FRAUD": "We couldn't confirm that these documents are genuine.",
  "wp.claim.reason.DUPLICATE":
    `This business is already listed on ${BRAND_NAME}. ` + "Search for it and claim that listing.",
  "wp.claim.reason.OTHER": "See the message from our team below.",
  "wp.claim.findListing": "Find the listing",
  "wp.claim.reason.CONFLICT_RESOLVED":
    "This business has been verified for someone else, so this claim was closed. If you run " +
    "it, contact support.",
  "wp.claim.reason.MORE_EVIDENCE_NEEDED": "Add another document that shows you run this business.",
  "wp.claim.reason.UNREADABLE_DOCUMENT":
    "We couldn't read one of your files. Upload a clearer copy.",
  "wp.claim.reason.NAME_MISMATCH":
    "The name on your document is different from the business name. Add a document with this " +
    "name, or tell us why it differs.",
  "wp.claim.reason.NO_NEW_EVIDENCE": "Your appeal had nothing new, so the decision stays.",
  "wp.claim.reason.DECISION_CONFIRMED": "We checked again, and the decision stays.",
  "wp.claim.reason.unknown": "See the message from our team.",
  "wp.claim.teamMessage": "Message from our team",
  "wp.claim.reviewTime":
    "We usually review within 3 working days. Your listing doesn't change meanwhile.",
  "wp.claim.evidence.title": "Your documents",
  "wp.claim.evidence.need":
    "Add one document from the list and one photo of your shop front. You can add up to 5 files.",
  // ST-120 (DEC-106, DEC-108): while the business has no shop on record.
  "wp.claim.evidence.needOrWork":
    "Add one document from the list and one photo of your shop front. If you have no shop, for " +
    "example because you work from home or go to your customers, add a photo of your tools or of " +
    "you at work instead. You can add up to 5 files.",
  "wp.claim.evidence.stillNeeded": "Still needed: {items}",
  "wp.claim.evidence.count": "{count} of 5 files",
  "wp.claim.evidence.none": "No files added yet.",
  "wp.claim.evidence.added": "{status}, {date}",
  "wp.claim.evidence.remove": "Remove",
  "wp.claim.evidence.removeLabel": "Remove {type}",
  "wp.claim.evidence.removed": "File removed",
  "wp.claim.evidence.removeSeen": "This file can't be removed now – our team has already seen it.",
  "wp.claim.evidence.deleted":
    "Our team deleted this file because it showed an Aadhaar number. If we ask for another paper, cover the number first.",
  "wp.claim.evidence.full": "A claim holds at most 5 files. Remove one to add another.",
  // ST-093 (DEC-066): a reply and an appeal each hold their own 5 new files.
  "wp.claim.evidence.countNew": "{count} of 5 new files",
  "wp.claim.evidence.fullReply": "A reply holds at most 5 new files. Remove one to add another.",
  "wp.claim.evidence.fullAppeal": "An appeal holds at most 5 new files. Remove one to add another.",
  "wp.claim.evidence.needReply": "Add any files our team asked for. You can add up to 5 new files.",
  "wp.claim.evidence.needAppeal":
    "You can add up to 5 new files to send with your appeal. You can also appeal without them.",
  "wp.claim.evidence.new": "New.",
  "wp.claim.evidence.noneKept": "No files are kept with this claim.",
  "wp.claim.evidence.GST_CERTIFICATE": "GST certificate",
  "wp.claim.evidence.SHOP_ESTABLISHMENT_LICENSE": "Shop and establishment registration",
  "wp.claim.evidence.UTILITY_BILL": "Electricity or water bill with the shop's address",
  "wp.claim.evidence.TRADE_LICENSE": "Trade licence",
  "wp.claim.evidence.UDYAM_REGISTRATION": "Udyam registration certificate",
  "wp.claim.evidence.STOREFRONT_PHOTO":
    "Photo of your shop front (with the name board, if you have one)",
  "wp.claim.evidence.WORK_PHOTO":
    "Photo of your tools, or of you at work (only if you have no shop)",
  "wp.claim.evidenceStatus.SUBMITTED": "Added",
  "wp.claim.evidenceStatus.ACCEPTED": "Accepted",
  "wp.claim.evidenceStatus.INSUFFICIENT": "Not enough on its own",
  "wp.claim.evidenceStatus.REJECTED": "Not accepted",
  "wp.claim.needDocument": "Add at least one document.",
  "wp.claim.needPhoto": "Add a photo of your shop front.",
  "wp.claim.needPhotoOrWork":
    "Add a photo of your shop front. If you have no shop, add one of your tools or of you at work.",
  // A shop was added, or the claim linked to a business with one, after the work photo was sent.
  "wp.claim.needPhotoNotWork":
    "A photo of your tools or of you at work isn't enough for a business that customers can " +
    "visit. Add a photo of its front, from the street.",
  "wp.claim.submit": "Submit for review",
  "wp.claim.draft.title": "Get your listing ready",
  "wp.claim.draft.body":
    "Customers go on seeing the listing as it is. What you write here is yours alone: once " +
    "you're verified, you check it and publish it.",
  "wp.claim.draft.keep": "Keep for later",
  "wp.claim.draft.kept": "Kept on {date}",
  "wp.claim.notSubmitted": "Not submitted. Fix {count, plural, one {# item} other {# items}}:",
  "wp.claim.sent": "Sent",
  "wp.claim.withdrawn": "Claim withdrawn",
  "wp.claim.changed": "This claim has changed. Reload to see the latest.",
  "wp.claim.submitBy":
    "Submit it by {date}. After that we close it and delete its files and your note.",
  "wp.claim.replyBy": "Reply by {date}.",
  "wp.claim.reply": "Your reply",
  "wp.claim.replyHint": "Up to 1000 characters. Add any new files above first.",
  "wp.claim.replyRequired": "Write a reply.",
  "wp.claim.send": "Send",
  "wp.claim.appealBy": "You can appeal until {date}.",
  "wp.claim.appealUsed": "You've already appealed this decision.",
  "wp.claim.appealExpired": "The 30 days to appeal have passed.",
  "wp.claim.appealVerified": "This business is now verified, so this decision can't be appealed.",
  "wp.claim.appealReason": "Why should we look again?",
  "wp.claim.appealHint":
    "20 to 2000 characters. Add any new files above first. " +
    "Someone who didn't make this decision will review it.",
  "wp.claim.appealFiles":
    "{count, plural, one {# new file goes} other {# new files go}} with your appeal.",
  "wp.claim.appealNoFiles": "No new files go with your appeal.",
  "wp.claim.filesBusy": "Your files are being updated. You can send once that's done.",
  "wp.claim.appealTooShort": "Write at least 20 characters.",
  "wp.claim.appeal": "Send appeal",
  "wp.claim.approved": "We've confirmed you run this business.",
  // BUG-079: said to people without a shop too, so it says what to do, not what is missing.
  "wp.claim.approvedUnpublished":
    "Customers can't find it until you publish your shop's address or the areas you serve.",
  "wp.claim.openBusiness": "Go to your business",
  "wp.claim.startAgain": "Start a new claim",
  "wp.claim.characters": "{count} of {max} characters",
  "wp.claim.withdraw": "Withdraw claim",
  "wp.claim.withdrawSheet.title": "Withdraw your claim for {business}?",
  "wp.claim.withdrawSheet.body":
    "We'll stop reviewing it. Your business stays as it is, and you can start a new claim later.",
  "wp.claim.withdrawSheet.draftBody":
    "We'll delete its files and your note, and this can't be undone. Your business stays as it " +
    "is, and you can start a new claim later.",
  "wp.claim.withdrawSheet.keep": "Keep my claim",
  "wp.claim.withdrawSheet.confirm": "Withdraw",
  "wp.upload.title": "Add a file",
  "wp.upload.typeLegend": "What is this file?",
  "wp.upload.typeRequired": "Choose what the file is.",
  "wp.upload.file": "Choose the file",
  "wp.upload.fileRequired": "Choose a file.",
  "wp.upload.fileHint.document": "PDF, JPG or PNG, up to 10 MB.",
  "wp.upload.fileHint.photo": "JPG or PNG, up to 10 MB.",
  "wp.upload.fileHint.workPhoto":
    "JPG or PNG, up to 10 MB. Leave out other people, and anything that shows where you or a " +
    "customer lives.",
  "wp.upload.gstin": "GSTIN (optional)",
  "wp.upload.gstinHint": "15 letters and digits, as on the certificate.",
  "wp.upload.gstinInvalid": "Check the GSTIN: 15 letters and digits, as on the certificate.",
  "wp.upload.noAadhaar":
    "Don't send an Aadhaar card. If another paper shows an Aadhaar number, cover the number " +
    "before you take the photo or scan it.",
  "wp.upload.privacy":
    "Only our verification team sees these files. If a photo of your shop front has a location, " +
    "we check it against your shop's location. We remove the location from every photo. " +
    "We keep a claim's files and messages " +
    "for 1 year after it is turned down, withdrawn or closed without a reply, and for 3 years " +
    "after it is approved or the verification is withdrawn. If you withdraw a claim before you " +
    "submit it, or don't submit it within 90 days, its files are deleted. A file you remove, or " +
    "that never reaches a claim, is deleted within 30 days.",
  "wp.upload.privacyLink": "Privacy notice",
  "wp.upload.attest":
    "I may share these files: they are mine, or the business's and I have its permission.",
  "wp.upload.attestRequired": "Tick the box to confirm you may share these files.",
  "wp.upload.send": "Upload",
  "wp.upload.preparing": "Preparing…",
  "wp.upload.uploading": "Uploading {percent}%",
  "wp.upload.uploadingStage": "Uploading…",
  "wp.upload.checking": "Checking the file…",
  "wp.upload.added": "Added",
  "wp.upload.cancel": "Cancel",
  "wp.upload.cancelled": "Upload cancelled.",
  "wp.upload.stillChecking": "Still checking this file. Refresh in a minute.",
  "wp.upload.refresh": "Refresh",
  "wp.upload.blocked": "This file couldn't be accepted. Try a different file.",
  "wp.upload.tooBig": "This file is over 10 MB.",
  "wp.upload.wrongType": "Use a PDF, JPG or PNG file.",
  "wp.upload.wrongTypePhoto": "Use a JPG or PNG photo.",
  "wp.upload.dailyLimit": "You've uploaded the most files allowed today (20). Try again tomorrow.",
  "wp.upload.connectionLost": "Connection lost. Try again.",
  "wp.upload.failed": "This file couldn't be uploaded. Try again.",
  "wp.upload.alreadyAdded": "This file is already added.",
  "wp.upload.retry": "Try again",
  "wp.upload.leaveWarning": "Uploads in progress stop if you leave or reload this page.",
  "wp.home.claims": "Your claims",
  "wp.home.claimsFailed": "We couldn't load your claims.",
  "wp.home.claimLine": "{business}: {status}",
  "wp.home.businesses": "Your businesses",
  "wp.home.startVerification": "Start verification",
  "wp.home.startLabel": "Start verification for {business}",
  "wp.home.addAnother": "Create or claim another business",
  "wp.overview.verification.seeClaim": "See your claim",
} as const;

export type ClaimsCopyKey = keyof typeof englishClaims;

// prettier-ignore
export const kannadaClaims: Record<ClaimsCopyKey, string> = {
  "wp.onb.title": "ನಿಮ್ಮ ವ್ಯಾಪಾರವನ್ನು ಸೇರಿಸಿ ಅಥವಾ ಕ್ಲೇಮ್ ಮಾಡಿ",
  "wp.onb.steps": "ಹಂತಗಳು",
  "wp.onb.stepCount": "ಹಂತ {total} ರಲ್ಲಿ {step}",
  "wp.onb.step.find": "ನಿಮ್ಮ ವ್ಯಾಪಾರ ಹುಡುಕಿ",
  "wp.onb.step.basics": "ಮೂಲ ವಿವರಗಳು",
  "wp.onb.step.relationship": "ನಿಮ್ಮ ಸಂಬಂಧ",
  "wp.onb.back": "ಹಿಂದೆ",
  "wp.onb.continue": "ಮುಂದುವರಿಸಿ",
  "wp.onb.find.name": "ವ್ಯಾಪಾರದ ಹೆಸರು",
  "wp.onb.find.nameHint": "ನಿಮ್ಮ ಅಂಗಡಿಯ ಫಲಕದಲ್ಲಿ ಬರೆದಿರುವಂತೆ.",
  "wp.onb.find.phone": "ವ್ಯಾಪಾರದ ಫೋನ್ (ಐಚ್ಛಿಕ)",
  "wp.onb.find.phoneHint": "ಗ್ರಾಹಕರು ಕರೆ ಮಾಡುವ ಸಂಖ್ಯೆ, +91 ಸಹಿತ ಅಥವಾ ರಹಿತ.",
  "wp.onb.find.phoneInvalid": "10 ಅಂಕಿಯ ಭಾರತೀಯ ಫೋನ್ ಸಂಖ್ಯೆ ನಮೂದಿಸಿ.",
  "wp.onb.find.search": "ಹುಡುಕಿ",
  "wp.onb.find.results": "ಇವುಗಳಲ್ಲಿ ಯಾವುದಾದರೂ ನಿಮ್ಮದೇ?",
  "wp.onb.find.claim": "ಇದನ್ನು ಕ್ಲೇಮ್ ಮಾಡಿ",
  "wp.onb.find.claimLabel": "{business} ಅನ್ನು ಕ್ಲೇಮ್ ಮಾಡಿ",
  "wp.onb.find.none": "ನಿಮ್ಮ ವ್ಯಾಪಾರ ಸಿಗಲಿಲ್ಲ. ಈಗಲೇ ಅದನ್ನು ಸೇರಿಸಬಹುದು.",
  "wp.onb.find.notClaimable":
    "ಈ ವ್ಯಾಪಾರಕ್ಕೆ ಈಗಾಗಲೇ ಪರಿಶೀಲಿತ ಮಾಲೀಕರಿದ್ದಾರೆ. ಇದು ನಿಮ್ಮದಾದರೆ ಸಹಾಯ ತಂಡವನ್ನು ಸಂಪರ್ಕಿಸಿ.",
  "wp.onb.find.noneOfThese": "ಇವು ಯಾವುದೂ ಅಲ್ಲ – ಹೊಸದಾಗಿ ಸೇರಿಸಿ",
  "wp.onb.find.addNew": "ನಿಮ್ಮ ವ್ಯಾಪಾರ ಸೇರಿಸಿ",
  "wp.onb.find.tooMany": "ತುಂಬಾ ಹುಡುಕಾಟಗಳು. {time} ನಂತರ ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ.",
  "wp.onb.find.tooManyLater": "ತುಂಬಾ ಹುಡುಕಾಟಗಳು. ಸ್ವಲ್ಪ ಸಮಯದ ನಂತರ ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ.",
  "wp.onb.basics.nameKn": "ಕನ್ನಡದಲ್ಲಿ ಹೆಸರು (ಐಚ್ಛಿಕ)",
  "wp.onb.basics.description": "ವಿವರಣೆ (ಐಚ್ಛಿಕ)",
  "wp.onb.basics.categorySearch": "ವರ್ಗ ಹುಡುಕಿ",
  "wp.onb.basics.categoryFind": "ಹುಡುಕಿ",
  "wp.onb.basics.categories": "ವರ್ಗಗಳು",
  "wp.onb.basics.primary": "ಮುಖ್ಯ ವರ್ಗ",
  "wp.onb.basics.primaryLabel": "ಮುಖ್ಯ ವರ್ಗ: {category}",
  "wp.onb.basics.also": "ಇದೂ ಸಹ",
  "wp.onb.basics.alsoLabel": "{category} – ಇದೂ ಸಹ",
  "wp.onb.basics.primaryRequired": "ಮುಖ್ಯ ವರ್ಗವನ್ನು ಆರಿಸಿ.",
  "wp.onb.basics.more": "ಇನ್ನಷ್ಟು ವರ್ಗಗಳು (ಐಚ್ಛಿಕ)",
  "wp.onb.basics.moreCount": "{max} ರಲ್ಲಿ {count} ಆರಿಸಲಾಗಿದೆ",
  "wp.onb.basics.chosen": "ಆರಿಸಿದವು",
  "wp.onb.basics.noCategory": "ಯಾವ ವರ್ಗವೂ ಹೊಂದುತ್ತಿಲ್ಲ. ಬೇರೆ ಪದ ಪ್ರಯತ್ನಿಸಿ.",
  "wp.category.closed": "ಈ ರೀತಿಯ ವ್ಯಾಪಾರವನ್ನು ನಾವು ಇನ್ನೂ ಪಟ್ಟಿ ಮಾಡುತ್ತಿಲ್ಲ.",
  "wp.category.closedNote":
    "ಇದು ನಿಮ್ಮ ವ್ಯಾಪಾರವಾಗಿದ್ದರೆ, ದಯವಿಟ್ಟು ಬೇರೆ ವರ್ಗವನ್ನು ಆರಿಸಬೇಡಿ. ನಾವು ಇದನ್ನು ನಂತರ ತೆರೆಯುತ್ತೇವೆ.",
  "wp.onb.basics.categoriesFailed": "ವರ್ಗಗಳನ್ನು ತೆರೆಯಲು ಆಗಲಿಲ್ಲ. ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ.",
  "wp.onb.categoryHint": "ನಿಮ್ಮದು ಸಿಗಲಿಲ್ಲವೇ? ಹತ್ತಿರದ್ದನ್ನು ಆರಿಸಿ.",
  "wp.onb.basics.duplicates": "ಈ ಹೆಸರಿನ ವ್ಯಾಪಾರಗಳು ಸಿಕ್ಕಿವೆ. ಇವುಗಳಲ್ಲಿ ನಿಮ್ಮದು ಇದೆಯೇ?",
  "wp.onb.rel.claiming": "ಕ್ಲೇಮ್ ಮಾಡುತ್ತಿರುವುದು: {business}",
  "wp.onb.rel.change": "ಬದಲಾಯಿಸಿ",
  "wp.onb.rel.legend": "ಈ ವ್ಯಾಪಾರದೊಂದಿಗೆ ನಿಮ್ಮ ಸಂಬಂಧ ಏನು?",
  "wp.onb.rel.required": "ಒಂದನ್ನು ಆರಿಸಿ.",
  "wp.onb.rel.OWNER": "ಈ ವ್ಯಾಪಾರ ನನ್ನದು",
  "wp.onb.rel.AUTHORIZED_REPRESENTATIVE": "ಮಾಲೀಕರ ಅನುಮತಿಯೊಂದಿಗೆ ನಾನು ಇದನ್ನು ನಡೆಸುತ್ತೇನೆ",
  "wp.onb.rel.note": "ನಮ್ಮ ತಂಡಕ್ಕೆ ತಿಳಿಯಬೇಕಾದದ್ದು ಏನಾದರೂ ಇದೆಯೇ? (ಐಚ್ಛಿಕ)",
  "wp.onb.rel.start": "ಪರಿಶೀಲನೆ ಆರಂಭಿಸಿ",
  "wp.claim.alreadyOpen": "ಈ ವ್ಯಾಪಾರಕ್ಕೆ ನಿಮ್ಮ ಕ್ಲೇಮ್ ಈಗಾಗಲೇ ಇದೆ.",
  "wp.claim.tooManyOpen":
    "ನಿಮ್ಮ 3 ಕ್ಲೇಮ್‌ಗಳು ತೆರೆದಿವೆ. ಒಂದನ್ನು ಹಿಂಪಡೆಯಿರಿ, ಅಥವಾ ನಿರ್ಧಾರಕ್ಕೆ ಕಾಯಿರಿ.",
  "wp.claim.seeClaims": "ನಿಮ್ಮ ಕ್ಲೇಮ್‌ಗಳನ್ನು ನೋಡಿ",
  "wp.shell.homeLink": "ನಿಮ್ಮ ವ್ಯಾಪಾರಗಳು ಮತ್ತು ಕ್ಲೇಮ್‌ಗಳು",
  "wp.claim.title": "ನಿಮ್ಮ ಕ್ಲೇಮ್: {business}",
  "wp.claim.pageTitle": "ನಿಮ್ಮ ಕ್ಲೇಮ್",
  "wp.claim.statusLine": "ಸ್ಥಿತಿ: {status}",
  "wp.claim.status.DRAFT": "ಇನ್ನೂ ಸಲ್ಲಿಸಿಲ್ಲ",
  "wp.claim.status.SUBMITTED": "ಸಲ್ಲಿಸಲಾಗಿದೆ – ಪರಿಶೀಲನೆಗೆ ಕಾಯುತ್ತಿದೆ",
  "wp.claim.status.IN_REVIEW": "ಪರಿಶೀಲನೆ ನಡೆಯುತ್ತಿದೆ",
  "wp.claim.status.INFO_REQUESTED": "ನಿಮ್ಮಿಂದ ಇನ್ನಷ್ಟು ಮಾಹಿತಿ ಬೇಕು",
  "wp.claim.status.APPROVED": "ಅನುಮೋದಿಸಲಾಗಿದೆ – ನೀವು ಪರಿಶೀಲಿತರು",
  "wp.claim.status.REJECTED": "ಅನುಮೋದನೆ ಆಗಿಲ್ಲ",
  "wp.claim.status.APPEALED": "ಮೇಲ್ಮನವಿ ಸಲ್ಲಿಸಲಾಗಿದೆ – ಮತ್ತೆ ಪರಿಶೀಲಿಸಲಾಗುತ್ತಿದೆ",
  "wp.claim.status.WITHDRAWN": "ನೀವು ಹಿಂಪಡೆದಿದ್ದೀರಿ",
  "wp.claim.status.EXPIRED": "ಮುಚ್ಚಲಾಗಿದೆ – ಸಮಯಕ್ಕೆ ನಿಮ್ಮಿಂದ ಏನೂ ಬರಲಿಲ್ಲ",
  "wp.claim.status.REVOKED": "ಪರಿಶೀಲನೆಯನ್ನು ಹಿಂಪಡೆಯಲಾಗಿದೆ",
  "wp.claim.history": "ಏನೇನು ನಡೆಯಿತು",
  "wp.claim.reason.INSUFFICIENT_EVIDENCE":
    "ನೀವು ಈ ವ್ಯಾಪಾರ ನಡೆಸುತ್ತೀರಿ ಎಂದು ತೋರಿಸಲು ನಿಮ್ಮ ದಾಖಲೆಗಳು ಸಾಕಾಗಲಿಲ್ಲ.",
  "wp.claim.reason.MISMATCH": "ನಿಮ್ಮ ದಾಖಲೆಗಳಲ್ಲಿನ ವಿವರಗಳು ಈ ವ್ಯಾಪಾರಕ್ಕೆ ಹೊಂದುತ್ತಿಲ್ಲ.",
  "wp.claim.reason.SUSPECTED_FRAUD": "ಈ ದಾಖಲೆಗಳು ಅಸಲಿ ಎಂದು ನಮಗೆ ದೃಢಪಡಿಸಲು ಆಗಲಿಲ್ಲ.",
  "wp.claim.reason.DUPLICATE":
    `ಈ ವ್ಯಾಪಾರ ಈಗಾಗಲೇ ${BRAND_NAME} ನಲ್ಲಿದೆ. ಅದನ್ನು ಹುಡುಕಿ, ಆ ಪಟ್ಟಿಯನ್ನು ಕ್ಲೇಮ್ ಮಾಡಿ.`,
  "wp.claim.reason.OTHER": "ಕೆಳಗಿನ ನಮ್ಮ ತಂಡದ ಸಂದೇಶ ನೋಡಿ.",
  "wp.claim.findListing": "ಪಟ್ಟಿಯನ್ನು ಹುಡುಕಿ",
  "wp.claim.reason.CONFLICT_RESOLVED":
    "ಈ ವ್ಯಾಪಾರವನ್ನು ಬೇರೊಬ್ಬರಿಗೆ ಪರಿಶೀಲಿಸಲಾಗಿದೆ, ಆದ್ದರಿಂದ ಈ ಕ್ಲೇಮ್ ಮುಚ್ಚಲಾಗಿದೆ. ಇದು ನಿಮ್ಮ " +
    "ವ್ಯಾಪಾರವಾದರೆ ಸಹಾಯ ತಂಡವನ್ನು ಸಂಪರ್ಕಿಸಿ.",
  "wp.claim.reason.MORE_EVIDENCE_NEEDED":
    "ನೀವು ಈ ವ್ಯಾಪಾರ ನಡೆಸುತ್ತೀರಿ ಎಂದು ತೋರಿಸುವ ಇನ್ನೊಂದು ದಾಖಲೆ ಸೇರಿಸಿ.",
  "wp.claim.reason.UNREADABLE_DOCUMENT":
    "ನಿಮ್ಮ ಒಂದು ಫೈಲ್ ಓದಲು ಆಗಲಿಲ್ಲ. ಸ್ಪಷ್ಟವಾದ ಪ್ರತಿಯನ್ನು ಅಪ್‌ಲೋಡ್ ಮಾಡಿ.",
  "wp.claim.reason.NAME_MISMATCH":
    "ನಿಮ್ಮ ದಾಖಲೆಯಲ್ಲಿನ ಹೆಸರು ವ್ಯಾಪಾರದ ಹೆಸರಿಗಿಂತ ಬೇರೆ ಇದೆ. ಈ ಹೆಸರಿರುವ ದಾಖಲೆ ಸೇರಿಸಿ, ಅಥವಾ ಏಕೆ " +
    "ಬೇರೆ ಇದೆ ಎಂದು ತಿಳಿಸಿ.",
  "wp.claim.reason.NO_NEW_EVIDENCE":
    "ನಿಮ್ಮ ಮೇಲ್ಮನವಿಯಲ್ಲಿ ಹೊಸದೇನೂ ಇರಲಿಲ್ಲ, ಆದ್ದರಿಂದ ನಿರ್ಧಾರ ಬದಲಾಗಿಲ್ಲ.",
  "wp.claim.reason.DECISION_CONFIRMED": "ನಾವು ಮತ್ತೆ ಪರಿಶೀಲಿಸಿದೆವು, ನಿರ್ಧಾರ ಬದಲಾಗಿಲ್ಲ.",
  "wp.claim.reason.unknown": "ನಮ್ಮ ತಂಡದ ಸಂದೇಶ ನೋಡಿ.",
  "wp.claim.teamMessage": "ನಮ್ಮ ತಂಡದ ಸಂದೇಶ",
  "wp.claim.reviewTime":
    "ಸಾಮಾನ್ಯವಾಗಿ 3 ಕೆಲಸದ ದಿನಗಳಲ್ಲಿ ಪರಿಶೀಲಿಸುತ್ತೇವೆ. ಅಲ್ಲಿಯವರೆಗೆ ನಿಮ್ಮ ಪಟ್ಟಿ ಬದಲಾಗುವುದಿಲ್ಲ.",
  "wp.claim.evidence.title": "ನಿಮ್ಮ ದಾಖಲೆಗಳು",
  "wp.claim.evidence.need":
    "ಪಟ್ಟಿಯಲ್ಲಿನ ಒಂದು ದಾಖಲೆ ಮತ್ತು ನಿಮ್ಮ ಅಂಗಡಿಯ ಮುಂಭಾಗದ ಒಂದು ಫೋಟೋ ಸೇರಿಸಿ. ಗರಿಷ್ಠ 5 ಫೈಲ್‌ಗಳನ್ನು " +
    "ಸೇರಿಸಬಹುದು.",
  "wp.claim.evidence.stillNeeded": "ಇನ್ನೂ ಬೇಕಾದವು: {items}",
  "wp.claim.evidence.count": "5 ರಲ್ಲಿ {count} ಫೈಲ್‌ಗಳು",
  "wp.claim.evidence.none": "ಇನ್ನೂ ಯಾವ ಫೈಲ್ ಸೇರಿಸಿಲ್ಲ.",
  "wp.claim.evidence.added": "{status}, {date}",
  "wp.claim.evidence.remove": "ತೆಗೆಯಿರಿ",
  "wp.claim.evidence.removeLabel": "{type} ತೆಗೆಯಿರಿ",
  "wp.claim.evidence.removed": "ಫೈಲ್ ತೆಗೆಯಲಾಗಿದೆ",
  "wp.claim.evidence.removeSeen": "ಈ ಫೈಲ್ ಅನ್ನು ಈಗ ತೆಗೆಯಲು ಆಗದು – ನಮ್ಮ ತಂಡ ಈಗಾಗಲೇ ಇದನ್ನು ನೋಡಿದೆ.",
  "wp.claim.evidence.deleted":
    "ಈ ಫೈಲ್‌ನಲ್ಲಿ ಆಧಾರ್ ಸಂಖ್ಯೆ ಕಾಣುತ್ತಿದ್ದರಿಂದ ನಮ್ಮ ತಂಡ ಇದನ್ನು ಅಳಿಸಿದೆ. ನಾವು ಬೇರೆ ದಾಖಲೆ ಕೇಳಿದರೆ, ಮೊದಲು ಸಂಖ್ಯೆಯನ್ನು ಮುಚ್ಚಿ.",
  "wp.claim.evidence.full":
    "ಒಂದು ಕ್ಲೇಮ್‌ನಲ್ಲಿ ಗರಿಷ್ಠ 5 ಫೈಲ್‌ಗಳು. ಇನ್ನೊಂದನ್ನು ಸೇರಿಸಲು ಒಂದನ್ನು ತೆಗೆಯಿರಿ.",
  // English until Kannada work resumes (owner, 2026-12-13: Kannada is deferred).
  "wp.claim.evidence.needOrWork": englishClaims["wp.claim.evidence.needOrWork"],
  "wp.claim.evidence.WORK_PHOTO": englishClaims["wp.claim.evidence.WORK_PHOTO"],
  "wp.claim.needPhotoOrWork": englishClaims["wp.claim.needPhotoOrWork"],
  "wp.claim.needPhotoNotWork": englishClaims["wp.claim.needPhotoNotWork"],
  "wp.upload.fileHint.workPhoto": englishClaims["wp.upload.fileHint.workPhoto"],
  "wp.claim.evidence.countNew": englishClaims["wp.claim.evidence.countNew"],
  "wp.claim.evidence.fullReply": englishClaims["wp.claim.evidence.fullReply"],
  "wp.claim.evidence.fullAppeal": englishClaims["wp.claim.evidence.fullAppeal"],
  "wp.claim.evidence.needReply": englishClaims["wp.claim.evidence.needReply"],
  "wp.claim.evidence.needAppeal": englishClaims["wp.claim.evidence.needAppeal"],
  "wp.claim.evidence.new": englishClaims["wp.claim.evidence.new"],
  "wp.claim.evidence.noneKept": englishClaims["wp.claim.evidence.noneKept"],
  "wp.claim.evidence.GST_CERTIFICATE": "ಜಿಎಸ್‌ಟಿ ಪ್ರಮಾಣಪತ್ರ",
  "wp.claim.evidence.SHOP_ESTABLISHMENT_LICENSE": "ಅಂಗಡಿ ಮತ್ತು ವಾಣಿಜ್ಯ ಸಂಸ್ಥೆ ನೋಂದಣಿ ಪ್ರಮಾಣಪತ್ರ",
  "wp.claim.evidence.UTILITY_BILL": "ಅಂಗಡಿ ವಿಳಾಸವಿರುವ ವಿದ್ಯುತ್ ಅಥವಾ ನೀರಿನ ಬಿಲ್",
  "wp.claim.evidence.TRADE_LICENSE": "ಉದ್ದಿಮೆ ಪರವಾನಗಿ (ಟ್ರೇಡ್ ಲೈಸೆನ್ಸ್)",
  "wp.claim.evidence.UDYAM_REGISTRATION": "ಉದ್ಯಮ್ ನೋಂದಣಿ ಪ್ರಮಾಣಪತ್ರ",
  "wp.claim.evidence.STOREFRONT_PHOTO": "ನಿಮ್ಮ ಅಂಗಡಿಯ ಮುಂಭಾಗದ ಫೋಟೋ (ಹೆಸರಿನ ಫಲಕ ಇದ್ದರೆ ಅದರೊಂದಿಗೆ)",
  "wp.claim.evidenceStatus.SUBMITTED": "ಸೇರಿಸಲಾಗಿದೆ",
  "wp.claim.evidenceStatus.ACCEPTED": "ಸ್ವೀಕರಿಸಲಾಗಿದೆ",
  "wp.claim.evidenceStatus.INSUFFICIENT": "ಇದೊಂದೇ ಸಾಕಾಗದು",
  "wp.claim.evidenceStatus.REJECTED": "ಸ್ವೀಕರಿಸಿಲ್ಲ",
  "wp.claim.needDocument": "ಕನಿಷ್ಠ ಒಂದು ದಾಖಲೆ ಸೇರಿಸಿ.",
  "wp.claim.needPhoto": "ನಿಮ್ಮ ಅಂಗಡಿಯ ಮುಂಭಾಗದ ಫೋಟೋ ಸೇರಿಸಿ.",
  "wp.claim.submit": "ಪರಿಶೀಲನೆಗೆ ಸಲ್ಲಿಸಿ",
  // English until Kannada work resumes (owner, 2026-12-13: Kannada is deferred).
  "wp.claim.draft.title": englishClaims["wp.claim.draft.title"],
  "wp.claim.draft.body": englishClaims["wp.claim.draft.body"],
  "wp.claim.draft.keep": englishClaims["wp.claim.draft.keep"],
  "wp.claim.draft.kept": englishClaims["wp.claim.draft.kept"],
  "wp.claim.notSubmitted": "ಸಲ್ಲಿಸಲಾಗಿಲ್ಲ. {count} ವಿಷಯಗಳನ್ನು ಸರಿಪಡಿಸಿ:",
  "wp.claim.sent": "ಕಳುಹಿಸಲಾಗಿದೆ",
  "wp.claim.withdrawn": "ಕ್ಲೇಮ್ ಹಿಂಪಡೆಯಲಾಗಿದೆ",
  "wp.claim.changed": "ಈ ಕ್ಲೇಮ್ ಬದಲಾಗಿದೆ. ಇತ್ತೀಚಿನದನ್ನು ನೋಡಲು ರಿಲೋಡ್ ಮಾಡಿ.",
  "wp.claim.submitBy":
    "{date} ರೊಳಗೆ ಸಲ್ಲಿಸಿ. ನಂತರ ಇದನ್ನು ಮುಚ್ಚಿ, ಇದರ ಫೈಲ್‌ಗಳನ್ನು ಮತ್ತು ನಿಮ್ಮ ಟಿಪ್ಪಣಿಯನ್ನು " +
    "ಅಳಿಸುತ್ತೇವೆ.",
  "wp.claim.replyBy": "{date} ರೊಳಗೆ ಉತ್ತರಿಸಿ.",
  "wp.claim.reply": "ನಿಮ್ಮ ಉತ್ತರ",
  "wp.claim.replyHint": "ಗರಿಷ್ಠ 1000 ಅಕ್ಷರಗಳು. ಹೊಸ ಫೈಲ್‌ಗಳಿದ್ದರೆ ಮೊದಲು ಮೇಲೆ ಸೇರಿಸಿ.",
  "wp.claim.replyRequired": "ಉತ್ತರ ಬರೆಯಿರಿ.",
  "wp.claim.send": "ಕಳುಹಿಸಿ",
  "wp.claim.appealBy": "{date} ರವರೆಗೆ ಮೇಲ್ಮನವಿ ಸಲ್ಲಿಸಬಹುದು.",
  "wp.claim.appealUsed": "ಈ ನಿರ್ಧಾರಕ್ಕೆ ನೀವು ಈಗಾಗಲೇ ಮೇಲ್ಮನವಿ ಸಲ್ಲಿಸಿದ್ದೀರಿ.",
  "wp.claim.appealExpired": "ಮೇಲ್ಮನವಿಯ 30 ದಿನಗಳ ಅವಧಿ ಮುಗಿದಿದೆ.",
  "wp.claim.appealVerified":
    "ಈ ವ್ಯಾಪಾರ ಈಗ ಪರಿಶೀಲಿತವಾಗಿದೆ, ಆದ್ದರಿಂದ ಈ ನಿರ್ಧಾರಕ್ಕೆ ಮೇಲ್ಮನವಿ ಸಲ್ಲಿಸಲು ಆಗದು.",
  "wp.claim.appealReason": "ನಾವು ಏಕೆ ಮತ್ತೆ ನೋಡಬೇಕು?",
  // The reply hint's draft sentence on new files, added to the appeal's (ST-093).
  "wp.claim.appealHint":
    "20 ರಿಂದ 2000 ಅಕ್ಷರಗಳು. ಹೊಸ ಫೈಲ್‌ಗಳಿದ್ದರೆ ಮೊದಲು ಮೇಲೆ ಸೇರಿಸಿ. " +
    "ಈ ನಿರ್ಧಾರ ಮಾಡದ ಬೇರೊಬ್ಬರು ಇದನ್ನು ಪರಿಶೀಲಿಸುತ್ತಾರೆ.",
  // English until Kannada work resumes (owner, 2026-12-13: Kannada is deferred).
  "wp.claim.appealFiles": englishClaims["wp.claim.appealFiles"],
  "wp.claim.appealNoFiles": englishClaims["wp.claim.appealNoFiles"],
  "wp.claim.filesBusy": englishClaims["wp.claim.filesBusy"],
  "wp.claim.appealTooShort": "ಕನಿಷ್ಠ 20 ಅಕ್ಷರಗಳನ್ನು ಬರೆಯಿರಿ.",
  "wp.claim.appeal": "ಮೇಲ್ಮನವಿ ಕಳುಹಿಸಿ",
  "wp.claim.approved": "ನೀವು ಈ ವ್ಯಾಪಾರ ನಡೆಸುತ್ತೀರಿ ಎಂದು ನಾವು ದೃಢಪಡಿಸಿದ್ದೇವೆ.",
  "wp.claim.approvedUnpublished":
    "ನಿಮ್ಮ ಅಂಗಡಿಯ ವಿಳಾಸ ಅಥವಾ ನೀವು ಸೇವೆ ನೀಡುವ ಪ್ರದೇಶಗಳನ್ನು " +
    "ಪ್ರಕಟಿಸುವವರೆಗೆ ಗ್ರಾಹಕರಿಗೆ ಇದು ಕಾಣುವುದಿಲ್ಲ.",
  "wp.claim.openBusiness": "ನಿಮ್ಮ ವ್ಯಾಪಾರಕ್ಕೆ ಹೋಗಿ",
  "wp.claim.startAgain": "ಹೊಸ ಕ್ಲೇಮ್ ಆರಂಭಿಸಿ",
  "wp.claim.characters": "{max} ರಲ್ಲಿ {count} ಅಕ್ಷರಗಳು",
  "wp.claim.withdraw": "ಕ್ಲೇಮ್ ಹಿಂಪಡೆಯಿರಿ",
  "wp.claim.withdrawSheet.title": "{business} ಗಾಗಿ ನಿಮ್ಮ ಕ್ಲೇಮ್ ಹಿಂಪಡೆಯಬೇಕೇ?",
  "wp.claim.withdrawSheet.body":
    "ನಾವು ಇದರ ಪರಿಶೀಲನೆ ನಿಲ್ಲಿಸುತ್ತೇವೆ. ನಿಮ್ಮ ವ್ಯಾಪಾರ ಹಾಗೆಯೇ ಇರುತ್ತದೆ, ಮತ್ತು ನಂತರ ಹೊಸ ಕ್ಲೇಮ್ " +
    "ಆರಂಭಿಸಬಹುದು.",
  "wp.claim.withdrawSheet.draftBody":
    "ಇದರ ಫೈಲ್‌ಗಳನ್ನು ಮತ್ತು ನಿಮ್ಮ ಟಿಪ್ಪಣಿಯನ್ನು ಅಳಿಸುತ್ತೇವೆ, ಇದನ್ನು ಹಿಂದಿರುಗಿಸಲು ಆಗದು. ನಿಮ್ಮ " +
    "ವ್ಯಾಪಾರ ಹಾಗೆಯೇ ಇರುತ್ತದೆ, ಮತ್ತು ನಂತರ ಹೊಸ ಕ್ಲೇಮ್ ಆರಂಭಿಸಬಹುದು.",
  "wp.claim.withdrawSheet.keep": "ನನ್ನ ಕ್ಲೇಮ್ ಇರಲಿ",
  "wp.claim.withdrawSheet.confirm": "ಹಿಂಪಡೆಯಿರಿ",
  "wp.upload.title": "ಫೈಲ್ ಸೇರಿಸಿ",
  "wp.upload.typeLegend": "ಇದು ಯಾವ ಫೈಲ್?",
  "wp.upload.typeRequired": "ಫೈಲ್ ಯಾವುದು ಎಂದು ಆರಿಸಿ.",
  "wp.upload.file": "ಫೈಲ್ ಆರಿಸಿ",
  "wp.upload.fileRequired": "ಒಂದು ಫೈಲ್ ಆರಿಸಿ.",
  "wp.upload.fileHint.document": "PDF, JPG ಅಥವಾ PNG, ಗರಿಷ್ಠ 10 MB.",
  "wp.upload.fileHint.photo": "JPG ಅಥವಾ PNG, ಗರಿಷ್ಠ 10 MB.",
  "wp.upload.gstin": "ಜಿಎಸ್‌ಟಿಐಎನ್ (ಐಚ್ಛಿಕ)",
  "wp.upload.gstinHint": "ಪ್ರಮಾಣಪತ್ರದಲ್ಲಿರುವಂತೆ 15 ಅಕ್ಷರ ಮತ್ತು ಅಂಕೆಗಳು.",
  "wp.upload.gstinInvalid": "ಜಿಎಸ್‌ಟಿಐಎನ್ ಪರಿಶೀಲಿಸಿ: ಪ್ರಮಾಣಪತ್ರದಲ್ಲಿರುವಂತೆ 15 ಅಕ್ಷರ ಮತ್ತು ಅಂಕೆಗಳು.",
  "wp.upload.noAadhaar":
    "ಆಧಾರ್ ಕಾರ್ಡ್ ಕಳುಹಿಸಬೇಡಿ. ಬೇರೆ ದಾಖಲೆಯಲ್ಲಿ ಆಧಾರ್ ಸಂಖ್ಯೆ ಇದ್ದರೆ, ಫೋಟೋ ಅಥವಾ ಸ್ಕ್ಯಾನ್ ಮಾಡುವ " +
    "ಮೊದಲು ಆ ಸಂಖ್ಯೆಯನ್ನು ಮುಚ್ಚಿ.",
  "wp.upload.privacy":
    "ಈ ಫೈಲ್‌ಗಳನ್ನು ನಮ್ಮ ಪರಿಶೀಲನಾ ತಂಡ ಮಾತ್ರ ನೋಡುತ್ತದೆ. ನಿಮ್ಮ ಅಂಗಡಿಯ ಮುಂಭಾಗದ ಫೋಟೋದಲ್ಲಿ ಸ್ಥಳದ " +
    "ಮಾಹಿತಿ ಇದ್ದರೆ, ಅದನ್ನು ನಿಮ್ಮ ಅಂಗಡಿಯ ಸ್ಥಳದೊಂದಿಗೆ ಹೋಲಿಸುತ್ತೇವೆ. " +
    "ಪ್ರತಿ ಫೋಟೋದಿಂದ ಸ್ಥಳದ ಮಾಹಿತಿಯನ್ನು ತೆಗೆಯುತ್ತೇವೆ. ಕ್ಲೇಮ್ ಅನುಮೋದನೆ ಆಗದಿದ್ದರೆ, " +
    "ನೀವು ಹಿಂಪಡೆದರೆ ಅಥವಾ ನಿಮ್ಮ ಉತ್ತರವಿಲ್ಲದೆ ಮುಚ್ಚಿದರೆ ಅದರ ಫೈಲ್‌ಗಳು ಮತ್ತು ಸಂದೇಶಗಳನ್ನು 1 ವರ್ಷ, " +
    "ಅನುಮೋದನೆಯಾದರೆ ಅಥವಾ ಪರಿಶೀಲನೆ ಹಿಂಪಡೆದರೆ 3 ವರ್ಷ ಇಟ್ಟುಕೊಳ್ಳುತ್ತೇವೆ. " +
    "ಸಲ್ಲಿಸುವ ಮೊದಲೇ ನೀವು ಕ್ಲೇಮ್ ಹಿಂಪಡೆದರೆ, ಅಥವಾ 90 ದಿನಗಳಲ್ಲಿ ಸಲ್ಲಿಸದಿದ್ದರೆ, ಅದರ ಫೈಲ್‌ಗಳನ್ನು " +
    "ಅಳಿಸುತ್ತೇವೆ. ನೀವು ತೆಗೆದ ಫೈಲ್, ಅಥವಾ ಯಾವ ಕ್ಲೇಮ್‌ಗೂ ಸೇರದ " +
    "ಫೈಲ್ ಅನ್ನು 30 ದಿನಗಳಲ್ಲಿ ಅಳಿಸಲಾಗುತ್ತದೆ.",
  "wp.upload.privacyLink": "ಗೌಪ್ಯತಾ ಸೂಚನೆ",
  "wp.upload.attest":
    "ಈ ಫೈಲ್‌ಗಳನ್ನು ಹಂಚಿಕೊಳ್ಳಲು ನನಗೆ ಹಕ್ಕಿದೆ: ಇವು ನನ್ನವು, ಅಥವಾ ವ್ಯಾಪಾರದವು ಮತ್ತು ಅದರ ಅನುಮತಿ " +
    "ನನಗಿದೆ.",
  "wp.upload.attestRequired": "ಈ ಫೈಲ್‌ಗಳನ್ನು ಹಂಚಿಕೊಳ್ಳಬಹುದು ಎಂದು ದೃಢಪಡಿಸಲು ಬಾಕ್ಸ್ ಗುರುತಿಸಿ.",
  "wp.upload.send": "ಅಪ್‌ಲೋಡ್ ಮಾಡಿ",
  "wp.upload.preparing": "ಸಿದ್ಧಪಡಿಸಲಾಗುತ್ತಿದೆ…",
  "wp.upload.uploading": "ಅಪ್‌ಲೋಡ್ ಆಗುತ್ತಿದೆ {percent}%",
  "wp.upload.uploadingStage": "ಅಪ್‌ಲೋಡ್ ಆಗುತ್ತಿದೆ…",
  "wp.upload.checking": "ಫೈಲ್ ಪರಿಶೀಲಿಸಲಾಗುತ್ತಿದೆ…",
  "wp.upload.added": "ಸೇರಿಸಲಾಗಿದೆ",
  "wp.upload.cancel": "ರದ್ದುಮಾಡಿ",
  "wp.upload.cancelled": "ಅಪ್‌ಲೋಡ್ ರದ್ದಾಗಿದೆ.",
  "wp.upload.stillChecking": "ಈ ಫೈಲ್ ಇನ್ನೂ ಪರಿಶೀಲನೆಯಲ್ಲಿದೆ. ಒಂದು ನಿಮಿಷದ ನಂತರ ರಿಫ್ರೆಶ್ ಮಾಡಿ.",
  "wp.upload.refresh": "ರಿಫ್ರೆಶ್ ಮಾಡಿ",
  "wp.upload.blocked": "ಈ ಫೈಲ್ ಸ್ವೀಕರಿಸಲು ಆಗಲಿಲ್ಲ. ಬೇರೆ ಫೈಲ್ ಪ್ರಯತ್ನಿಸಿ.",
  "wp.upload.tooBig": "ಈ ಫೈಲ್ 10 MB ಗಿಂತ ದೊಡ್ಡದಿದೆ.",
  "wp.upload.wrongType": "PDF, JPG ಅಥವಾ PNG ಫೈಲ್ ಬಳಸಿ.",
  "wp.upload.wrongTypePhoto": "JPG ಅಥವಾ PNG ಫೋಟೋ ಬಳಸಿ.",
  "wp.upload.dailyLimit":
    "ಇಂದು ಅನುಮತಿಸಿದಷ್ಟು ಫೈಲ್‌ಗಳನ್ನು (20) ಅಪ್‌ಲೋಡ್ ಮಾಡಿದ್ದೀರಿ. ನಾಳೆ ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ.",
  "wp.upload.connectionLost": "ಸಂಪರ್ಕ ಕಡಿತಗೊಂಡಿದೆ. ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ.",
  "wp.upload.failed": "ಈ ಫೈಲ್ ಅಪ್‌ಲೋಡ್ ಆಗಲಿಲ್ಲ. ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ.",
  "wp.upload.alreadyAdded": "ಈ ಫೈಲ್ ಈಗಾಗಲೇ ಸೇರಿಸಲಾಗಿದೆ.",
  "wp.upload.retry": "ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ",
  "wp.upload.leaveWarning":
    "ಈ ಪುಟ ಬಿಟ್ಟರೆ ಅಥವಾ ರಿಫ್ರೆಶ್ ಮಾಡಿದರೆ ನಡೆಯುತ್ತಿರುವ ಅಪ್‌ಲೋಡ್‌ಗಳು ನಿಲ್ಲುತ್ತವೆ.",
  "wp.home.claims": "ನಿಮ್ಮ ಕ್ಲೇಮ್‌ಗಳು",
  "wp.home.claimsFailed": "ನಿಮ್ಮ ಕ್ಲೇಮ್‌ಗಳನ್ನು ತೆರೆಯಲು ಆಗಲಿಲ್ಲ.",
  "wp.home.claimLine": "{business}: {status}",
  "wp.home.businesses": "ನಿಮ್ಮ ವ್ಯಾಪಾರಗಳು",
  "wp.home.startVerification": "ಪರಿಶೀಲನೆ ಆರಂಭಿಸಿ",
  "wp.home.startLabel": "{business} ಗಾಗಿ ಪರಿಶೀಲನೆ ಆರಂಭಿಸಿ",
  "wp.home.addAnother": "ಇನ್ನೊಂದು ವ್ಯಾಪಾರ ಸೇರಿಸಿ ಅಥವಾ ಕ್ಲೇಮ್ ಮಾಡಿ",
  "wp.overview.verification.seeClaim": "ನಿಮ್ಮ ಕ್ಲೇಮ್ ನೋಡಿ",
};
