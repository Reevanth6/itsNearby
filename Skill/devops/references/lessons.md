# Lessons: devops

Mistakes this role has made on this project, each as a rule and a check. Read the list before you start a task, and
go through it against your work before you hand over. Before you add or change an entry, read "Learning from
mistakes" in [Skill/README.md](../../README.md#learning-from-mistakes).

- **A CI job doesn't download again from a public registry what an earlier run already had.** Check: each job that
  resolves dependencies restores a cache keyed on the files that decide them, and the log of a second run shows the
  cache restored. *(Maven Central answered 429 in CI runs 48550834373 and 48551572956, fixed in PR #46, 2026-12-11)*
