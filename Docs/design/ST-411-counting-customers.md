# ST-411 Counting customers for the results promise, without knowing who they are: design

Status: DRAFT for review (security-privacy, architect), 2027-01-01. A document only: no code is started.
Story: ST-411 in [monetization-stage-b.md](../delivery/stories/monetization-stage-b.md) §8. Sources: DEC-121, DEC-129 (Q8, Q9), ANA-01.1, ANA-01.2,
ENG-04, D022, ADR-12; `ST-041-contact-gating.md` §5; draft Terms 11; lawyer pack 2, L-31 (1A), L-58, L-61.

## 1. The answer in short

A paid plan month with fewer than 10 customers earns a free month or a voucher, and a customer counts once however often they tap. Today's record of
taps can't tell one customer from another, on purpose.

**So a tap on a business with a paid plan also leaves a mark.** The mark is made from the customer, the business and the plan month, with a secret.
The same customer gives the same mark in that month, so it is kept once. Marks are counted when the month closes. They are deleted 60 days later, and
only the number stays.

| What we can do | What nobody can do |
|---|---|
| Say how many different customers tapped in a plan month | Read a name, number or account from a mark |
| Take our own staff and the business's people out of the count | See from two marks that one person used two businesses, or came back in another month |
| Delete a person's link when they delete their account | Find out anything once the marks are deleted |

One honest limit: while a month's marks exist, **we** could check whether a known account left one, as §5 needs exactly that. So a mark is still
personal data until it is deleted, and the Privacy Notice must name it.

## 2. What there is today

- `POST /v1/events/contact-click` (API-21.6) takes each tap of a signed-in customer. It stores the time, the button, the branch, the business and a
  session number that changes, in `analytics.analytics_events`. There is no user id, and there won't be: "no user ids in analytics tables" (03 §3.9).
- The session number can't be used to count. One customer has several in a month, and it is chosen by the client.
- Raw events are dropped by whole months, 90 to about 120 days after the tap.
- The Billing module is empty, and no plan can be bought.

## 3. What is stored

Two tables in Billing's own schema, never in `analytics`. Names are final when `ReqSec/03` is changed.

```sql
billing.plan_contact_months (
  id uuid PRIMARY KEY, subscription_id uuid NOT NULL, business_id uuid NOT NULL,
  month_no smallint NOT NULL CHECK (month_no BETWEEN 1 AND 12),
  starts_at timestamptz NOT NULL, ends_at timestamptz NOT NULL CHECK (ends_at > starts_at),
  state text NOT NULL CHECK (state IN ('OPEN','SETTLED','PURGED','VOID')),
  salt bytea,                       -- 32 random bytes; NULL once PURGED or VOID
  key_version smallint NOT NULL,
  customer_count int,               -- set when SETTLED, kept for good
  settled_at timestamptz,
  UNIQUE (subscription_id, month_no))
  -- and no two months of one business overlap (exclusion constraint)

billing.plan_contact_marks (
  month_id uuid NOT NULL REFERENCES billing.plan_contact_months(id),
  mark bytea NOT NULL,
  PRIMARY KEY (month_id, mark))
```

**The mark** is `HMAC-SHA256(key, salt ‖ month id ‖ user id)`, all 32 bytes.

- **The key** is a secret of its own, `Security:CustomerCountKey`, checked at startup like the others (`SecretRules`), not the sign-in pepper. It is
  never in the database, so a stolen copy of the database can't be turned into people.
- **The salt** belongs to one plan month and is deleted with its marks. After that, not even we can make the same mark again.

**Left out of the marks table on purpose:** the time, the button, the branch, the session number and the tap's id. Each of them would let someone with
access to the database match a mark to a row of `analytics_events`, and from there to other shops.

**Only paid months have rows.** They are written in the purchase's transaction, all at once, with the dates of story rule 403 (counted from the first
day; month 12 ends with the plan). Free listings, trials, the opening offer and added months count nobody, so nothing is stored for them.

## 4. What happens on a tap

1. The tap is checked and recorded as today. Nothing in that changes.
2. Only when it was stored, and was `CALL` or `DIRECTIONS`, Analytics calls `IPlanContactCounter.CountAsync(businessId, userId, at)`, a contract in
   `Billing.Contracts`. `at` is the server's time of the tap.
3. Billing looks for the business's `OPEN` month that holds that time: one indexed read. For almost every business there is none, and it stops here.
4. It stops, too, when the person is in the business's team (any role) or has a staff role of ours.
5. It inserts the mark with `ON CONFLICT DO NOTHING`.

- **All branches count together** (DEC-129 Q9): the month belongs to the business, not to a branch.
- **WhatsApp taps never count** (DEC-121).
- **The insert is a second transaction of its own.** In one transaction, both rows would carry the same transaction number, which is a link between them.
- **If counting fails, the tap still succeeds.** The failure is logged without the person, and counted in a metric with an alert. A lost mark can only
  lower the count, which favours the business (Terms 11.8). The user id is never put in a queue to try again.
- **Search isn't touched.** This runs only on the tap's own request, and clients don't wait for that answer.

## 5. What happens when a month ends

`SettleAsync(monthId)` is called by a worker job every hour, and by the order summary when the owner buys before the job has run (411-AC9). In one
transaction it:

1. locks the month's row `FOR UPDATE`, and stops if it isn't `OPEN` or hasn't ended;
2. makes the marks of the business's present team, and deletes those it finds (someone may have joined the team after tapping). Identity's contract needs
   a new read for this: who is in a business's team;
3. counts the marks, writes `customer_count`, and sets `SETTLED`;
4. gives the added month or voucher, when the rules of ST-411 say so, and writes the message to the business.

**A tap in the last second.** The insert reads the month with `FOR KEY SHARE` and only while it is `OPEN`. So it is either in the count, or comes after
it and is left out. It never changes a count that was given.

**A question about a count** (411-AC21 to 23), within 60 days of the month being settled:

- staff see the number of taps, and the number of customers as the business sees it. There is no screen, file or API that lists marks;
- a platform admin can name accounts found to be false or part of the business. The system makes their marks for that month, removes those it finds, and
  counts again. It needs a reason and a fresh sign-in check, and is audited;
- a lower count gives what is due. A higher count takes nothing back.

That recount is the one way to learn something about a person: try an account, and see if the number moves. So its answer is only "10 or more" or "fewer
than 10", the record doesn't say whether a mark was found, and a month can have 5 recounts at most. The new number shows with the next daily figure.

## 6. What the business sees

| | |
|---|---|
| While the month runs, under 10 | "Fewer than 10 so far" |
| From 10 | The number, **as of the end of yesterday** |
| After it closes | "Fewer than 10", with what was earned; or the number |

**Why once a day.** If the number went up as the phone rang, the owner would know that this caller is a signed-in customer, and how often others are not.
ANA-02.1 already says that figures are daily. This is a small change to the story, so it is for the owner (§11).

The hidden figure under 10 follows ANA-01.2 and DEC-129 Q8. The business still learns that the month was quiet, which is what the promise is for.

**The alert on each tap** is its own story, and could undo this. It must say only that somebody tapped Call or Directions, never who, never whether it
was a new or a returning customer, and never a running number of customers.

## 7. How long it is kept, and every way it ends

| What ends it | What happens to the marks |
|---|---|
| The month was settled 60 days ago | Marks and salt deleted, `PURGED`. The number stays. At the longest, a mark lives about 94 days: 31 + 3 + 60 |
| The plan is refunded in full | At once: marks and salt deleted, `VOID` |
| The plan ends early | The running month is settled at that moment, and later months are `VOID` |
| The business is closed or deleted | As above, and the 60 days run |
| A customer deletes their account | Their mark in each live month is replaced by random bytes. The count stays, the link is gone |
| The purge job fails | It tries again each day. An alert is raised when a month is more than 2 days late |

- **Account deletion** uses the event the other modules use (`AccountDeletionRequested`): Billing makes that person's mark for each month that has
  started and isn't purged, and replaces what matches. A repeat finds nothing and does no harm. A tap on its way in that very second can leave one mark;
  it goes with the month.
- **The downloaded file about a person** (ST-115) doesn't list marks: they can't be read back to a shop or a time. `PersonalDataCoverageTests` gets the
  row with that reason **[lawyer]**.
- **Backups** hold marks and salts until they expire, but not the key.
- **Questions after 60 days:** the number and the day it was settled are still there; a recount isn't possible, and the Terms must say so.

## 8. If the key is changed or leaks

- **Planned change:** new months take the new key, by `key_version`. The old one is kept until its last month is purged, at most 12 months and 63 days
  for a 12-month plan, as its months are made at purchase. To shorten that, a month that hasn't started is moved to the new key in the same change.
- **A leak:** the same, and running months change key at once. A customer who taps before and after is then two marks. So such a month counts the larger
  of its two parts, never the sum: it can only be too low, which favours the business. The key's version is then needed on each mark, and the change adds
  that column.
- The steps go into a runbook with the first release.

## 9. What could go wrong

| # | Risk | What stands against it | What is left |
|---|---|---|---|
| 1 | A stolen database is used to find who contacted a clinic or a PG | The key isn't in it; marks have no time and no session | Nothing, unless the key is stolen too |
| 2 | Someone inside with both the database and the key tries every account | Few people have both (ST-084); marks die after about 3 months | Real, and the reason why a mark is personal data |
| 3 | Marks are matched to taps by the order in which they were stored | No time, separate transactions | Someone with full database access on a quiet day could still guess. Same people as 2 |
| 4 | The owner works out who tapped | Under 10 hidden, daily figure, no list | A customer who calls shows their own number, as on any phone |
| 5 | A rival makes 10 accounts tap, so that the month isn't quiet | Each needs its own phone number and code; staff can remove false accounts | Costly for a small gain |
| 6 | The business's friends don't tap, to earn a voucher | Terms 11.7(b) | Can't be seen in the count. Three vouchers are the most it can gain |
| 7 | We are suspected of counting too high | The same rules for all, own people removed, a recount, taps shown beside | A business can't check the count itself; it can ask the Grievance Officer |
| 8 | Logs tie a person to a business | The counter logs neither; a test reads the log lines | Nothing |
| 9 | The marks get a second use, such as advertising | In Billing's schema, one contract with one method that only adds; a new use needs a decision and a new notice | Discipline |

## 10. Other ways we looked at

| Way | Why not |
|---|---|
| Keep the user id with each tap | Simple, but it is a list of who contacted whom. It breaks ANA-01.1 and the promise in the Privacy Notice |
| Count the session numbers | Wrong in both directions: several for a person, and the client picks them |
| A mark without the month in it | Would show who comes back, month after month |
| An estimate (HyperLogLog) | Not exact at 9 and 10, which is where money depends on it |
| Count on the customer's phone | Lost with a new phone or a cleared browser, and easy to fake |
| Stop storing at the 10th customer and delete the marks | The most private: never more than 10 marks. But the business could see only "10 or more", and a recount that removes false accounts would be impossible. The security review should say whether this is worth it |

**Charging once in 7 days (stage C)** needs to know a returning customer too. It must not reuse these marks: another purpose, its own key and its own
design.

## 11. Before it is built, and before it is switched on

**For the owner**

1. The number from 10 on is updated **once a day**, not at once (§6). Recommended: yes.
2. The business can question a count for **60 days** after the month is settled; afterwards only the number is left (§7). Recommended: yes.

**For security-privacy:** the recount rules (§5), stopping at 10 (§10), and DEC-129 Q8.

**For the architect:** the synchronous call from Analytics to Billing (§4), the two transactions, and the key change (§8).

**For the lawyer (with L-31 1A, L-58 and L-61)**

- On which ground may we keep the mark: the customer's consent, or another one? May a customer say no and still see the phone number?
- Are 60 days right, and is "the number is left, the marks are gone" enough if a business disputes a voucher later?
- May the file a person downloads leave the marks out, with the reason given?

**Papers to change before the switch is turned on, not now**

- **Privacy Notice, the row on taps.** It says "kept with a random number that changes, not with your account". Proposed addition: "For a business with a
  paid plan we also keep a coded mark, so that you are counted once a month. It can't be read back to you by the business, and it is deleted about 3
  months later at the latest."
- **Draft Terms 11.3 and 11.4:** all branches together (DEC-129 Q9); the count shown daily, and hidden under 10; 60 days to question it.
- **`ReqSec/03`:** the two tables; the rule "no user ids in analytics tables" stays as it is. **`ReqSec/01`:** ANA-01 gets a line on the mark.
- **Settings of both hosts:** `Security:CustomerCountKey`, for the API and the worker.

## 12. How it is tested

- **Counting:** 9 and 10 customers; one customer 12 times; the same customer in two branches, in two months, in two businesses (the marks differ);
  WhatsApp; the owner, a manager, our staff; a guest (refused before it gets here).
- **Time:** the last second and the first second of a month; a plan of 31 January; month 12 of a 365-day plan.
- **At the same moment:** 20 taps by one customer leave one mark; a tap against settling; the job against the order summary; two workers.
- **Ending:** each row of §7, with a search of the database for the mark and the salt afterwards; account deletion run twice.
- **Privacy:** no column of the marks table besides the two; no user id in any row of `billing` that this writes, nor in the log or the outbox; figures
  under 10 in no answer of the business's API.
- **Failure:** Billing's read or insert fails, and the tap still answers 202 and is stored.
- **Speed:** the tap's answer with and without a paid plan. A search makes no new query.

## 13. Order of building, when ST-411 starts

1. The two tables, the key, the contract and the count on a tap, behind the Growth plan's switch.
2. Settling, the purge, account deletion, and the alerts.
3. What the business sees, and the staff recount.

Needs first: ST-403 (a plan with its paid months), the reviews of this page, and the lawyer's answer on the ground for keeping the mark.
