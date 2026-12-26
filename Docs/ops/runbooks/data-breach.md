# Personal-data breach runbook (LEG-03)

> **Draft: legal review pending.** The notification timelines, the content the Board expects and both notice
> templates must be approved by legal before launch (launch-readiness C1, `ReqSec/05 §11`). Until then, follow the
> steps and call legal at step 1.

A **personal-data breach** is any unauthorised processing, access, disclosure, change, loss or destruction of
personal data that itsNearby holds, whether by attack, mistake or a bug. A suspected breach is handled as one until
the assessment says otherwise.

## Who does what

| Role | Who (R0) | Does |
|---|---|---|
| Incident lead | On-call engineer who acknowledges the alert, until the owner takes over | Opens the incident note, runs the steps, keeps the timeline |
| Owner (data fiduciary's decision maker) | Product owner | Decides on notification, signs off the notices |
| Legal | Counsel named in launch-readiness C1 | Confirms whether it is a notifiable breach, the deadlines and the wording |
| Grievance Officer | As published on `/legal/grievance-officer` | Answers affected users' questions; their tickets are tagged to the incident |
| Security reviewer | security-privacy role | Scope of the access, containment, the fix and the review |

Names and phone numbers go in the private on-call sheet, not in this repository.

## 1. Detect (minute 0)

Inputs:
- **Privacy canary** alert (P1, `ReqSec/05 §5.3`): a seeded private address string, or a point within 200 m of the
  seeded branch's private location, seen in a public response or a log (how it works and what to check first:
  [alerts.md](alerts.md#privacy-canary-hit)). Rotate the marker once contained.
- Anomaly alerts: spikes in contact reveals (`GRIEVANCE_CONTACT_REVEALED`), evidence views, 403/404 on admin routes,
  failed staff sign-ins, unusual export or query volume.
- A report from a user (a PRIVACY grievance), a staff member, a researcher or a vendor (DigitalOcean, Cloudflare,
  the WhatsApp messaging provider and Meta).

Then:
1. Open an incident note `Docs/ops/incidents/<date>-<slug>.md` (private copy if it names people), with the time
   detected, who reported it and the first facts. Every later step adds a timestamped line.
2. Call the owner and legal. **The clock for notifying the Board may run from the moment itsNearby becomes aware**,
   so record that moment.

## 2. Contain (first hours)

Stop further access before investigating in depth. As fits the cause:
- **Flags off** for the affected feature; roll back to the previous image if a release caused it (NFR-10, ≤ 15 min).
- **Revoke access:** the staff member's roles and sessions; every session of an affected account (refresh-token
  families); API keys and database passwords that may be exposed (rotate them in the DigitalOcean secret store).
- **Privacy canary secrets** (`PrivacyCanary:Marker` and `RequestKey`): rotate both after any canary hit and after a
  tabletop that used them, and re-seed the branch's private address line with the new marker (alerts runbook, "The
  privacy canary"); whoever saw the leak now knows the old marker (security review of ST-082, S-8, S-26).
- **Field-encryption keys** (`FieldEncryption`, `key_version` on each encrypted column): if a key may be exposed, add
  a new key to **both the API and the worker**, deploy, then make it `CurrentKeyVersion` and deploy again: the worker
  seals a person's data file and the API opens it (ST-115), so neither may use a key that the other lacks. New writes
  use it at once. Rows written under the old key stay
  readable only while that key is configured: there is no re-encryption job yet, so plan one before removing the old
  key (follow-up for the review).
- **Cloudflare:** block the abusing IPs or bots; tighten the rate limits on the affected routes.
- **Hold the evidence:** suspend the deletion of application logs (30 d hot, 90 d archive) and of audit events for
  the period, and snapshot the database before any repair. The retention jobs (including grievance retention) are
  paused for affected rows until the review closes.

## 3. Assess (within 24 hours)

Write down, in the incident note:
- **What data:** which of the categories below, which columns, encrypted or not, and whether the key was exposed
  too.
- **Whose:** the number of people and how to find them (user ids, ticket numbers, phone numbers).
- **How:** the cause, the window (first and last unauthorised access) and whether it is still open.
- **Likely harm:** identity theft, fraud, a home address exposed, harassment, loss of confidentiality.

| Data (05 §4) | Where | Protection | Harm if exposed |
|---|---|---|---|
| Phone numbers | `identity.users` | Encrypted, masked in logs | Contact, spam, account takeover attempts |
| Sessions, refresh tokens | `identity` schema | Hashed | Account takeover until revoked |
| Provider private addresses | `provider.branch_private_addresses` | Column-encrypted, separate grants | A home address exposed (D008): high |
| Claim and ownership evidence | Private bucket; `provider.claim_evidence`, views in `provider.evidence_views` | Encrypted, access audited | Identity documents: high |
| Grievances: description, contact email and phone, outcome note | `support.grievances`, reveals in `support.grievance_contact_reveals` | Column-encrypted; contacts masked to staff; reveals audited | Complaint text, contact details |
| Reports of wrong information | `trust.reports`, `trust.report_cases`, `trust.report_case_events`, `trust.report_attempts` | No account; the device's and address's keys are HMACs, another in each case; words and notes column-encrypted | What people said of a shop, a possible fraud too; who said it only with the key and a device's id |
| Saved locations, reviews | Not built yet (ST-070, ST-072): add their rows when they ship | | Where a user lives |
| Audit events | `admin.audit_events` | Append-only | Staff actions, reasons given |
| Application logs | Grafana | Redacted (phone last 4, no OTP, coordinates 3 dp) | Low unless redaction failed |

Legal decides with the owner whether the breach must be notified. **When in doubt, notify.**

## 4. Notify

Under the DPDP Act 2023 and the DPDP Rules, itsNearby, as data fiduciary, must notify the **Data Protection Board of
India** and **each affected user**. The working timelines below are the reading to confirm with legal:

| Who | When | What |
|---|---|---|
| Data Protection Board | Without delay, as soon as the breach is known | First intimation: what happened, when, the likely scale and impact |
| Data Protection Board | Within **72 hours** of becoming aware (or longer if the Board allows) | Full report: facts, cause, the people and data affected, containment, harm, measures taken, the user notices sent |
| Each affected user | Without delay | The notice below, in the channel they gave (SMS to a verified phone, email), and in their language once Kannada is back |

The notices go out through the notification adapters once ST-070 ships; until then, through the providers' consoles
by hand, logged in the incident note. Record each send: who, when, channel, template version.

### User notice (English; Kannada to follow, both for legal approval)

> **Subject: About your data at itsNearby**
>
> On {date} we found that {plain description: e.g. "someone without permission could see the phone numbers of some
> people who had raised a complaint"}. It happened between {start} and {end}.
>
> Your data involved: {categories, e.g. "your phone number and the text of your complaint"}. {Not involved: e.g. "No
> passwords or payment details are stored by itsNearby."}
>
> What we have done: {containment, e.g. "we closed the gap the same day, ended all sessions and changed the keys"}.
>
> What you can do: {steps, e.g. "be careful with calls or messages claiming to be from itsNearby; we never ask for a
> code by phone"}.
>
> Questions: our Grievance Officer, {name}, {email}, or raise a grievance at {web}/en/grievance. Ticket reference:
> {incident ref}.

### Board report outline

1. Data fiduciary: itsNearby, contact person, Grievance Officer.
2. Description: nature, cause, the window, how it was found and when itsNearby became aware.
3. Scale: the number of people and records, the data categories, whether encrypted and the keys exposed.
4. Likely consequences for the people affected.
5. Containment and remedial measures, with times.
6. Notices to users: when, how, the template.
7. Measures to prevent a repeat, and the contact for follow-up.

## 5. Review (within 5 business days of closing)

A blameless post-mortem in the incident note (devops incident rules): timeline, root cause, what detection missed,
what made it worse or better, and action items with owners. Each mistake found becomes a lesson in the role's
`Skill/<role>/references/lessons.md`. Then release the log and retention holds.

## Quarterly tabletop exercise

Once a quarter the owner, the on-call engineer, legal and the security reviewer walk through one scenario from
detection to the Board report, against the clock, without touching production. Rotate the scenarios:
1. A privacy-canary alert: a branch's private address appears in a search response.
2. A moderator's account is used to reveal many grievance contacts.
3. A database backup copy is found in a public bucket.
4. A field-encryption key is committed to a public repository.

Record the date, the people, the times reached and the gaps in `Docs/ops/tabletop-exercises.md`; the first is a
launch go/no-go item (`ReqSec/05 §11`).
