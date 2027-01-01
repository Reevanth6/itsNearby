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
  *(BUG-024, BUG-026 and BUG-027, 2026-12-24: every part had passed alone, against a scripted API; BUG-047, 2026-12-27: the
  Android shop's page had only read our own test answers, and opened no real shop; BUG-053, BUG-059, BUG-068 and BUG-069,
  2026-12-28: small faults first seen when the real screens were looked at)* Enforced by: `RecordedBranchAnswerTests` for a
  shop's answer, and the Android walkthrough (`Docs/testing/workflows/tools/README.md`) on the real API.

- **Each effect named in a bug is tried again, on the client it was seen on.** Check: before a bug is marked fixed, repeat every
  step under "Actual", and give each effect its own cause and test. *(BUG-047, 2026-12-28: its third effect was put down to
  the first cause by reading; on the emulator the fixed app still didn't open the dialler)*

- **A setting's name isn't what the code does with it.** Check: before writing what a limit hides or refuses, read the statement that
  uses it. *(the review of ST-032 and ST-033, published on 2026-12-27: `ReportMinimumCount` was said to hide rare searches from
  staff, while it hides only their area)*
- **A check that fails is first the check's own suspect.** Check: before calling a failure a bug, look at the page or the row
  itself. *(sign-off of 2026-12-27: of 13 failed checks 6 were mine: "7c" matched random ids, "50 km" belonged to the line below,
  an address didn't exist)*
- **A decision that changes a value names the story that builds it.** Check: at each sync, for every decision since the last one, find
  its value in the code. *(DEC-072, 2026-12-23: three of its eight values were in no story, and nobody noticed for four days)*
- **A picture is compared with its name before it is kept.** Check: open every picture a script took; wait for what the step
  should show, never for time, and open the fold the step is about. *(the workflow pages, 2026-12-27: three of 285 pictures
  showed another state: a page still loading, the week's hours still folded, a claim page in place of its appeal form; again on
  2027-01-01, ST-097: two steps opened the card beside the one meant. In the app's walkthrough, a tap that reaches nothing now stops
  the run)*
- **A check that passes says what it saw.** Check: before a check that something is gone or refused, the script proves that it was there,
  or prints the words it read. *(sign-off of 2026-12-28: "the area is gone after the sign-out" passed though no area had been chosen,
  and "refused, in words" passed without the words)*
- **A review's "before launch" is a story or a bug the same day.** Check: at each sync, grep the reviews and developer notes for "before
  launch" and "still to build", and name the story or bug of each. *(BUG-065, 2026-12-28: a clean-up that security asked for on
  2026-12-17 stood in the developer notes only)*
- **A script that waits for a line reads this run's log only.** Check: delete the log, or read its start time, before the wait begins.
  *(walkthrough of ST-120, 2026-12-29: the Android journeys started 10 minutes early on the line of an earlier run, and the report
  they sent stopped journey 09)*
- **A fixed fault is tried on every field of the same form, not only the reported one.** Check: before closing, list the form's fields and
  its next steps, and do the bug's steps on each. *(BUG-082, 2026-12-30: BUG-068 was closed with the number and the Terms put right,
  while the code box of the same sign-in kept its error)*
- **"The fault didn't come" counts only when the same steps bring it without the fix.** Check: for a fault that comes now and then, run the same
  script on a build without the fix, and report both numbers; if that build shows none either, the way of trying is wrong.
  *(verifying BUG-071, 2027-01-01: 360 loads with the fix were clean, and so were 360 without it. Done as the developer had, it was none
  and 107 of 240)*
