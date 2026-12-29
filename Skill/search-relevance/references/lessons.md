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
