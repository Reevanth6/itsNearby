# Lessons: ux-localization

Mistakes this role has made on this project, each as a rule and a check. Read the list before you start a task, and
go through it against your work before you hand over. Before you add or change an entry, read "Learning from
mistakes" in [Skill/README.md](../../README.md#learning-from-mistakes).

- **A control is called missing only after the screen was seen with every fold open.** Check: look at its picture, press each
  closed fold, and search the component for the word. *(review of 2026-12-27: the web's live status was noted as having no
  choice of length, from the page's outline; the picture showed a closed "For how long" with three lengths behind it)*
- **What differs from the other client is checked against the requirement before it is called a defect.** Check: read the
  requirement's line and each client's design. *(the same review: a guest's "Directions", live status while closed and the
  widened-search note were noted as wrong and are as written; they went into the review as advice, not as bugs)*
- **An example in a sentence is as true as a rule.** Check: for each "such as", look each example up in the data it comes from, by the word a
  person would search, and read what else has that word. *(BUG-081, 2026-12-30: "clinics can't join yet", while eye clinics and vets could)*
- **A sentence for owners is true of every kind of business, or each kind has its own.** Check: read it as a shop, a plumber who visits homes, a
  scooter rental and a PG that hides its address. Where "shop", "product", "stock", "SKU", "come" or "counter" is wrong for one of them, give that
  kind its own ending in `web/src/lib/copy-owner-kinds.ts` (DEC-112). *(BUG-054, 2026-12-27: the pages were written for a shop, and each kind that
  opened later got its own words only in its own form)*
- **Words written ahead of a change are read on the page as it will be then.** Check: for each "this", "these" and "here" in such copy, list
  what the page shows after the change, and have the words say what they leave out. *(architect hook on DEC-114's wording, 2026-12-31: "Are these
  results paid for? No." passed the copy review, though "these results" would take in a marked advertisement on the same page)*
