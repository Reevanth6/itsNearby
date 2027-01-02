# BUG-100: barred words in a shop's texts are held until staff have seen them

Design, 2027-01-02, revised the same day after its architecture and security reviews (both: approve with changes; §11). Scope: BUG-100,
LEG-07, 08 §3.26 and §5 Q1, lawyer pack 2 L-41; the owner's decision is DEC-132.

## 1. The rule

A public text that holds a barred word isn't shown to customers until a staff member has seen it and let it through. Saving is never refused:
"bar" is a pub and also a bar of soap.

**Done when** (BUG-100): no text that the list matches reaches a public page unseen, and there is a record that the check ran, with its date
and the list's version.

## 2. What goes public today without staff

| Text | Staff see it first? | So |
|---|---|---|
| A business's name, in English and Kannada | Yes: only a VERIFIED business publishes (`PublishCheck`), and a later name waits for them (DEC-055) | The staff pages point the word out, and an approval is bound to the names the staff member read. The job lists a name that a newer list matches, without hiding it |
| A business's description | No: an edit is public at once | Held |
| A branch's name (both languages) and its public address text | No | Each held on its own |
| The label of a branch's special hours | No | Held, each on its own row, while the hours are current or to come |
| An item: title, description, price unit (both languages), the catalog item's own name, brand, model, batch notes and the attributes that are free text | No | The item is held |
| The starter listings (ST-083) | Their own rules drop such a place (`BARRED_WORD`) | Nothing more, but their writer stamps the check |
| A public email address, the website, a picture | The website only | Out of scope. Reports stay the way (RPT-02) |

An attribute that is a code or a number (a rental's or a room's terms) isn't screened.

## 3. What customers see meanwhile

Only the held text is missing, never the whole shop, as most hits will be innocent (the owner's choice, DEC-132 item 2):

- **Description:** left out. **Address text:** left out; the place itself and the branch's name stay.
- **Branch name:** the business's own name stands in, which staff have seen. **Special hours:** the hours stay, without the label.
- **Item:** the whole item is hidden, as an item is its texts.

The old text isn't kept and shown in its place, as a name's is (DEC-055). It would need a second column for each of about fifteen fields, and
an item whose price is new and whose title is old would be wrong in another way.

The owner's preview leaves out the same texts. A held description lowers the listing's completeness, and so a little its rank, as having none
does.

## 4. The word list

- It stays in the code, `BarredWords`, shared with the starter listings, and gets a **version**. BUG-100 asked for a table. A list in code is
  reviewed, tested and released with its version, and nobody can empty it at run time. A table is worth it once staff edit the list.
- **Three scopes.** Names, descriptions and labels use the whole list. Items leave out the words that are mostly innocent there. Addresses
  leave out the places themselves: "next to … Wines" is a landmark.
- **A word with innocent uses in an item** ("matka", "cracker", "gun") is held only beside a word that tells which is meant; otherwise the
  goods themselves are on the list.
- **More words:** the usual names of the goods in 08 §3.26 with their plurals and spellings, in English and Kannada, and the new groups from
  08 §3.26 and L-41 (prescription medicines, hazardous chemicals, wildlife, loans), only words with few innocent uses. The lawyer's list (L-04,
  L-41) replaces this first one; pesticides and acids wait for that answer.
- **Matching for the screen is a function of its own** (`ScreenedText`), which returns the words found. It folds more spellings than
  `BarredWords.WordsOf` does, and matches Kannada words with their endings. `WordsOf` stays as it is: it also makes the starter listings' keys.
- A word list never catches everything. Reports (RPT-02) and the suspension (ST-081) stay the way for what it misses.
- A word added to the shared list also changes the starter listings' rules, so `StarterPlaceRules.Version` goes up with it.

## 5. The data

**On the row, what the public views need**, on `provider.businesses`, `provider.branches`, `provider.branch_special_hours` and
`catalog.offers`:

- `words_list_version`: the version of the list that the texts were last read with, and `words_checked_at`, when. Version 0 means not checked.
  **Not checked isn't shown**, so a write path that forgets the check fails safe.
- `words_hidden text[]`: the held texts of this row (`DESCRIPTION`; `NAME`, `ADDRESS`; `LABEL`; `ITEM`).
- A trigger on each table sets the version to 0 when a screened text changes, whoever writes it: an older release, or a forgotten path. For an
  offer, `catalog_item_id` counts as a text.
- **The check moves neither `version` nor `updated_at`:** `touch_row` passes over an update of these columns. So a new list disturbs no owner with
  an open form, and doesn't make an old listing look new. A check or a decision that changes what customers see moves the version itself, as
  search refuses an older one.

**The holds**, one row for each held text: `provider.text_holds` and `catalog.offer_holds`. Id, the row it belongs to, the business, the field,
the words found, the list's version, a hash of the text, its state (`WAITING`, `CLEARED`, `REFUSED`, or `ENDED` when the owner changed or removed
the text), the reason code, who decided and when. Never the text. It is four things at once:

- the staff's list, through a partial index over `WAITING`;
- the fence for their decision: a changed text has a new hold, so a decision names the hold, not the row's version, which moves with every
  price and stock change;
- what the earlier refusals of a business were;
- the record that the block ran. The words are emptied when a hold ends, and by `OwnerDataScrub`; the codes stay for the time the lawyer names,
  three years until then, as the audit's.

**The views.** `v_public_branches` masks each text by its own code, `v_public_offers` leaves out a held item. Both are tests of columns on rows
the views read already, with no new join. The label isn't in a view: the two statements of `ProfileStore` that read `note` mask it themselves.
The new version of `v_public_branches` carries on 0094's last condition word for word.

**Two migrations, so that nothing vanishes at a deploy:** the first adds the columns, triggers and tables. The second switches the views, and
refuses to run while a public row is unchecked.

## 6. When it runs

1. **On each save,** in the same transaction, right after the write, and only when a screened text changed. The paths: the business's draft and
   profile, a branch's creation and change, special hours, an item's creation, change and copy, staff taking a pending address. What the starter
   listings' writer and the owner scrub change is left to the job.
2. **After a refusal,** the next changed text in that place always waits for staff, whatever the list says.
3. **The same text again** (an identical copy in another branch of the business) takes over a `CLEARED`: the hash is the same.
4. **A job every five minutes** reads the rows whose list version is older than its own, never just different, and normally finds none. After a
   change of the list, that is all rows once, in batches. Until it is done, a text that only the new list matches stays visible. A `CLEARED` text
   is held again only for a word that staff haven't seen in it. It also ends the hold of a holiday label whose days are over.

**Locks:** the order that exists, business, branch, offer. The job takes its rows `FOR NO KEY UPDATE SKIP LOCKED` and reads the text under that
lock, so it never waits. The staff's decision takes the business, the branch and then the row, and reads the hold under it. Race tests: a save
against the job, and a save against a decision, in both orders.

**Events,** when something public changed: `OfferingChanged` for an item; `BranchUpdated` with `name`, `specialHours` or `business`, and for the
address a new field, `addressText`. It must not be `location`: that hides the branch's whole catalog from search until it is indexed again. The
first check of stored rows sends none, as nothing is hidden by it before the views switch. The web refreshes its pages on branch events, not on
item events, so an item that the job holds can stay on a cached page for up to five minutes. Accepted.

## 7. What staff do

One page, "Words to check", with two sections, as the two modules each answer for their own: shops' texts and items.

- Grouped by business with a count, and the businesses in turn, so that one shop's thousand items don't bury the others. Pages of at most 50. An
  alert for the oldest wait and for many holds of one business. No "allow all".
- Each entry shows the whole text, the words marked, what the business was refused before, and "home-based, area only" where it is so. Never a
  private or a pending address.
- **Allow:** for exactly this text. **Refuse:** with a reason code (goods we don't list, a private address, other). It stays hidden until the
  owner changes it. For the goods themselves, staff have the suspension (ST-081).
- `ModeratorOrPlatformAdmin`, `no-store`, an idempotency key, 409 when the hold is no longer waiting. Nobody sees or decides the holds of a
  business they are part of (`BusinessParties`). Audited with codes and ids, never the text.

## 8. What the owner sees

"Customers can't see this yet: our team checks it first", beside the very item, name, address, label or description, on the web and in the app.
Refused: the reason in plain words, that a change is checked again, and where to object. **The word found isn't named.** No time is promised.
English, with Kannada drafts. The owner's data file holds the state, its date and the reason, not the word; the lawyer is asked about that.

## 9. Slices

1. The screen, the list's version and scopes, the first migration, the check on save, the job. **It hides nothing yet.**
2. The staff's page and decisions, the names bound to the approval, and the second migration: from here on a text is held. Also how long the
   holds are kept, those of a purged item or branch too, and a decision that was taken over from a copy shown as such.
3. The owner's notices, web and Android, and the data file.
4. The prohibited list in the Terms and the seller's acceptance: ST-117, waits for the lawyer. BUG-100 stays open until then.

Slices 2 and 3 should go live together: an owner must see why a text is missing.

## 10. To measure

- The `--rates` search baseline before and after the views switch: search speed comes first.
- How many items a day are held once real catalogs exist. Past about one in fifty, the list is too wide.

## 11. What the reviews changed

Each text is held on its own, and special hours on their own row (before: one state for a branch). The labels are masked where they are read. The
migration is in two steps. A decision is bound to the hold, not to the row's version. A new list moves no version and no date. The address has its
own event field. The locks, the write paths and the race tests are named. A text after a refusal always waits. Three scopes instead of two, and
more words. Who may decide, turn-taking between businesses, retention and the data file are stated. The holds are a table of their own, which
neither review asked for: it answers the fence, the earlier refusals and the record in one place, and the views don't join it.
