# Lessons: architect

Mistakes this role has made on this project, each as a rule and a check. Read the list before you start a task, and
go through it against your work before you hand over. Before you add or change an entry, read "Learning from
mistakes" in [Skill/README.md](../../README.md#learning-from-mistakes).

- **For a rule that is computed from stored rows, find what deletes those rows.** Check: the review names each
  purge, retention or clean-up job that touches the table, and says whether the rule still holds after it has run.
  *(BUG-014, 2026-12-11)*
- **Read a validation pattern for what it lets through.** Check: the review tries the value with a line break or a
  space at either end and with digits of another script (in .NET, `$` also matches before a final line break), and
  asks whether a limit keyed on the value can be passed with another spelling of it. *(BUG-015, 2026-12-11)*
- **For a loop that polls or retries, ask what it does while what it depends on is down.** Check: the review states
  the loop's pace and what it logs through a long outage, and names the test that shows both.
  *(BUG-016, 2026-12-11)*
