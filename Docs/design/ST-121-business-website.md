# ST-121: a business's website for customers, once staff have approved the link

Design, 2026-12-29. Scope: DEC-107. Launch: 15 January 2027. Reviewed the same day by an independent reader for the architect and for
security: APPROVE WITH CHANGES twice, no blocker; the 17 findings are taken (§11).
It follows the review of a verified business's new name (DEC-055, ST-053 design §21), and differs where a link differs from a name.

## 1. What is there today

`provider.businesses.website_url` holds what the owner typed (API-40.3, API-40.4): https only, and no chat or group link (DEC-032). No
public answer has it (security review ST-040). Every public read goes through `provider.v_public_branches`; the owner's preview reads
the tables with the view's rules (`ProfileStore.PreviewBranchSql`).

## 2. The rule

A link has two values: **the one the owner asked for** (`website_url`, as today) and **the one staff approved**
(`approved_website_url`, new). Customers only ever get the approved one.

| The owner | Asked for | Approved | Customers see |
|---|---|---|---|
| saves a first link A | A | – | nothing |
| (staff approve A) | A | A | A |
| changes it to B | B | A | A |
| takes B back | A | A | A |
| (staff refuse B) | A | A | A |
| empties the field | – | – | nothing, at once |
| (staff stop showing A) | – | – | nothing, at once |

**A link waits when** the business is VERIFIED and not archived, and a link is asked for that isn't the approved one:

```sql
website_url IS NOT NULL AND website_url IS DISTINCT FROM approved_website_url
AND verification_status = 'VERIFIED' AND archived_at IS NULL
```

That is one constant in the code (`BusinessWebsites.WaitsSql`), used by the list, the item, the decision, the owner's answer and the
staff's business page, and it is the index's condition. It is worked out from the row and not stored, so nothing has to start a review:
a link written in a draft waits from the moment the claim is approved, and so does every link stored before this is built (DEC-107
item 4).

**Why the approved one gets the new column, not the waiting one:** during a rolling deployment the previous release still writes
`website_url`. Like this, whatever it writes waits. The other way round it would be public without a review.

## 3. The data (migration 0086, additive)

- `approved_website_url text`: https, at most 500 characters.
- `website_asked_at timestamptz`, `website_asked_by uuid`: when and by whom the waiting link was asked for: the list's order, the
  decision's second fence, and the rule that nobody decides what they asked for. Set when a link is asked for, at creation too; cleared
  when it no longer waits (approved, refused, taken back, emptied, scrubbed). Both are null for a link from before and for one the
  previous release writes; the list then orders by the day the business was created.
- `previous_website_url text`, `previous_website_ended_at timestamptz`: the last approved link that customers no longer get, for staff
  alone, as DEC-056 keeps the last name: without it nobody could say which link a complaint is about. The audit holds codes, never the
  link.
- **No approved link without one asked for:** a CHECK, and a `BEFORE UPDATE` trigger that clears the approved link when `website_url`
  becomes null. The previous release empties `website_url` alone; without the trigger its row would show the old link again as soon as
  the owner saved another one. With the CHECK alone its save would fail.
- The index of the staff list, on `(coalesce(website_asked_at, created_at), id)`, over the waiting links only.
- `v_public_branches` gains `website` at its end: the approved link.
- **Order:** the migration runs before the new API, which reads the view's new column. The previous API and worker run on the new
  database unchanged, so rolling the API back is safe.
- **A later write that takes a business's VERIFIED away** (PROV-03.4) must also put `website_url` back to the approved link, or the next
  owner's verification would make the last one's link wait (0058 says the same of a name). A reclaim does it itself (§6).

## 4. Which links are taken

`WebsiteLink.ProblemOf`, for a business, a claimant's draft (API-40.21b) and an approval:

- at most 500 characters, no space, no backslash and no hidden or joining character (`VisibleText`);
- an absolute `https` address without a user name (`https://google.com@evil.example` opens the second host) and on the usual port;
- a host name with a dot whose last part is letters or `xn--…`: no IP address in any notation, no `localhost`, no trailing dot;
- no chat or group link, as today.

**The host is read in its ASCII form,** as a browser opens it, for each of these rules and for staff: full-width letters or an
ideographic dot write the same host. .NET gives no such form for a few hosts it otherwise takes; those are refused.

**A PATCH checks a link only when it changes it,** else an owner whose old link breaks a new rule could change nothing else. Such a link
can't become public: **the approval checks it again** and answers `422 website_not_allowed`; staff refuse it.

## 5. The API

- **API-21.1** gains `hasWebsite` (for everyone, as `hasPhone`) and `website` (only with `contactAccess: AVAILABLE`, API-21.0, ADR-12).
  A guest learns that there is one to sign in for, never which. A shop closed for good keeps both, as it keeps its contacts (DEC-034);
  the pages show no buttons for it. The owner's preview shows what customers see now.
- **API-40.4** keeps `website` as the link asked for, for whoever may edit the profile, and gains `websiteReview`
  `{ approved: string | null }` while it waits. **Anyone else with a role gets the approved link as `website`** and no `websiteReview`, as
  they aren't told of a waiting name. **Taking it back** is a PATCH with the approved link, or with an empty one when there is none.
  Asking for a link is not a public change, so it writes no `BranchUpdated`; emptying an approved one is.
- **`GET /v1/admin/business-websites`** (50 a page, oldest first), **`GET …/{businessId}`**, **`POST …/{businessId}/decision`**: the
  policy (`ModeratorOrPlatformAdmin`, staff factor), the `Idempotency-Key`, `no-store` and the paging of the rename addresses. An item
  holds the business's name, the approved link, the link asked for, **each link's host in its ASCII form** (so that a look-alike letter
  shows as `xn--…`), since when, the verification and the operational status, the categories, the shops' localities and the number of
  branches. Never who asked (security S-12 of ST-053). A suspended or closed business is listed, with its state.
- **The decision names the link and the time that were read** (`website`, `requestedAt`). Under the lock, in this order: `404` when no
  link waits (also for a business no longer VERIFIED; nothing is stored that could be dropped), `403` for a conflict of interest, `409`
  when the link or the time is another, `422` for an approval of a link that §4 refuses.
- Reasons. Show it: `OWN_WEBSITE`, `OWN_PAGE_ELSEWHERE` (its own page on another site). Don't show it: `OTHER_BUSINESS`, `CHAT_OR_GROUP`,
  `APP_DOWNLOAD`, `UNSAFE_OR_ADULT`, `DOES_NOT_OPEN`, `OTHER`. A refusal needs a note of 10 characters, as for a name.
- A refusal puts the approved link back as the one asked for, or none.
- **`POST …/{businessId}/removal`: staff stop showing an approved link** (a site that was sold, or turned bad), whatever the business's
  verification or operational status, and without hiding the shop. The body names the link read, a reason of the refusals above and a
  note. `404` when there is no approved link, then `403`, then `409` when it is another. It clears the approved link, and the one asked
  for if it is the same; another one keeps waiting.
- **Conflict of interest** is the wide rule of ST-081 (`BusinessParties`: a role now or ever, its creator, a claim in any status), and
  whoever asked for the link.
- **Recorded in the same transaction (CS-47):** `BUSINESS_WEBSITE_APPROVED`, `_REJECTED`, `_REMOVED` with the reason, the masked note and
  no link; `BranchUpdated` for each published branch when the public link changes (the web's stored pages are refreshed by it); and the
  event `BusinessWebsiteDecided` (`APPROVE`, `REJECT`, `REMOVE`, with the reason code and no link), for the message to the owner (ST-070).
  An owner's own change is the audit's `BUSINESS_PROFILE_CHANGED` with the field `WEBSITE`, as today.

## 6. When the business changes hands or closes

- **It loses its last owner** (BUG-032): both links and the previous one go (`OwnerDataScrub`). A link may be the person's own page on
  another site, nothing says which it is, and afterwards nobody could remove it: the reason why every contact goes (AC-ID-05.a). A link
  that waited gets the audit row `BUSINESS_WEBSITE_DROPPED`, as a waiting name does.
- **A reclaim** puts `website_url` back to the approved link, so that nothing an earlier owner asked for waits again.
- A claimant's draft of an existing listing (ST-119): its website reaches the listing only by the owner's Save, so it waits like any
  other. The draft doesn't start from the listing's link: a listing without an owner has none.
- The person's own file has the link asked for already; it gains the approved and the previous one.

## 7. At the same moment

- The decision, the removal, the owner's PATCH, a suspension and the loss of the last owner all lock the business row
  `FOR NO KEY UPDATE`, so one comes after the other, and none takes a branch's lock before it (CS-45). The decision then compares the link
  and the time, so a change in between is a `409` and never an approval of something unread. An owner's page from before a decision
  gets `412`.
- **A page behind an approved link can change later,** and a domain can pass to somebody else. No review prevents that. What limits it:
  the link opens with `noopener noreferrer`, customers can report a listing (ST-071), and staff can stop showing it.

## 8. The screens (drawing `8-website.png`, approved)

1. **The shop's page, web and Android:** "Website" after Directions, also for a business that has nothing else to press (a service without
   a phone number). Not on an item's page, which shows the same bar: the drawing shows the shop's page.
   - Signed in: a link that opens a new tab, `noopener noreferrer`. Only an `https` link is ever opened.
   - A guest signs in first and lands back on the page, where the website opens **in the same tab**, as Directions does, but without a
     referrer: a new tab that no press asked for is stopped by the browser. If the link is gone by then, the page says so, as Call does.
   - On Android the approved website opens in the phone's browser, for a guest right after the sign-in. The bar stands two buttons to a
     line, so that with four of them it is as high as with three.
   - No tap is counted (§10). A missing `hasWebsite` (an older API or a stored page) reads as no website.
2. **The owner's profile, web:** under the field, "Waiting for our team to check your website: {link}. Customers don't see it until
   then.", or with an approved one "Customers see {approved} until then.", and "Take the link back".
3. **Staff:** "Websites" in the menu after "Names", the list, and the page with the guidance and the decision. "Open it in a new tab"
   sends no referrer, so the site doesn't learn the console's address. The host stands on a line of its own, and a link whose host the
   API couldn't read isn't offered to open. The guidance adds two sentences to the drawing's: what "xn--" means, and that a short link
   shows where it leads only once it is opened (security review S-2, S-3; the owner agreed, 2026-12-29).
4. **Staff, the business's page (drawing `9-stop-showing.png`, approved 2026-12-29):** a card "Website" between the suspension and the
   people: what customers see now with "Open it in a new tab", the address it opens, "Before that" with its end, and a link to the check
   when one waits. "Stop showing it" opens a form as the suspension's, with a refusal's reasons and a note, but no authenticator code:
   the shop stays, and the owner can ask again. A moderator may do it too (§5). It names the link that was read; when customers get
   another by then, the page is read again and the form is gone.
   - No card for a business that never had a link, and no button on an archived one.
   - After a lost answer the same change is sent again with the same key, and Cancel reads the page again.

## 9. Slices and tests

| Slice | What |
|---|---|
| a | migration, API, audit, events, retention and the person's file |
| b | the web: the shop's page, the owner's profile, the staff pages, the workflow pages |
| c | Android's button |
| d | the card with "Stop showing it" on the staff's page of a business |

Tests beyond each address's own: an owner's PATCH against a decision, both ways; two staff at once; an approval against the last owner
leaving; a link emptied by the previous release's SQL and another saved after it; a guest's answer has `hasWebsite` and no link; a waiting
link is in no public answer, audit row or event; the preview equals the public answer; each notation of §4; a role holder who can't edit
gets the approved link.

Lists that grow: `ClientErrors.Pages`, `web/src/lib/faults/pages.ts`, `staff-pages.ts`, `RequestLimitTests`, `ProviderSchemaTests`,
`PersonalDataCoverageTests`, `ProfilePrivacyTests`; 03 §2, §3.2 and §4 are ST-086's update.

## 10. Not built

- Counting taps on "Website" (ENG-04 names calls, WhatsApp and directions; an owner's figures don't show it yet).
- Opening or checking the link by machine. Staff open it themselves; a server that fetches addresses people type is a risk of its own.
- The website on a result card or an item's page, and more than one link.

## 11. The review's findings, and where each is answered

1 removal by staff: §5. 2 a link emptied by the previous release: §3. 3 which links: §4. 4 after the sign-in: §8. 5 the last owner leaves:
§6. 6 one condition: §2. 7 not VERIFIED, and a reclaim: §3, §5, §6. 8, 9 who asked: §3, §5. 10 the previous link: §3. 11 the second fence: §5.
12 a role that can't edit: §5. 13 suspended or closed: §5. 14 the button's cases: §8. 15 the order of a deployment: §3. 16 tests and 17 lists: §9.
Findings 1, 5 and 10 go beyond the owner's first four items: DEC-107 items 5 to 7, which the owner approved the same day.
