# ST-094 Real sign-in codes on WhatsApp: design

Status: APPROVED WITH CHANGES (architect and security-privacy, one combined review, 2026-12-23; every change is taken,
§10). Requirements: 01 §1.2 (channel, limits, `OTP_UNAVAILABLE`), ADR-07 (daily cap per channel, alert at 80 %),
ARC-06.1 (deadline, retries of idempotent calls only, circuit breaker, `external_calls_total`), ARC-06.3, ARC-06.4;
DEC-005, DEC-061, DEC-071.

## 1. What was missing

1. Only `FakeOtpSender` exists, and Production refuses a fake for `Otp` and `Push`, so neither host starts there.
2. The API used SMS when a request named no channel, neither client names one, and their error text said SMS. DEC-061
   is WhatsApp only.
3. No daily cap: the limits are per phone, IP and device.
4. The provider call had a deadline and no circuit breaker.

## 2. Slices

- **Slice 1, no provider needed:** §3 to §7. On its own it does not let either host start in Production.
- **Slice 2, once the owner has chosen the provider:**
  - its adapter, configuration and secrets, and a send on staging; the Production start test;
  - its answers mapped to accepted, not accepted and failed. A `429` for one recipient is "not accepted", or a few
    numbers could open the circuit for everyone;
  - the answer for a number without WhatsApp. A `503` against a `202` tells a guest whether a number uses WhatsApp, and
    starts DEC-005's pause though the provider is healthy. Decide it, and record what is left of the risk;
  - the phone and code go in a POST body, and that HTTP client's own loggers are off (security S-6);
  - before a real code goes to a person: the owner's decision on processing outside India, the provider's data
    processing agreement, storage region and retention, and the lawyer's review of the notice (security S-1);
  - the worker passes the adapter check by the provider's name, without holding its API key: it never sends a code;
  - the English template whatever `locale` says (DEC-071);
  - a start-up refusal when the provider can't send on `Identity:Otp:Channel`.

## 3. Channel

- `Identity:Otp:Channel` (`WHATSAPP`), checked at start-up against `OtpChannels.All`.
- A request with no channel uses it; one naming another gets `400 validation_failed`. A resend of a challenge on a
  channel no longer used gets `422 ChallengeNotPending`, and the person asks for a new code.
- Copy: "We'll send a 6-digit code to your WhatsApp." and "Couldn't send the code. Try again shortly.", on the web, on
  Android, in the staff authenticator set-up, and the privacy notice's list of service providers (which goes to the
  lawyer with C5). The Kannada lines that said SMS are removed, so English shows until ST-096 hides Kannada.

## 4. Daily cap (ADR-07)

- `identity.otp_daily_sends (day, channel, sends, daily_cap)`, primary key `(day, channel)`, migration 0067: shared by
  every API replica (CS-46). `day` is the date in Asia/Kolkata, computed in SQL. One row a day and channel with no
  personal data, so nothing purges it.
- `Identity:Otp:SendsPerDay`, all phones together, 300 in `appsettings.json` for the pilot (DEC-074).
- One upsert, the last statement of the challenge's or the resend's transaction, adds one while `sends` is below the
  cap. No row back means the cap is reached: the transaction rolls back, so no challenge is kept and a code already
  sent still works. The answer is `503 dependency_unavailable` with `Retry-After: 900`, not midnight, as the cap may be
  raised.
- It counts attempts: a crash or a lost answer can count one too many, never one too few. A provider may bill a message
  whose answer timed out.
- **Lock order, everywhere:** the challenge row (a resend), then phone, IP and device (advisory), then the day's row.
  Verifying a code and recording a send lock only the challenge row. No provider call is inside a transaction.
- **Abuse.** Using up the cap stops everyone's sign-in, and every step-up (account deletion, data export, staff
  authenticator set-up), until midnight in India or a raise. People signed in stay signed in. What slows it:
  - the per-IP limit now counts an IPv6 address by its /64 (`IpPrefixes`, shared with `GuestKeys`); before, one machine
    could take a new address for every code. Sessions and the audit log keep the whole address's hash;
  - the per-phone and per-device limits, and the P1 alerts of §5.
  - **Still missing, and a condition of the pilot (security S-2):** a rate limit at the edge on
    `POST /v1/auth/otp/challenges` and its resend (ST-084). The CAPTCHA or attestation of 01 §1.2 is a condition of
    the public launch. Without them about five IPv4 addresses would use up even 2,000 codes in a day, and one machine with an IPv6
    /48 (65,536 networks of /64) in minutes.
- A share kept back for step-up isn't built for R0.
- **Accepted once, at the deploy:** IPv6 clients' per-IP counts start again from zero, as their key changes.
- **Revisit** when send p95 rises or the cap passes about 50,000 a day: every send waits its turn for the day's one row.
  Split the row, or count in Valkey (ADR-02).

## 5. Alerts

- `otp_daily_sends_used_ratio{channel}`, a worker gauge: today's `sends / daily_cap`, 0 without a row. The cap comes from
  the row, as the API counted against it: the worker has no copy that could drift. Rule `itsnearby-otp-daily-cap`, P1,
  above 0.8.
- `otp_sends_refused_total{reason="daily_cap",channel}`, an API counter that starts at 0. Rule
  `itsnearby-otp-cap-refusals`, P1, on any increase. It also covers a cap lowered below the day's count, which the
  ratio can't show. It is separate from `otp_sends_total`, whose accepted share is the gateway's health.
- `itsnearby-otp-vendor-errors` counts calls the open circuit refused as failures, or an outage under load would push
  its ratio down and silence it.

## 6. Circuit breaker

- `OtpDispatch`, a singleton, holds one `ExternalCall("otp")`: the deadline is `SendTimeoutSeconds`, **no retry** (a
  send isn't idempotent, and a second message costs money), and the circuit opens after `FailuresToOpenCircuit` (5)
  failures in a row for `CircuitOpenSeconds` (30), per process.
- Creating and resending ask it first, before any read or write. While it is open the answer is `503` with no
  `Retry-After`, and nothing is written: no challenge, no new code in place of one that works, nothing against the
  phone's limits, DEC-005's pause or the day's cap. It counts as a failed send and a rejected call.
- The question and the call can disagree for a moment as the open period ends; that costs at most one call.
- If the circuit opens between that question and the call, it is an ordinary `SEND_FAILED`, for the few requests under
  way.

## 7. Push off

`Adapters:Push:Provider = "Off"` registers `OffPushSender`, which sends nothing and accepts nothing, and is allowed in
Production. Nothing calls `IPushSender` in R0 (ST-302 does).

## 8. At the same moment

| Who else | What happens |
|---|---|
| Two replicas at the last code of the day | The upsert locks the day's row; one gets it, the other the refusal |
| Midnight in India between the count and the send | The send counts for the day it was counted in |
| An older replica during a deploy (staging) | It sends uncounted, and makes SMS challenges that a new one won't resend. The first production release already has the cap |
| The provider is slow | No transaction or row is held during its call |

## 9. Tests

`OtpDailyCapTests`, `OtpGatewayTests`, `OtpMetricsTests`, and the options, adapter and metrics unit tests.

## 10. The review's findings

| Finding | Taken in |
|---|---|
| D-1 HIGH: IPv6 gets round the per-IP limit, so one machine can use up the cap; edge limit; the owner accepts the trade | §4; ST-084's row; DEC-074 |
| D-2 MAJOR: CANCELLED for a circuit-refused send breaks resend, the pause and the cap | §6: asked first, nothing written |
| D-3 MAJOR: the worker can't know the cap; a lowered cap is silent | §4 `daily_cap`, §5 |
| D-4 MAJOR: rejected calls dilute the vendor alert | §5 |
| D-5 MAJOR: a decorator in the adapters can't have the timeout, and tests bypass it | §6: in `OtpDispatch` |
| D-6 MAJOR: two claims about Production weren't true | §2, §8 |
| D-7, D-8 MINOR: `422` for the old channel; the refusal's exact answer | §3, §4 |
| D-9 MINOR: copy left out | §3 |
| D-10 MINOR: the whole lock order | §4 |
| D-11 MINOR: slice 2's scope | §2 |
| D-12 NIT: no purge | §4 |
