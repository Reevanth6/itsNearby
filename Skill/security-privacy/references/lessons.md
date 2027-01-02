# Lessons: security-privacy

Mistakes this role has made on this project, each as a rule and a check. Read the list before you start a task, and
go through it against your work before you hand over. Before you add or change an entry, read "Learning from
mistakes" in [Skill/README.md](../../README.md#learning-from-mistakes).

- **Try a limit with other spellings of the value it is keyed on.** Check: for each limit per phone, device or
  account, the review or a test sends the same value with a line break, spaces, digits of another script and a
  full-width plus, and each is refused or counted as the same value. *(BUG-015, 2026-12-11)*
- **Trace a removal tied to a session against the work still running when it ends.** Check: for each "removed at
  sign-out" control, the review names what is in flight then (requests, timers, queued writes) and the test that
  lets each finish after the removal. *(architect review of ST-036 slice 3a, 2026-12-12)*
- **Read a requirement table's mark by its column header.** Check: for each control a finding takes from a table in
  ReqSec (a ✓, a letter), the review names the column it is in and the requirement that defines that column; a
  control the requirements don't ask for goes to the owner as a choice. *(ST-050 design review, 2026-12-13)*
- **Revoking a credential ends what it verified.** Check: for every factor, key or device a design lets a user
  revoke or replace, the review asks what happens to the sessions, tokens or grants it verified, and wants a test
  that revokes it, sets up a new one and sees the old session refused. *(ST-091 design review, 2026-12-14: approved
  a reset for a lost device without saying that sessions verified by the old factor end; the architect found it in
  the code review of #100)*
- **Before calling an owner decision open, search the decision log for it.** Check: for each finding or "still
  open" item that asks the owner to accept a risk, grep `Docs/decision-log.md` for its finding id and say which
  decision settles it, or that none does. *(ST-052 design review, 2026-12-15: listed ST-090 S-4 as awaiting the
  owner, though DEC-039 had accepted it the day before)*
- **Follow every copy of personal data to its deletion, on each way the work can end.** Check: for each file, row or
  cache entry a step writes, the review names who deletes it when the step fails for good, when it is still running
  at the deletion, and when the deletion itself gives up. *(BUG-078, 2026-12-30: ST-050's review approved a scan
  that copies the photo first, and nobody owned that copy when the scan failed)*
- **Ask of each privacy rule what happens when the mark it looks for is missing.** Check: for each rule that knows a private thing by a tag, a
  type or a field, the review takes real records of that thing without the mark, or with it in another field, and says what stops them.
  *(ST-083, 2027-01-01: two looks at the design passed a rule that knew a women's hostel by its tag; on the map some are drawn as restaurants)*
