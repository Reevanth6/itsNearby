# Lessons: tester

Mistakes this role has made on this project, each as a rule and a check. Read the list before you start a task, and
go through it against your work before you hand over. Before you add or change an entry, read "Learning from
mistakes" in [Skill/README.md](../../README.md#learning-from-mistakes).

- **Compare a figure from your own script with the raw data before you use it.** Check: when a count is zero, or the
  same for every subject, open one log or response and count by hand. *(BUG-016 verification, where the first run
  counted 0 log lines for every worker, 2026-12-11)*

- **Before reporting that a check is missing, search the CI workflows and tool scripts for it.** Check: `grep -rn`
  the requirement ID and the behaviour's key word (a permission name, an endpoint) in `.github/workflows/`,
  `*/tool/` and `*/scripts/`, not only in the test folders. *(IN_TEST sweep: reported no check for background
  location in a release build, while ci.yml's mobile job runs `check_release_permissions.sh`, 2026-12-12)*

- **A journey is tested on the real system, by someone who stops halfway.** Check: before a release, run each journey with the
  real API, worker and storage, and at every step leave, come back by the front page, and ask what the page offers now.
  *(BUG-024, BUG-026 and BUG-027, 2026-12-24: every part had passed alone, against a scripted API)*
