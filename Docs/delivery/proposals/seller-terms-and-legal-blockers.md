# Proposal: seller terms (LEG-06, LEG-07) and four legal launch blockers

**Status:** PROPOSED. Not approved. Launch blockers are recorded in `Docs/launch-readiness.md` (rows C7 to C10) as NOT_STARTED, pending the owner's decision.
**Date:** 2026-12-26
**Prepared as:** draft for the product owner and the lawyer. Legal wording is for the lawyer (C1, C5).

## 1. Why

Before launch the site must state who runs it, who answers complaints, what sellers are responsible for, and how phone numbers are used. None of these is in the requirements yet in a form the lawyer can draft from.

## 2. LEG-06: sellers are responsible for their listings

**Requirement (proposed):** Every business that publishes a listing, offer or image accepts, at verification and at each publish, that:

| Part | Rule | Check in the product |
|---|---|---|
| a | The seller is responsible for its product details, descriptions, prices, units and stock. | The seller confirms this at verification (ST-050) and on the first offer publish (ST-060). |
| b | Each image the seller uploads must be its own or one it has the right to use. | Attested at upload (ST-053 media); the image is reported like any other content (ST-071). |
| c | Prices and stock are the seller's statement. The platform shows the freshness rule (INV-06), not a guarantee. | Existing freshness labels and the "may sell" label (SRCH-05). |
| d | A listing that breaks LEG-07 can be hidden or removed, and the seller's account suspended. | Staff suspend (ST-081) and the moderation queue (ST-071). |

**Acceptance (draft):**
- The Terms (ST-080, C5) carry the four parts in EN and KN (KN deferred, DEC-071: English at launch).
- The seller accepts the seller terms at verification and records the version (LEG-04 versioned consent).
- A seller can't publish an offer before accepting the current seller terms (a new gate on ST-060).

## 3. LEG-07: prohibited items

**Requirement (proposed):** No listing may offer, and no seller may sell, through itsNearby:
1. counterfeit or fake goods, including fake brands and fake certificates;
2. illegal goods or services, and any item barred by law (for example some medicines, weapons, or tobacco sold without a licence);
3. services that need a registration, licence or credential the seller doesn't hold (the credential rules, ST-064);
4. anything in the restricted categories that ST-064 closes for the pilot (19 categories, DEC-078 and DEC-123).

**Check in the product:**
- A category rule (ST-064) and the credential check at verification.
- Reports (ST-071, trimmed, in PR #226) and the staff queue.
- Staff can hide a listing or suspend an account (ST-081).

**Open:** the full list of prohibited items is a lawyer question (C1). This proposal lists the minimum.

## 4. Four launch blockers (added to the tracker)

| Row | Blocker | Owner | Done when |
|---|---|---|---|
| **C7** | Contact details published: legal name, registered office address, customer care phone and email | Owner (OD-01 legal entity) + Legal | Shown in the site footer and Terms; the legal name is decided |
| **C8** | Seller terms (LEG-06) and prohibited items (LEG-07) in the Terms; acceptance recorded | Legal + Developer (ST-080, ST-060) | The lawyer signs the wording; sellers accept the current version before publishing |
| **C9** | Privacy Notice explains OTP phone use: why the number is collected, that WhatsApp (Meta) sends the code and may process it outside India (DEC-074), how long it is kept, and that businesses never receive it (ADR-12) | Legal + Developer | Notice published in the sign-up sheet and Settings → Legal, with its version |
| **C10** | Grievance officer named on the site (name, email, postal address); acknowledge within 24 h (statutory); reply target 48 h | Product owner (DEC-079) + Developer | Officer details live (config), queue live, the 48 h reply target shown to complainants; `support@` address set up and tested |

**Note on C10:** the requirement LEG-05 (c) sets 24 hours to acknowledge and 7 days to resolve (15 until BUG-097). The 48-hour reply target is stricter and can be added without breaking that rule. The owner decides the target.

## 5. Decisions needed

1. Approve LEG-06 and LEG-07 as drafted, or change them.
2. Confirm the legal entity and its name (C7, OD-01).
3. Confirm the grievance reply target (48 h) and the `support@` address (C10).
4. Ask the lawyer to draft the seller terms and the privacy notice from this proposal (C8, C9).

## 6. Not done yet
- Requirement IDs LEG-06 and LEG-07 are not yet in `ReqSec/05`.
- ST-080's Terms text is not changed.
- No stories are created. A story for the seller acceptance gate would come after approval.
