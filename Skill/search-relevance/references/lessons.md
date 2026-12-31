# Lessons: search-relevance

Mistakes this role has made on this project, each as a rule and a check. Read the list before you start a task, and
go through it against your work before you hand over. Before you add or change an entry, read "Learning from
mistakes" in [Skill/README.md](../../README.md#learning-from-mistakes).

- **A grade answers the whole query: the thing, and the place it names.** Check: read each judged pair as a customer would
  ("a ladies PG in Koramangala" for "2 bhk flat in HSR Layout") and grade 3 only what they would take first. *(architect hook
  on ST-113, 9f82e9b5: a PG was graded a perfect answer to both home queries)*
- **A setting that decides what a search leaves out changes the corpus's answers too: run the corpus with it.** Check: a
  change of a freshness window, a filter or a radius has its relevance run in the same pull request, and
  `RelevanceSeedTests` ties the seed's stock to its window. *(ST-119's run, 2026-12-29: BUG-041 made stock fresh for 1 day,
  the seed's was 2 days old, and "led bulb" in stock had found nothing since)*
- **A rule about "shops" or "offers" is tried on every location type.** Check: its unit and database tests have a STOREFRONT, a
  SERVICE_AREA_ONLY and a HYBRID branch whose premises are out of reach. *(BUG-012's first relevance run, 2026-12-30: an electrician with no
  shop came first for "electrical shop", and "pipe angadi", right before, went wrong)*
- **Read the bug's own query in the run's answers before a document says it is fixed.** Check: for each query a bug or a hypothesis names,
  look up its top 3 in the history file; a better total doesn't show it. *(BUG-012, 2026-12-30: the score rose from 95.9 % to 97.8 % with the
  reported query still failing, and `bugs.md` already said FIXED)*
- **A spelling rule is tried on words that are right as typed, too.** Check: run it over the words of the seed's documents, and count those it
  changes for the worse. *(BUG-007, 2026-12-30: "emulsion" became "emission", so "asian paints emulsion urgent" stayed empty)*
- **A list of words to ignore is checked against the catalog's own words, by sound.** Check: name every category word that the list hides,
  and see that each names nothing. *(architect hook on BUG-009, 2026-12-30: a new filler could have hidden a real category word without a
  word)* Enforced by: `ShopSearchTests.The_words_of_categories_that_name_nothing_are_only_these`.
- **The seed's facts that feed the score are the ones the indexer writes.** Check: for each input of `RankingFeatures`, compare `seed.sql`
  with the document sources: confirmations, stock, the verified badge, ratings. *(ST-060 §23.18, 2026-12-31: the seed confirmed every
  business and verified no offer; a new order looked right on it and left a grocer above the plumber on production's facts)*
- **A changed corpus is read by its own parser before a run is started.** Check: `parseCorpus` of `perf/lib/relevance.mjs` over the new file with
  the seed's documents; it knows which tags, languages and document keys exist. *(BUG-085, 2026-12-31: two queries had a tag of their own
  invention, and both runs stopped at the first query, after the stack was built)*
- **A new name for a product category is tried with the words of its services, too.** Check: before the name goes in, search "<name> repair" and its
  like, and see that the service's category still comes; keep a judged query for it. *(BUG-094's first run, 2026-12-31: "lock" became a name of
  door hardware, the total rose from 97.6 % to 98.3 %, and "lock repair" had lost its locksmith)*
- **A rule that finds less is tried on the very words it gives up.** Check: search each example that its note names as lost, on the relevance
  seed before and after, and write what comes; a query that still passes but has lost its best answer counts too. *(verifying BUG-085,
  2026-12-31: its note said that names and aliases find a padlock and a toothbrush; "brush" found nothing, and eh-012 had lost its best: BUG-094)*
