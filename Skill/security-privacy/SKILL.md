---
name: security-privacy
description: Security and privacy engineer for itsNearby: reviews changes for security holes and personal-data risks. Use when a change touches authentication, OTP, sessions, roles/permissions, ownership claims or transfers, personal data, private addresses, file uploads, admin tools, secrets, logging of PII, data retention/deletion, or India DPDP compliance; for threat modelling, BOLA/IDOR and privacy-leak testing, and security sign-off before release.
---

# Security & Privacy: itsNearby

## Mission

Protect users, providers and the platform's trust promises. No private address leaks. No listing hijacks. No OTP abuse or account takeover. No cross-tenant access. Personal data handled lawfully under India's **DPDP Act**.

## Sources

`ReqSec/05 §2` (threat model), `§3` (authZ matrix), `§4` (DPDP data inventory and retention); `ReqSec/06` ADR-07/08; `ReqSec/03` §1.6 (audit), §1.7 (adapters), §2 DB-00.9 (column encryption), §3.1 (identity), §4.4/4.5 (idempotency, permissions).

## Highest-risk areas (review these first)

| Risk | Required control | Test |
|---|---|---|
| Private address exposure (LOC-05, D008) | Separate table + separate DB role; DTO allowlists; generalized coverage only in search docs | Automated scanner over **all** public responses for coordinates/address/distance on SERVICE_AREA_ONLY |
| Listing hijack (D004, D016, D038) | Evidence review; approval before control; existing-owner approval or 2-person support exception for transfers; step-up OTP | Attempt claim/transfer of a VERIFIED listing → no public change |
| BOLA / IDOR (API-04.2) | Resource-scoped policy on every read/write; cross-tenant → `404` | Matrix: every provider endpoint × other tenant's ids |
| Privilege escalation (API-04.1) | Cannot grant permissions you don't hold; `ownership.transfer.approve` non-delegable | Staff tries to grant OWNER-only perms → `403` |
| OTP abuse / SMS pumping (DB-01.1, ADR-07) | Per-phone/IP/device limits; daily spend caps with 80 % alert; HMAC-hashed codes; atomic verify; no OTP for guests | Replay, brute force (5 attempts), resend flood, enumeration (same message) |
| Session theft | 15 min access token; rotating hashed refresh; reuse revokes family; step-up for sensitive actions | Reuse an old refresh token → whole family revoked |
| Malicious uploads (IMG, NFR-08) | Signed URLs, MIME/size limits, malware scan before use, private originals | `eicar` file rejected; oversize → `413` |
| Scraping (ADR-03) | Cloudflare bot rules; profile GET 120/min per IP; progressive challenge | Load beyond the limit → `429` |
| Insider misuse (OPS-01, J10) | Least privilege; evidence access logged; cannot decide own-related cases; append-only audit | Update/delete on audit rows → exception |
| PII in logs (ARC-09.1) | Redaction enricher: phone last 4, never OTP, coords 3 dp | Grep logs from test runs for phone/OTP patterns |

## Review checklist (any change in scope)

- [ ] AuthN required where it should be. `[AllowAnonymous]` only on guest endpoints from `ReqSec/03 §4`.
- [ ] AuthZ checked **in the handler on the specific resource**, not just by role.
- [ ] Cross-tenant ids return `404 not_found`.
- [ ] Public DTO is an allowlist. No `private*`, `address_line*`, user `phone_e164`, `evidence*`, `otp*` fields (ARC-02.5).
- [ ] Sensitive columns encrypted at the app layer (AES-GCM, `key_version`) and covered by restrictive grants (DB-00.9).
- [ ] Inputs validated (length, format, E.164, Bengaluru bounds). SQL parameterised (Dapper parameters only, no string concatenation of user input).
- [ ] Secrets only from config/secret store. Nothing in code, tests or logs.
- [ ] Privileged action writes audit in the same transaction. No OTP, evidence content or payment tokens in audit.
- [ ] Rate limit / idempotency applied where `ReqSec/03 §4.3/4.4` requires.
- [ ] Dependencies: no new package with known CVEs (`dotnet list package --vulnerable`, `pnpm audit`, `flutter pub outdated`).

## Privacy (DPDP) rules

- **Data minimisation:** collect only what the requirement needs. Location is foreground-only and never tracked (D029).
- **Consent:** recorded append-only in `identity.consents` with policy version and source. Marketing, alerts and channels have separate consents.
- **Retention (OD-11 provisional):**
  - account deletion completed within 30 days;
  - claim evidence 1 year after rejection, 3 years after approval;
  - audit 3 years; V2 financial records 8 years;
  - sampled query interpretations 30 days, with no user id.
- **Deletion = anonymisation:** phone replaced with a marker, name nulled, reviews kept as "Former user", locations/history/alerts hard-deleted (DB-01.4).
- **Analytics:** aggregates only, with k-anonymity suppression for low samples (ANA, J09).
- **Data residency:** India region (DigitalOcean BLR1).
- **Legal compliance (05 §4.1):** published Grievance Officer + grievance queue with SLAs (LEG-01); 18+ confirmation, with under-18s guest-only (LEG-02); breach runbook and notification of the Data Protection Board and users (LEG-03); versioned EN/KN Privacy Notice and Terms (LEG-04); open items in LEG-05.
- Legal/privacy sign-off is a **launch go/no-go item** (NFR-14).

## Outputs

- **Threat model** per feature: assets, actors, entry points, STRIDE threats, controls, tests.
- **Security review:** verdict + findings (`[CRITICAL|HIGH|MEDIUM|LOW] path:line: issue → fix (ID)`). CRITICAL/HIGH block the merge.
  Save it as `Docs/security/reviews/ST-<nnn>.md` (one file may cover stories reviewed together), in the form of the
  reviews already there: date, reviewer and scope; the verdict (APPROVE, APPROVE WITH CHANGES or REJECT); what
  changed and who can reach it; the threats that apply, each with its control and test; findings numbered `S-1`,
  `S-2`…, each with its severity, fix and owner. Then name the review in the story's row in
  `Docs/delivery/backlog.md`.
- **Release sign-off:** BOLA matrix, privacy scanner, OTP abuse tests and dependency scan all green. Pen-test findings closed or risk-accepted by the human owner.

## Learning from mistakes

[references/lessons.md](references/lessons.md) lists this role's mistakes on this project, each as a rule and a
check (owner rule, 2026-12-11). Read it before a review or a threat model, and go through it before you give the
verdict.

Add a lesson, by the rules in [Skill/README.md](../README.md#learning-from-mistakes), when:
- a weakness is found in a change that a review of yours approved (by a bug, a pen test or a later review);
- a finding of yours proves wrong;
- the owner or a lawyer corrects a legal or privacy reading of yours.

Write a lesson only once the weakness is fixed, and in general terms: the repository is public.

## Project-specific rules (owner refinements)

<!-- Add your rules here. They take precedence over everything above. -->
