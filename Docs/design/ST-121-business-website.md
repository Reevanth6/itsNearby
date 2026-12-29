# ST-121: a business's website for customers, once staff have approved the link

Design, 2026-12-29. Scope: DEC-107, whose four items and drawing the owner approved the same day. Launch: 15 January 2027.
It follows the review of a verified business's new name (DEC-055, ST-053 design §21), and differs where a link differs from a name.

## 1. What is there today

`provider.businesses.website_url` holds what the owner typed (API-40.3, API-40.4): https only, and no chat or group link (DEC-032). No
public answer has it (security review ST-040). Every public read goes through `provider.v_public_branches`.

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

**A link waits when** the business is VERIFIED and not archived, and the link asked for isn't the approved one. That is worked out from
the row, not stored, so nothing has to start a review: a link written in a draft waits from the moment the claim is approved, and so
does every link stored before this is built (DEC-107 item 4). The name's review stores its waiting value in columns of its own instead;
the difference is that a name always has a public value, and a link may have none.

**Why the approved one gets the new column, not the waiting one:** during a rolling deployment the previous release still writes
`website_url`. Like this, whatever it writes waits. The other way round it would be public without a review.

## 3. The data (migration 0086, additive)

- `approved_website_url text`, with the same `https://` check; `website_asked_at timestamptz` and `website_asked_by uuid`, for the staff
  list's order and the rule that nobody decides what they asked for themselves. Both are null for a link from before; the list then
  orders by the day the business was created.
- An index for the staff list over the waiting links only, on `(coalesce(website_asked_at, created_at), id)`.
- `v_public_branches` gains `website` at its end: the approved link while the owner still has one,
  `CASE WHEN website_url IS NOT NULL THEN approved_website_url END`. So a link emptied by the previous release is gone for customers too.

## 4. The API

- **API-21.1** gains `hasWebsite` (for everyone, as `hasPhone`) and `website` (only with `contactAccess: AVAILABLE`, API-21.0, ADR-12).
  A guest learns that there is one to sign in for, never which. The owner's preview shows what customers see now.
- **API-40.4** keeps `website` as the link asked for and gains `websiteReview` `{ approved: string | null }` while it waits, for whoever
  may edit the profile. **Taking it back** is a PATCH with the approved link, or with an empty one when there is none: no new address.
  In a PATCH, `website_asked_at` and `website_asked_by` are written when the link asked for changes, and an emptied link empties the
  approved one in the same UPDATE. Asking for a link is not a public change, so it doesn't rebuild the search; emptying an approved one
  is.
- **`GET /v1/admin/business-websites`** (50 a page, oldest first), **`GET …/{businessId}`**, **`POST …/{businessId}/decision`**: the
  shape, the policy (`ModeratorOrPlatformAdmin`, staff factor), the `Idempotency-Key`, `no-store` and the order of the refusals of the
  rename addresses. An item holds the business's name, the approved link, the link asked for, since when, the categories, the shops'
  localities and the number of branches: public facts and the link, never who asked (security S-12 of ST-053).
- **The decision names the link that was read** (`website`): it is approved only while it is still the one asked for, else `409`. A time
  stamp, as the name has, would do too; the link itself can't be mistaken.
- Reasons. Show it: `OWN_WEBSITE`, `OWN_PAGE_ELSEWHERE` (its own page on another site). Don't show it: `OTHER_BUSINESS`, `CHAT_OR_GROUP`,
  `APP_DOWNLOAD`, `UNSAFE_OR_ADULT`, `DOES_NOT_OPEN`, `OTHER`. A refusal needs a note of 10 characters, as for a name.
- A refusal puts the approved link back as the one asked for, or none. The owner is told once messages are sent (ST-070), as for a name:
  the event `BusinessWebsiteDecided` is written now.

## 5. At the same moment

- The decision and the owner's PATCH both lock the business row `FOR NO KEY UPDATE`, as the name's do, so one comes after the other. The
  decision then compares the link, so a change in between is a `409` and never an approval of something unread.
- An approval writes the row, the audit entry, `BranchUpdated` for each published branch (the web's stored pages are refreshed by it) and
  the event in one transaction (CS-47).
- **A page behind an approved link can change later,** and a domain can pass to somebody else. No review prevents that. What limits it:
  the link opens in a new tab with `noopener noreferrer`, customers can report a listing (ST-071), and staff can suspend the business
  (ST-081).

## 6. When the business changes hands or closes

- It loses its last owner (BUG-032): the approved link stays, as its public words do (DEC-089); a waiting one is dropped, and who asked
  is cleared, as for a waiting name (`OwnerDataScrub`).
- A claimant's draft of an existing listing (ST-119): its website reaches the listing only by the owner's Save, so it waits like any
  other.
- The person's own file has the link asked for already; the approved one is added when it differs.

## 7. The screens (drawing `8-website.png`, approved)

1. **The shop's page, web and Android:** "Website" after Directions. A guest is asked to sign in and lands back on the page, where the
   link opens after the sign-in as Directions does. Only an `https` link is ever opened. A permanently closed shop shows no buttons.
2. **The owner's profile, web:** under the field, "Waiting for our team to check your website: {link}. Customers don't see it until
   then.", or with an approved one "Customers see {approved} until then.", and "Take the link back".
3. **Staff:** "Websites" in the menu after "Names", the list, and the page with the guidance and the decision. "Open it in a new tab"
   sends no referrer, so the site doesn't learn the console's address.

## 8. Slices

| Slice | What |
|---|---|
| a | migration, API, audit, events, retention and the person's file |
| b | the web: the shop's page, the owner's profile, the staff pages, the workflow pages |
| c | Android's button |

## 9. Not built

- Counting taps on "Website" (ENG-04 names calls, WhatsApp and directions; an owner's figures don't show it yet).
- Opening or checking the link by machine. Staff open it themselves; a server that fetches addresses people type is a risk of its own.
- The website on a result card, and more than one link.
