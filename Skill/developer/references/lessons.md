# Lessons: developer

Mistakes this role has made on this project, each as a rule and a check. Read the list before you start a task, and
go through it against your work before you hand over. Before you add or change an entry, read "Learning from
mistakes" in [Skill/README.md](../../README.md#learning-from-mistakes).

A fact about how the system or a tool behaves belongs in `Docs/guides/developer-notes.md`. This list is for what the
developer got wrong, and the check that would have caught it.

- **A rule that is counted from stored rows must survive every job that deletes rows.** Check: a test runs the rule
  together with each purge or clean-up job that touches its table, over the rule's whole period.
  *(BUG-014, 2026-12-11)*
- **Test a format check with input that looks right to a person.** Check: each pattern for a phone, a code or an id
  has tests with a line break, a space and a tab at either end, digits of another script and full-width characters;
  in .NET the pattern ends in `\z`, not `$`. *(BUG-015, 2026-12-11)*
- **A loop that polls or retries slows down and stays quiet while what it depends on is down.** Check: a test keeps
  the database or the service away for many rounds, and asserts the pace and the number of log entries, not only
  that the loop survives. *(BUG-016, 2026-12-11)*
- **A test starts the code the way production does.** Check: when the real host does two things with one object (it
  migrates, then serves with the same data source), a test or the stack's smoke test takes that same path.
  *(BUG-002, 2026-12-11)*
