# BUG-100: barred words in a shop's texts are held until staff have seen them

Design, 2027-01-02. Scope: BUG-100, LEG-07, 08 §3.26 and §5 Q1, lawyer pack 2 L-41; the owner's decision is DEC-132. **Not yet reviewed** by
the architect or for security: both come before any code.

## 1. The rule

A public text that holds a barred word isn't shown to customers until a staff member has seen it and let it through. Saving is never refused:
"bar" is a pub and also a bar of soap.

**Done when** (BUG-100): no barred word reaches a public page unseen, and every check has a stored result with its date and the list's version.

## 2. What goes public today without staff

| Text | Staff see it first? | So |
|---|---|---|
| A business's name, in English and Kannada | Yes: only a VERIFIED business publishes (`PublishCheck`), and a later name waits for them (DEC-055) | The two staff pages point the word out. No hold of its own |
| A business's description | No: an edit is public at once | Held |
| A branch's name, its address text, the labels of its special hours | No | Held |
| An item: its title, description, brand, model, attributes, price unit and batch notes | No | Held |
| The starter listings (ST-083) | Their own rules drop such a place (`BARRED_WORD`) | Nothing more |
| A picture | No | Out of scope: no text to read. Reports stay the way (RPT-02) |

## 3. What customers see meanwhile

Only the held text is missing, never the whole shop, as most hits will be innocent (the owner's choice, DEC-132 item 2):

- **Description:** left out. **Address text:** left out; the place itself stays.
- **Branch name:** the business's own name stands in, which staff have seen. **Special hours:** the hours stay, without the label.
- **Item:** the whole item is hidden, as an item is its texts.

The old text isn't kept and shown in its place, as a name's is (DEC-055). It would need a second column for each of about fifteen fields, and
an item whose price is new and whose title is old would be wrong in another way.

## 4. The word list

- It stays in the code, `BarredWords`, shared with the starter listings, and gets a **version**. BUG-100 asked for a table. A list in code is
  reviewed, tested and released with its version, and nobody can empty it at run time. A table is worth it once staff edit the list.
- **Two scopes.** Names and descriptions use the whole list. Items leave out the words that are mostly innocent there ("bar", "bars", "arms",
  "pub"): soap, chocolate and a chair have them. What those words would catch in an item names the goods as well ("beer", "gun").
- **New groups**, from 08 §3.26 and L-41: prescription medicines, hazardous chemicals, wildlife, loans. Only words with few innocent uses. The
  lawyer's list (L-04, L-41) replaces this first one; pesticides and acids wait for that answer.
- A word added to the shared list also changes the starter listings' rules, so `StarterPlaceRules.Version` goes up with it.

## 5. The data (one additive migration)

On `provider.businesses` (the description), `provider.branches` and `catalog.offers`:

- `words_state`: `UNCHECKED`, `CLEAN`, `WAITING`, `CLEARED` or `REFUSED`; `words_checked_at`; `words_list_version`; `words_found text[]`.
- **`UNCHECKED` is the default and isn't shown.** A write path that forgets the check then fails safe. A trigger puts a row back to `UNCHECKED`
  when a screened text changes and the check's time doesn't, so an older release can't slip a text past either.
- The special hours and the batches are screened with their branch and item; the trigger for the hours stands on their own table.
- `v_public_branches` leaves out the texts of a row that is not `CLEAN` or `CLEARED`, and `v_public_offers` leaves out the item. Every public
  read and both search sources go through these two views. The owner's preview keeps its own copy of the rule in step.
- A partial index over the `WAITING` rows, for the staff's list.

The new migration replaces `v_public_branches`, so it carries on 0094's last condition word for word.

## 6. When it runs

1. **On each save,** in the same transaction, over the whole row's texts when one of them changed. A price or stock change doesn't run it.
2. **A daily job** checks what is `UNCHECKED` or was checked with an older list, in batches. Its first run is the one-time check of what is
   stored already. A row that staff `CLEARED` is held again only if the newer list finds a word that they haven't seen in it.

A change of state writes the event that search listens to already (`BranchUpdated`, `OfferingChanged`).

## 7. What staff do

One page, "Words to check": published items, branches and descriptions that wait, the oldest first, with the whole text and the word marked.

- **Allow:** `CLEARED`, for exactly this text. Any later change of it is checked anew.
- **Refuse:** `REFUSED`, with a reason code. The text stays hidden until the owner changes it. For the goods themselves, staff have the
  suspension (ST-081).
- The same safeguards as for a name: the decision names the version read (409 if it changed), nobody decides on a business they are part of
  (`BusinessParties`), and it is audited with codes and ids, never the text.

## 8. What the owner sees

"Customers can't see this yet: our team checks it first", beside the item, the branch or the description, on the web and in the app. Refused:
"Our team didn't allow this text. Change it to show it." **The word found isn't named:** that would teach how to get round the list. No time is
promised. English, with Kannada drafts.

## 9. Slices

1. The list's version and scopes, the migration, the check on save, the views and the job. **It goes live only together with slice 2:** a hold
   without a page to end it would hide shops for good.
2. The staff's page and its two decisions, and the word pointed out on the claim and rename pages.
3. The owner's notices, web and Android.
4. The prohibited list in the Terms and the seller's acceptance: ST-117, waits for the lawyer. BUG-100 stays open until then.

## 10. For the reviews

- **Architect:** the views' cost on the search index and the home; the trigger beside the check in code; `UNCHECKED` as the default, which 18
  files of test and performance seeds must allow for; one list page over two modules, each with its own endpoints.
- **Security:** ways round the list (spaced letters, look-alike letters, the English word in Kannada script), and whether the notice tells too
  much.
- **Measure:** how many items a day are held once real catalogs exist. Past about one in fifty, the list is too wide.
