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
- **A filter or join on the search path is costed per candidate row, at the baseline's size, before it is approved.**
  Check: for each subquery, lookup or function the design runs per candidate, the review names how many candidates
  a broad query has at 5 lakh documents and what one evaluation costs, and asks for the `--rates` run on the baseline
  data, not only smoke. *(ST-040 slice 2, 2026-12-13: an approved per-candidate probe doubled Postgres CPU at 5 lakh
  and failed the 500 ms target at 10 req/s; redesigned in design §11)*
- **Before flagging a missing `updated_at` or `version` change, read the table's triggers.** Check: the review
  greps the migrations for triggers on the table (the DB-00.14 touch trigger sets both) before calling an update
  incomplete. *(ST-050 slice 3a, 2026-12-13: a MAJOR finding asked for a version bump the claims trigger already
  made)*
- **The lessons above are checked on every table a finding names, not only the first.** Check: before a finding
  about a missing `updated_at` or `version`, the review names the table's trigger, or says it has none.
  *(ST-050 slice 3b, 2026-12-13: the same wrong finding, on provider.businesses, one commit after the lesson on
  claims)*
- **For a new entry point, trace its services to the host's registrations.** Check: for every class a new command,
  job or endpoint resolves, find where *that* host (API or worker `Program.cs`) registers each constructor
  dependency; a test container that registers them is not evidence. *(ST-091 review approved the `staff-factor`
  worker command; the worker had no `IDbConnectionFactory`, found in the ST-052 slice 2b review, 2026-12-15)*
- **Before asking for a test of a state, check the schema allows it.** Check: a finding that a query must handle a
  row shape (a scoped staff role, a null in a NOT NULL column) names the CHECK or constraint it read first.
  *(ST-052 slice 2b follow-up review, 2026-12-15: asked for a test of a branch-scoped MODERATOR, which `ck_scope`
  forbids)*
- **A story with a screen isn't ready to build until its look is agreed.** Check: the design review names the picture the
  owner approved, or the design tokens and pattern the screen reuses; correct behaviour alone doesn't pass.
  *(owner, 2026-12-24: the web pages worked, but looked like bare forms and links)*
- **Before saying a Next.js page is prerendered, read every layout above it.** Check: a finding about build-time rendering
  names the root layout's `dynamic` and the page's mark (`ƒ` or `○`) in the build's output. *(ST-098 review, 2026-12-25: the
  console's root layout is `force-dynamic`, so the setting said to be fixed at build was read per request)*
- **A finding about when a row is deleted traces who writes that row.** Check: before saying that a purge looks at the wrong
  date, list the statements that write the column it reads, and what else happens in their transaction. *(ST-071, 2026-12-26:
  a staff note's own date was said to be wrong for "90 days after closing"; notes are only written as their case closes)*
- **What a library does with its state is read or tried before it is a finding.** Check: a finding that rests on how a provider, a
  hook or a cache behaves names the library's line or a test that shows it; else it is a question. *(ST-119 s4b, 2026-12-29: "the
  cards disappear on every pull", while Riverpod keeps the earlier data through `invalidate`)*
- **A design review runs the commonest inputs through each limit it asks for.** Check: for "at most once", "the first that applies" and the
  like, the review names three everyday inputs and what each would get. *(BUG-009's design, 2026-12-29: the review asked for one change of
  words; "best electrical shop near me" needs two, seen only while building)*
- **A design that changes the order of an answer names how each client draws that answer.** Check: open the web's and the app's list code,
  and draw what a user sees for one example, headings included. *(ST-060 §23.18, 2026-12-31: the design moved offers below businesses; the
  web groups the cards by kind, and would have put them back on top)*
- **Open the code that a review note names before passing the note on.** Check: the note is repeated with the line that proves it, or with the
  words "not checked". *(2027-01-02: an automatic review said the complaint deadlines could be set to 0 days; the start-up check has refused
  that since 2026-12-16, and the owner was asked to approve a fix for nothing)*
