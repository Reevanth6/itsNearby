# ST-064 Category rules: credentials, and what a restricted category allows

Status: **DRAFT for review, 2026-12-23.** No code before the reviews and the owner's answers in §9.

Scope: 08 §2 and §5 (Q2, Q3, Q5, Q8, Q9, Q11, Q13), PROV-02.2, DEC-071 (R0 launch list, item 5: needed for the pilot, or
"invite no one from those categories instead"), DEC-077 (PGs), ST-060 design §11 (what it left to this story).

## 1. What exists, and what is missing

- **The rules are stored and mostly unread.** Each category's profile has `required_credential` (`MEDICAL_REGISTRATION`,
  `RERA_REGISTRATION`, `TRADE_LICENCE`, `FSSAI_REGISTRATION`, `RBI_REGISTRATION`), `is_restricted`, `is_directory_only` and
  `allowed_location_types`. Only offers read any of it: a restricted or directory-only category takes none.
- **Verification ignores the credential.** Every claim needs one of the same five documents and a storefront photo
  (`EvidenceRules`). A clinic is approved on an electricity bill, and the moderator isn't told a registration is needed.
- **A verified business can add any category.** `PATCH /v1/provider/businesses/{id}` checks only that the category is visible.
  A verified plumber can become "Clinics & doctors" in one save, with the Verified badge. So a check at verification alone is
  no protection.
- **A storefront-only category (spa, Q8) can have a service-area branch.**

## 2. The rule

**A business is shown in a category that requires a credential only while it holds that credential, accepted by staff.**

- It is checked wherever a category reaches the public: a claim's approval, a verified business's category change, and
  publishing a branch. Not in search or the profile's reads, which would hide a category without anyone knowing why.
- The credential belongs to the business and its kind, not to the category: one medical registration covers a clinic that is
  also a hospital. Several doctors in a clinic: one registration is enough for the listing (Q2 says "a").
- It comes from the category's **effective** profile (after inheritance), through `ICategoryRuleSource`, which gains
  `RequiredCredential` and `AllowedLocationTypes`. A category that gains a rule later doesn't unpublish anyone: the next
  category change, approval or publish asks for it, and staff can list who lacks it.

## 3. Slices

| Slice | Contents |
|---|---|
| a, backend | `business_credentials`; the credential as claim evidence; approval, category change and publish check it |
| b, web | The claim form asks for it; the moderator's case shows it and decides it; the profile form says why a category is refused |
| c, backend and web | What each restricted category may offer (§6); "Not a government office" (Q13); spa's storefront rule (Q8) |

Slices a and b make the pilot safe for these categories. **Without them, slice a's refusals alone do**: nobody can enter
them. Slice c can follow the pilot.

**Not here:** automatic checks with NMC, RERA or FSSAI; expiry reminders; pre-moderation of a spa's photos and text (ST-071);
review rules (ST-070); promotions (ST-061); individuals with ID checks (Q6, R1); the PG registration's rules (lawyer, C1).

## 4. The credential

- **`provider.business_credentials`** (migration, number taken at merge): business, kind, the number encrypted
  (`FieldEncryptor`, as a GSTIN is) with its last 4 characters for the owner's screen, status `SUBMITTED`, `ACCEPTED`,
  `REJECTED` or `REVOKED`, the claim it came with, an optional expiry date, who decided and when. One `ACCEPTED` row for each
  business and kind.
- **As evidence:** a new type, `PROFESSIONAL_REGISTRATION`, a file with the number as its reference. A claim on a business
  whose categories need a credential must carry it, besides the document and the photo.
  - The number's shape is checked where the authority fixes one: FSSAI is 14 digits. The others vary by state and council, so
    only length and characters are checked, and the moderator compares the number with the paper.
  - Home food is made at home: a storefront photo would show a private home. For a business with only service-area
    categories the FSSAI paper stands in for it (LOC-05, INV-03).
- **Retention:** the file goes with the claim's evidence, a year after the decision (OD-11). The number stays while the
  business is listed, as the reason it may be; it goes with the business.
- **Public:** nothing in slices a and b. Showing "Registration checked" or the number is the owner's question Q3.

## 5. Where it is checked

| Moment | Check | Refusal |
|---|---|---|
| Submitting a claim | The needed credential is attached | 422 `evidence_incomplete`, naming the kind |
| Approving a claim | Every kind its categories need is accepted, in this decision or earlier | 409 `credential_missing` |
| Changing a verified business's categories | Every kind the **added** categories need is `ACCEPTED` | 422 `credential_required`, naming the category |
| Publishing a branch | As approval | a checklist item, `CREDENTIAL_REQUIRED` |

- **A verified business that wants such a category** sends the paper from its profile page, and staff decide it in the
  verification queue as a new case kind. The category is added by the owner once it is accepted.
- **At the same moment:** all four read the credentials under the business's row lock, which a decision on a credential
  also takes. So a revocation can't land between the check and the write.
- **Revoking** (a licence that lapsed or was false): staff mark it `REVOKED` with a reason, and suspend the shop if it must go
  (ST-081). Revoking alone hides nothing, and the page says so.

## 6. What a restricted category may offer (slice c)

Today every restricted category refuses offers. By rule instead:

| Category | Offers |
|---|---|
| Doctors, clinics, hospitals, AYUSH (Q2) | Services at a starting price only |
| Pharmacies (Q3) | Products, no prescription drugs: a name search can't tell, so a notice, a report reason and moderation |
| Real-estate agents, PGs (Q5) | None: single properties and rooms aren't listed |
| Spa (Q8), home food (Q9), astrology (Q10), document agents (Q13) | As any category |
| Individual tutors and carers (Q6) | None until R1 |

This needs a rule per category, not one flag: a new profile column, `are_offers_allowed`.

## 7. Security and privacy

- A registration number identifies a person (a doctor). It is encrypted, never logged, never in an event, an audit row or a
  URL, and a moderator's reading of it counts and is audited like other evidence (OPS-01.2).
- A conflict of interest is refused as for claims.
- A refusal names the kind of credential, never what another business holds.

## 8. Tests

Each of §5's moments with the credential missing, submitted, accepted, rejected and revoked; a category that inherits its
rule; a category added beside the primary one; two kinds at once; the plumber-to-clinic change; a revocation racing each
moment; a home-food claim without a storefront photo; no number in any log, event, audit row or public answer; the claim form
and the moderator's page with axe and keyboard.

## 9. Questions for the owner

| # | Question | Recommendation |
|---|---|---|
| Q1 | For the pilot: build the full check (slices a and b), or only close these categories (slice a's refusals, about a third of the work)? | **Close them now, build the check after the pilot starts.** The launch list already says to invite no one from them. ST-097 and the rentals wait behind this |
| Q2 | May a home-food seller verify without a storefront photo? | **Yes, with the FSSAI paper**: the photo would show a private home |
| Q3 | Do customers see that a registration was checked? | **"Registration checked", without the number**, once a lawyer agrees to the words |
| Q4 | A verified shop's licence turns out false or lapsed: does the shop disappear by itself? | **No: staff decide**, and suspend it if needed |
