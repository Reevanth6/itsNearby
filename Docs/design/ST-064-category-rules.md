# ST-064 Category rules: credentials, and what a restricted category allows

Status: **APPROVED by the owner, 2026-12-23 (DEC-078)**; slice 0 built. Revised once after the architect review (A-1 to A-8) and the security and product review
(S-1 to S-8): both APPROVE WITH CHANGES.

Scope: 08 §2 and §5 (Q2, Q5, Q6, Q8, Q9, Q11, Q13), PROV-02.2, DEC-071 (R0 launch list, item 5: needed for the pilot, or
"invite no one from those categories instead"), DEC-077 (PGs), ST-060 design §11.

## 1. What exists, and what is missing

- **The rules are stored and mostly unread.** Each category's profile has `required_credential`, `is_restricted`,
  `is_directory_only` and `allowed_location_types`. Only offers read any of it.
- **Verification ignores the credential.** Every claim needs one of the same five documents and a storefront photo
  (`EvidenceRules`). A clinic is approved on an electricity bill, and the moderator's case doesn't show the categories.
- **A verified business can add any visible category** (`PATCH /v1/provider/businesses/{id}`): a verified plumber can become
  "Clinics & doctors", with the Verified badge. A check at verification alone is no protection.
- **A credential isn't the only rule unenforced** (S-4): individual tutors, maids, nannies, cooks, drivers and attendants are
  R1's (Q6) and can list today; document agents list without the label "Not a government office" that Q13 requires.

## 2. Slices

| Slice | Contents | When |
|---|---|---|
| 0 | **Closed categories:** no business can enter them | The pilot |
| a | The credential: stored, asked for with a claim, decided by staff; categories open one by one | After the pilot starts |
| b | A verified business sends a credential to add a category: its own queue, as renames have | After a |

**Moved out:** offers in restricted categories (its own story: Catalog must then check the credential itself, on create, edit,
copy and publish, as an offer's category needn't be the business's, A-4); spa's pre-moderation (ST-071); promotions (ST-061);
individuals (Q6, R1); PGs' registration (ST-114, waiting for the lawyer; PGs stay as they are).

## 3. Slice 0: closed categories

- **A new profile field, `is_closed_to_businesses`** (additive migration, its number taken at merge, inherited like the
  others). Data, not code: opening a category later is one row. `CategoryRules` gains `IsClosedToBusinesses`.
- **Closed** (§8 Q1): every category that requires a credential, home tutors, the five individual care categories and the two
  for document agents, and banks: 17 categories named below, and 6 kinds of doctor that inherit it. Two more since DEC-123: lawyers and notaries (0091).

| Rule | Categories |
|---|---|
| Q2 medical registration | Clinics & doctors (and its 6 kinds), hospitals & nursing homes, AYUSH |
| Q5 RERA | Real-estate agents |
| Q8 trade licence, storefront only, pre-moderated | Spa & massage |
| Q9 FSSAI | Home-made food & tiffin |
| Q11 RBI; banks are only our own listings | Money exchange, gold loan, banks & ATMs |
| Q6 individuals wait for R1 | Home tutors; babysitters & nannies, elder care, maids, cooks, personal drivers |
| Q13 the label isn't built | RTO documentation agents, documentation agents |

- **Refused, 422 `category_closed`,** in the business's words: "We can't list this kind of business yet."

| Moment | Where | Note |
|---|---|---|
| Creating a draft | `BusinessDraftService` | |
| Changing categories | `BusinessProfileService` | Only for categories **added**, whatever the business's status |
| Opening a claim, and sending it in | `ClaimService`, `ClaimEvidenceService` | Opening it, so nobody uploads papers for nothing (code review S-1) |
| Approving a claim | `VerificationDecider`, categories read after the business lock | Covers old drafts, reclaims, linked claims and changes while a claim waits. The API names the category; the moderator's page shows a case's categories with slice a |

- Publishing already needs a verified
  business, and none was verified before this (nothing is deployed).
- **A category with no rules (hidden or unknown) is refused**, as now. The rules are read before the transaction, from a
  snapshot up to 5 minutes old, and older while its reload fails (A-6); a category closed later puts nobody out.
- **The web's category picker** finds a closed category all the same, with "We can't list this kind of business yet." in
  place of its controls, and asks them not to choose another: left out, the person would search again or choose a wrong one. Customers still see them: the home
  page and search don't change.
- **Unclaimed listings** (ST-083's seeds) are inserted directly and aren't touched; an owner can't claim one in a closed
  category until it opens (Q3). Banks are the only closed ones seeded (DEC-078 item 4).

## 4. Slices a and b, in outline

- **`provider.business_credentials`:** business, **kind**, the number encrypted with its last 4 characters, status, the claim
  or request it came with, an optional expiry, who decided. A separate table, as evidence is purged with its claim.
- **As evidence:** a type that stores its kind, so a business that needs two says which paper is which (A-3). A spa's trade
  licence may be the one it also gives as its document.
- **Only this claim's credential counts, or one accepted by the approval that verified the business** (S-1): evidence can be
  marked accepted within a rejection, and one claimant's paper must not serve another.
- **Lock order:** claimant, business advisory lock, claims, cases, business row, credentials (A-5).
- **Moderators see** the categories as they are now and the kind each needs (S-6).
- **Revoking** leaves the listing and its Verified badge up, so the page leads staff at once to suspend the shop or remove the
  category (S-8).
- **Retention (S-2):** an unaccepted number goes with its evidence. An accepted one needs an end after archiving, revocation
  or the owner's deletion, set with the lawyer and added to 05 §4 (C1, C5). Evidence of an approved claim is kept 3 years,
  not one.
- **A spa stays closed** until its storefront rule and pre-moderation both exist (S-3, A-8).
- **Businesses that visit their customers:** whether they need a storefront photo is a question for every one of them, plumbers
  too, not only home food (S-7). Evidence is private, so this is about collecting less, not about a leak. It changes
  PROV-02.2.

## 5. Security and privacy

- A registration number identifies a person: encrypted, never logged, never in an event, an audit row or a URL; reading it is
  audited like other evidence.
- A refusal says what we can't list yet, never what another business holds.

## 6. Overlap with other work

ST-081's branch and its parked account part change `VerificationDecider`, `ProviderModule` and `BusinessProfileApiTests`. Slice
0's check in `ProblemOfAsync` is one line beside theirs; whichever merges second resolves it.

## 7. Tests of slice 0

Each closed category refused at each moment, one that inherits the rule among them; a closed category beside an open primary;
a category already held is no obstacle to other edits; the plumber-to-clinic change; a claim whose categories change while it
waits; a claim approved after its category closed; the 17 and the 6 exactly, against the catalogue; open categories
unchanged; the picker's reason announced, with nothing to choose.

## 8. The owner's answers

All three recommendations were agreed, and banks were closed too after the code review (DEC-078).

| # | Question | Recommendation |
|---|---|---|
| Q1 | Close the categories of §3 for the pilot and build the credential check after it starts? The cost: no real clinic, estate agent, spa, home-food seller, tutor, maid or driver can join until then | **Yes** |
| Q2 | Eye clinics, physiotherapy, diagnostic labs, home nursing and counselling need no registration in the approved rules. Leave them open? | **Yes for the pilot, by invitation**; ask the lawyer which need one |
| Q3 | May seeded listings (ST-083) include clinics and others in closed categories? | **No**, until they can be claimed |

Later, with slice a: the storefront photo for sellers who visit their customers; what customers are told of a checked
registration, with the lawyer; how long a number is kept.
