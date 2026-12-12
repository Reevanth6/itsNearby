# Lessons: search-relevance

Mistakes this role has made on this project, each as a rule and a check. Read the list before you start a task, and
go through it against your work before you hand over. Before you add or change an entry, read "Learning from
mistakes" in [Skill/README.md](../../README.md#learning-from-mistakes).

- **A query in one language is tested with that language's word forms, not just its dictionary words.** Check: for
  each Kannada case in a change or in the corpus, add a plural ("…ಗಳು") and a case form ("…ಿನ", "…ನ್ನು") of the
  same word, and assert that each one finds the same entry. *(BUG-010, 2026-12-13)*
- **A Kannada text rule allows the zero-width (non-)joiner.** Check: a pattern or a character class over Kannada
  text accepts U+200C and U+200D (keyboards put them inside words), and a test types a word with one. *(BUG-010
  architect review, 2026-12-13)*
