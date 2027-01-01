# Lawyer review pack: decisions needing legal verification or approval

**For:** the lawyer engaged for launch items C1, C5, C6, C7, C8, C9 and C10.
**From:** the product team, 2026-12-27.
**How to use:** each item has an ID (L-01 to L-21), the question, what the product does today, the options we see, and the source. Please answer each with **Approve**, **Change** (say how) or **Not applicable**, and a short reason. Items marked **Urgent** block the pilot.

This pack is not legal advice. It lists the questions our product decisions depend on.

---

## A. Who we are and how people reach us

**L-01. Legal entity, name and address (C7). URGENT.**
- Question: which legal entity runs the service, under which name, and what is its registered office?
- Product today: placeholders. The brand is "PeekNear" for now (DEC-103), not confirmed.
- Options: (a) a company or partnership, as the entity; (b) a sole proprietor's name, which would be public; (c) another structure.
- Source: DEC-079 Q2, OD-01, launch item C7.

**L-02. Grievance officer and timelines (C10). URGENT.**
- Question: confirm the officer's name, email and postal address; confirm the statutory timelines for acknowledgement and resolution, and whether a 48-hour reply target is acceptable.
- Product today: product owner is the officer (DEC-079). Acknowledge in 24 h, resolve in 7 days (LEG-05 c, config; 15 until 2027-01-01, see pack 2 L-26). A 48-hour reply target is proposed in the drafts.
- Options: keep 24 h to acknowledge and 7 days to resolve, plus a 48 h reply target; or change any of them.
- Source: LEG-01, LEG-05 (c).

## B. Seller terms and prohibited items (C8)

**L-03. Seller responsibility and our role (LEG-06). URGENT.**
- Question: are the seller responsibilities in the draft (accurate details, prices as the seller's statement, images owned or licensed, registrations held) enough, and is our position as a listing service (no sale, no payment, no booking) the right one? Does the intermediary protection under the IT Act apply, and what must we do to keep it (notice and takedown)?
- Product today: the draft seller terms, section A, E and F. Liability wording is blank for you.
- Source: LEG-06 (proposal), PR #228.

**L-04. Prohibited items (LEG-07). URGENT.**
- Question: confirm the minimum list of prohibited items, and any others the law bars for a local listing platform.
- Product today: the minimum list in the draft (fake goods, illegal goods and services, unlicensed services, closed categories, misleading content, personal contact details in public text).
- Source: LEG-07 (proposal).

**L-05. Licences and registrations per category (ST-064, DEC-078).**
- Question: for each category that needs a licence or registration, which document is required, and is a check of the document enough? Examples: medical registration (NMC or state council), RERA, FSSAI, trade licence, PG registration, vehicle rental licence.
- Product today: 19 categories closed for the pilot (DEC-078, DEC-123). Credential checks are planned (slice a) but the list of documents per category is not final.
- Source: 08 §5 (credentials), ST-064.

**L-14. Reports and reporter identity (ST-071).**
- Question: does a customer's report need to be kept, and for how long, when it names a shop? Is it fair to hide a listing while staff check?
- Product today: reporter identity is not shown to the shop (RPT-01.2). A report is kept, and its words are encrypted. Retention: one day for the daily limit, 90 days for the keys (05 §4).
- Source: RPT-01, 05 §4.

**L-15. Pricing and ranking disclosures (consumer protection).**
- Question: do the new online-platform rules (E-Commerce Rules 2026, which start 1 January 2027 per IDEA-001) apply to a listing service? If yes: a published "How results are ranked" page, the seller's name and contact on each listing, and a yearly dark-pattern self-check.
- Product today: ranking never depends on payment (D010, INV-02). No ranking page yet. The applicability question is open (IDEA-001, FND-007).
- Source: DEC-077 area, IDEA-001, discovery FND-007.

**L-16. Third-party listings and attribution.**
- Question: is "May sell — availability not confirmed" with the source named enough, and what attribution do we owe OpenStreetMap (ODbL) and DB-IP (the IP geolocation licence)?
- Product today: OSM place data is shown with the source; the DB-IP attribution text is in the search screen. Liability for wrong third-party data is not stated.
- Source: REV-03, INV-05, LOC-04, 02 trust labels.

**L-17. Rentals and PG listings (ST-110 to ST-114, DEC-091).**
- Question: is a PG or co-living listing with a registration enough? Is a rental of vehicles, furniture or equipment that needs a licence covered? Is showing "available" without collecting a deposit fine?
- Product today: PG and co-living are business listings only (DEC-077). No booking, no deposits in the app (INV-01). Women-only PGs show no address (DEC-091).
- Source: DEC-077, DEC-090, DEC-091.

## C. Privacy notice and personal data

**L-06. Consent, withdrawal and the DPDP notice (C5, C9). URGENT.**
- Question: is the consent wording in the draft notice enough for the DPDP Act? Confirm: how withdrawal works for the core service and for marketing; what the notice must say about the Data Protection Board complaint route; and how versioned consent and re-consent work.
- Product today: versioned consent for the Terms and the Privacy Notice; a material change asks for re-consent at next sign-in (LEG-04). Withdrawal for marketing is planned, not built.
- Source: LEG-04, DEC-006, DPDP Act sections on notice and consent.

**L-07. Retention periods (05 §4). URGENT for the notice.** These conflict in our own documents:
- **Audit records:** 05 §4 says security 2 years, financial 8 years. OD-11 and the audit-log build use 3 years. Which applies?
- **Search queries:** 05 §4 says 90 days raw. The search review (ST-032) says raw queries are kept 30 days. Which applies?
- **Sign-in codes:** 24 hours, then deleted; attempt counters 30 days (05 §4). Is that fine?
- **Coarse search events:** 90 days, then aggregated (05 §4).
- **Account deletion timing:** OD-11 says within 30 days; DEC-092 says immediate. Which is the legal promise?
- **A claim on a business (DEC-099):** its papers and its words (the person's and our staff's) are kept 1 year after it is turned down, withdrawn or expires, and 3 years after an approval, also after the account is deleted. A claim never sent in is closed after 90 days and loses both; one withdrawn before it was sent in loses both within a day (DEC-100). Are these fine? The record that a claim was made, with its dates, result and reason code, has no end today: does it need one? Since ST-120 a person without a shop sends a photo of their tools, or of themselves at work. The form asks to leave out other people and homes, and only the staff who check claims see it. Is one line in the notice enough for a photo of a person?
- **What a claimant prepares for a listing (DEC-105):** the name, description and website they would like, which our staff aren't shown, are kept at most 90 days after the approval, until the time to appeal is over after a rejection, and go within a day after a withdrawal and at once with the account. Is that fine?
- **A shop's earlier phone numbers (DEC-102):** kept 90 days after the shop changes them, to undo a change made by someone who isn't the owner. Is that fine, also when a person asks for their own old number to go sooner?
- **Holding one record back:** nothing can keep a single claim past its time for a court order, a police request or a dispute; only a longer time for all. Do we need such a hold before launch?
- **DPDP Rules minimum retention:** the DPDP Rules, from May 2027, may require a one-year minimum for some records (launch item C1, ST-017 S-1). Does this change any period above, the 90 days of an unsent claim included?
- Source: 05 §4, OD-11, ST-017 S-1, DEC-092.

**L-08. Age and children (LEG-02).**
- Question: is the "I am 18 or older" confirmation enough at sign-up? Is there any obligation for parental consent, given that we do not collect data from under-18s? (The mechanism is deferred, LEG-05 d.)
- Product today: 18+ checkbox; under-18 users may browse as guests only.
- Source: LEG-02, LEG-05 (d).

**L-09. Cross-border processing and the WhatsApp provider (DEC-074, DEC-061). URGENT.**
- Question: may the WhatsApp Business provider and Meta process phone numbers and sign-in codes outside India? Are the DPDP restrictions on transfers met for this?
- Product today: DEC-074 allows the provider to process numbers outside India during the pilot. The notice says so.
- Source: DEC-074, DEC-061, DPDP transfer rules.

**L-10. Processors and agreements.**
- Question: which processing agreements do we need, and what must they say? Processors in the draft: WhatsApp provider and Meta, DigitalOcean (Bengaluru), Cloudflare, Grafana Cloud (region to confirm), OpenStreetMap-based Photon place search (our own service), DB-IP (IP geolocation). Later: Aiven (Bengaluru, ADR-17).
- Product today: none signed. The data processing agreements are not drafted.
- Source: ADR-03, ADR-17, ADR-18, 06 architecture.

**L-11. Breach notification (LEG-03).**
- Question: confirm the timelines for notifying the Data Protection Board and affected users, and any short deadline for reporting to CERT-In. Is the runbook (Docs/ops/runbooks/data-breach.md) and its EN and KN templates enough?
- Product today: runbook exists; English templates; tabletop not run (C4).
- Source: LEG-03, C4.

**L-12. Analytics and small groups (LEG-05 a).**
- Question: use a minimum group size of 10 (k = 10) before publishing an aggregate? The documents also say 5 in one place.
- Product today: k = 10 (decided until legal says otherwise).
- Source: LEG-05 (a), 01 ANA-01.2, 05 T-11.

**L-13. Reviews after account deletion.**
- Question: is a review that stays as "Former user" acceptable? Is there a duty to remove it on request?
- Product today: reviews stay with the shop, shown as "Former user" (policy pending).
- Source: 05 §4 (reviews), DEC-092, DEC-089.

**L-18. WhatsApp marketing.**
- Question: opt-in wording, withdrawal, and whether marketing to people who signed up for sign-in only is allowed. Meta's template rules for marketing.
- Product today: marketing is WhatsApp only, with opt-in (DEC-061). Not built yet.
- Source: DEC-061, ST-094.

**L-21. Audit log kept after deletion.**
- Question: may the audit log keep a pseudonymous id, an IP hash and a user agent for 3 years after an account is deleted? Is this disclosed in the notice?
- Product today: yes, disclosed (C5 note).
- Source: C5 note, ST-090, 05 §4.

## D. Languages and launch

**L-19. English only at launch (DEC-071) versus EN and KN (LEG-04). URGENT.**
- Question: LEG-04 asks for the Privacy Notice and Terms in English and Kannada before launch. DEC-071 launches in English only. Is an English-only notice enough for the pilot and the public launch?
- Product today: English drafts only.
- Source: LEG-04, DEC-071, ST-096.

**L-20. Running the pilot before the tracker says READY (DEC-071).**
- Question: is the closed pilot in production, with invited shops and customers, lawful before the notice is signed off? What must be in place for the pilot?
- Product today: the pilot needs C5, C7 and C10 at least. The written exception in DEC-071 covers the pilot.
- Source: DEC-071, launch tracker rule.

---

## E. Items we need from you, in one list

1. L-01 legal entity and name (urgent)
2. L-02 grievance timelines and officer (urgent)
3. L-03 seller responsibility and our role (urgent)
4. L-04 prohibited items (urgent)
5. L-06 consent and the DPDP notice (urgent)
6. L-07 retention conflicts (urgent for the notice)
7. L-09 cross-border processing (urgent)
8. L-19 languages (urgent)
9. L-20 pilot exception
10. The rest (L-05, L-08, L-10 to L-18, L-21) before the public launch

## F. Who answers what
- The product owner (you) answers the product questions in L-02, L-07, L-13 and L-19 before the lawyer does.
- The lawyer answers the legal questions.
- The developer will implement the answers; nothing in the product changes until the answers are recorded in a decision.

---

## G. Product owner's answers, 2026-12-27 (recorded before the lawyer's review)

These are the owner's answers to the product questions. The lawyer confirms or changes each one.

| Item | Owner's answer | Effect on the drafts |
|---|---|---|
| **L-02** grievance timelines | Not sure it is legal. **The lawyer must confirm.** | The 48-hour reply promise is held back until the lawyer confirms it. The legal minimum (24 hours to acknowledge, 15 days to resolve) stays. **Since 2027-01-01: 7 days (pack 2 L-26, BUG-097).** |
| **L-07** audit log period | Lawyer to decide | 3 years kept, marked for the lawyer. |
| **L-07** search words | **30 days** raw, then aggregated | Privacy notice changed from 90 to 30 days. |
| **L-07** account deletion | Lawyer to decide | "At once" (DEC-092) kept, marked for the lawyer. |
| **L-13** reviews after deletion | **Removed with the account** | Privacy notice changed: reviews are removed when the account is deleted, not shown as "Former user". |
| **L-19** languages | **English only at launch** (DEC-071) | Unchanged. The lawyer confirms English-only is allowed. |
