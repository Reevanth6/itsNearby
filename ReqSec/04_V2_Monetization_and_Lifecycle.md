# 04 — V2 Monetization, Wallet, Billing and Business Lifecycle (D031–D038)

Product working name: **itsNearby** (OD-01 open). Source: *V2 Product Requirements & Decision Baseline v1.0 (27 Oct 2026)*, plus V1 PRD and System Architecture for compatibility.

Conventions
- Source IDs (D031–D038, V2-MON-xx, V2-WAL-xx, V2-BIL-xx, V2-REF-xx, V2-LIF-xx, V2-OWN-xx, V2-AUD-01, J1–J7 V2 journeys) are kept verbatim. Sub-requirements use `<SourceID>.<n>` (e.g. `V2-WAL-03.2`).
- **Build default (provisional)** = a value engineering uses so work can proceed. It is NOT a confirmed decision. Every such value must be configurable (admin setting or config file, not a code constant) and references its open item (`V2-OI-xx` = Section 12 of V2 baseline; `OD-xx` = V1 PRD; `A-xx` = Architecture).
- Priority: all V2 items are **V2** scope. Nothing in this document may be wired into V1 discovery, listing, review or contact flows (see Section 14).
- V2 journeys are referred to as **V2-J1 … V2-J7** to avoid collision with V1 J01–J10.

## 0. Non-negotiable constraints (invariants)

| ID | Invariant | Source | Test hook |
|---|---|---|---|
| INV-01 | Permanent free business listing and core V1 discovery/contact features are never removed, hidden or degraded due to nonpayment, overdue invoice, zero balance, refund or wallet state. | D031, V2-BIL-03, ENT-01 | Overdue/zero-balance provider remains in search with identical organic score. |
| INV-02 | Premium purchases, balances, postpaid status and subscriptions never influence organic search ranking. Ranking code has no read dependency on Billing/Wallet modules. | D010, SRCH-04, ENT-02, V2 §3.2 | Architecture test: Search module assembly references no Billing/Wallet types; ranking fixture identical across tiers. |
| INV-03 | V1 baseline features (AI image processing, CSV/XLSX import within V1 quotas) remain free; V2 may only charge for *additional* capacity or advanced processing. | V2 §3.2 | Free provider can run a V1-quota import with zero balance. |
| INV-04 | Purchased credits never expire. Only promotional lots may expire, and only with an expiry disclosed at grant time. | D034, V2-WAL-02 | Expiry job query filters `lot_type='PROMOTIONAL'`; DB check constraint `purchased ⇒ expires_at IS NULL`. |
| INV-05 | Credits are closed-loop platform-service credits: no peer-to-peer transfer, no cash withdrawal, no conversion except approved refunds. | V2 §3.2 | No API route exists for transfer/withdraw; ownership transfer does not move wallet (see V2-OWN-01.9). |
| INV-06 | Zero duplicate settled charges per idempotency key; every balance movement reconciles to an immutable, append-only ledger entry. | V2-MON-03, V2 §9 | Replay tests; nightly reconciliation job = 0 mismatches. |
| INV-07 | Available balance can never go negative; postpaid usage can never exceed configured credit limit. | V2-WAL-01, V2-WAL-04, V2-BIL-01 | Concurrency test with 50 parallel charges. |
| INV-08 | Account closure ≠ business closure. Losing the last owner makes the business `Unmanaged`, never `PermanentlyClosed`. | D036, V2-LIF-01 | |
| INV-09 | No normal-path ownership transfer completes without a recorded, reauthenticated approval from the existing verified owner. Silence, rejection or expiry never grant ownership. (D038 revised.) | D038, V2-OWN-01/02 | |
| INV-10 | Private service-area addresses are never exposed by any V2 surface (invoices, transfer notices, support case views shared with claimants, unmanaged listing pages, exports, logs). | D008, LOC-05 | Privacy regression suite extended to V2 DTOs. |
| INV-11 | V1 non-goals still hold: no customer-facing payments, booking, checkout, delivery or chat. V2 payments are **provider-to-platform only**. | D001 | |

## 1. Decision register and traceability

| Decision | Statement (confirmed) | Requirements | Journeys | Modules |
|---|---|---|---|---|
| D031 | Provider subscription/premium revenue prioritised in V2; permanent free basic listings | V2-MON-01, INV-01..03 | V2-J1 | Billing, Entitlements |
| D032 | Usage-based premium charging based on consumed features/resources | V2-MON-01..03, V2-WAL-04 | V2-J1 | Billing |
| D033 | Prepaid credits default; approved larger businesses may use monthly postpaid | V2-WAL-01, V2-BIL-01..03 | V2-J1, V2-J3 | Wallet, Billing, Payments |
| D034 | Purchased credits never expire; promotional may expire with prior disclosure | V2-WAL-02, V2-WAL-03 | V2-J2 | Wallet |
| D035 | Conditional refunds for eligible unused purchased credits | V2-REF-01..03 | V2-J4 | Refunds, Payments |
| D036 | Provider account closure separate from business closure | V2-LIF-01 | V2-J5 | Identity, Provider, Lifecycle |
| D037 | Unmanaged listings remain discoverable with stale safeguards and reclaim | V2-LIF-02..04 | V2-J5 | Provider, Catalog, Search |
| D038 (REVISED) | Existing verified owner approval required for transfer; support handles exceptions | V2-OWN-01..04, V2-AUD-01 | V2-J6, V2-J7 | Ownership, Admin & Audit |

Change control note: the original D038 (evidence-based verification + manual dispute by default) is **cancelled**. Any implementation of a "claimant proves ownership, then takes over without owner approval" path outside the support-exception workflow is a defect.

## 2. Open items and provisional build defaults

| Open item | Source | Build default (provisional) |
|---|---|---|
| V2-OI-01 Credit unit vs INR | V2 §12 | Abstract unit "credit" with **1 credit = ₹1.00** conversion stored per price version (`inr_per_credit`). UI always shows both credits and INR-equivalent. Amounts stored as `numeric(18,4)` credits and `numeric(12,2)` INR. |
| V2-OI-02 Billable catalog, units, free allowances, caps | V2 §12, OD-12, A-12 | Seed catalog in §3.2 marked `PROVISIONAL`; monthly spend cap default = none, provider-settable. |
| V2-OI-03 Top-up denominations, gateway, chargebacks | V2 §12 | Denominations ₹500 / ₹1,000 / ₹2,500 / ₹5,000; min ₹100 custom, max ₹50,000 per top-up; gateway behind `IPaymentGateway` adapter; sandbox/fake adapter in dev/staging. Chargeback = manual support case (§9.6). |
| V2-OI-04 Postpaid criteria, terms, limits, collections | V2 §12 | Admin-manual approval only; default limit ₹25,000/month; invoice net-15; overdue grace 7 days; no auto-collections. |
| V2-OI-05 Refund windows, closure settlement timing | V2 §12 | Duplicate-purchase window 30 days; refund review SLA 10 business days; account-closure refund of unused purchased credits allowed anytime before closure completes. |
| V2-OI-06 Promo reminders, grace, in-flight reservations | V2 §12 | Reminders at T-7d and T-1d; no grace; in-flight reservation on a lot that expires is **honoured** (settles from that lot) — see §5.5. |
| V2-OI-07 Approval timeout, reauth, exception evidence | V2 §12, OD-09, A-02 | Owner approval window 7 days; reauth = fresh OTP within last 5 minutes; exception evidence = §11.3 list; 2-person review. |
| V2-OI-08 Retention periods | V2 §12, OD-11, A-10 | See doc 05 §4 retention table (financial records 8 years provisional). |
| V2-OI-09 Support SLAs/staffing | V2 §12 | Exception case first response 2 business days; decision 15 business days. |
| Legal / GST / stored-value classification | V2 §9 | **Launch blocker**: real-money wallet flag `wallet.live_payments` must stay OFF until sign-off recorded (§15). |

## 3. Premium feature catalog and price versions (V2-MON-01)

### 3.1 Requirements

| ID | Requirement | Acceptance |
|---|---|---|
| V2-MON-01.1 | Admin can create a **billable operation** with: `code` (immutable, `^[A-Z][A-Z0-9_]{2,63}$`), localized name (en, kn), description, unit of measure (`IMAGE`, `ROW`, `NOTIFICATION`, `REPORT`, `DAY`, `UNIT`), `status` (`DRAFT`, `ACTIVE`, `RETIRED`), `module_owner`. | Given duplicate code, when saved, then 409 `billing.operation.code_conflict`. |
| V2-MON-01.2 | Each operation has ≥0 **price versions**: `version_no` (monotonic per op), `unit_price_credits` (≥0, max 4 decimals), `inr_per_credit`, `free_allowance_per_month` (integer ≥0), `max_units_per_request`, `effective_from` (UTC, required), `effective_to` (UTC, nullable, > effective_from), `created_by`, `reason`. | |
| V2-MON-01.3 | Price versions are immutable after `effective_from` has passed; changes create a new version. | Given a version in effect, when PATCHed, then 409 `billing.price.immutable`. |
| V2-MON-01.4 | For any operation and instant *t*, **exactly one** ACTIVE version resolves (`effective_from ≤ t < effective_to`). Enforced by DB exclusion constraint on `tstzrange(effective_from, effective_to)` per operation. | Given overlapping ranges, when saved, then rejected. Given a gap at *t*, then operation is not purchasable at *t* (quote returns `billing.price.unavailable`). |
| V2-MON-01.5 | Future price increases require provider notice before effective date. Build default (provisional, V2-OI-02): 30 days; admin UI warns and blocks earlier effective dates for increases unless override reason recorded. | |
| V2-MON-01.6 | Retiring an operation does not cancel existing reservations; they settle at their reserved price version. | |
| V2-MON-01.7 | Price catalog is public to authenticated providers via `GET /v2/provider/billing/price-catalog` (current + scheduled upcoming versions, INR equivalent, free allowance). | |
| V2-MON-01.8 | Catalog never contains an operation that gates a V1 baseline feature (INV-03). Admin validation: operation must declare `baseline_feature_ref` = null or a reference to a *beyond-baseline* quota. | |

### 3.2 Seed catalog (Build default, provisional — V2-OI-02)

| Code | Description | Unit | Price (credits) | Free/month |
|---|---|---|---|---|
| `AI_IMAGE_ADVANCED` | Advanced AI cleanup beyond V1 quota | IMAGE | 2 | 0 (V1 quota still free) |
| `IMPORT_ROWS_EXTRA` | Import rows beyond V1 monthly quota | ROW (per 100 rows) | 5 | 0 |
| `NOTIF_EXTRA_SMS` | Provider-initiated extra SMS beyond baseline | NOTIFICATION | 0.5 | 0 |
| `ANALYTICS_EXPORT` | Advanced analytics export (aggregated only) | REPORT | 20 | 1 |
| `SPONSORED_CARD_DAY` | Separately labelled sponsored card (only if sponsorship policy approved, OD-08) | DAY | 50 | 0 — flag `billing.sponsored` OFF by default |

Sponsored cards, if ever enabled, are rendered in a separately labelled slot and never alter organic scores (INV-02).

## 4. Premium operation lifecycle — quote / reserve / execute / settle (V2-MON-02, V2-MON-03, V2-WAL-04)

### 4.1 State machine

```
            quote (no balance effect)
 [Quoted] ──authorize+reserve──► [Reserved] ──start──► [Executing] ──success──► [Settled] ──eligible reversal──► [Reversed]
    │                               │   │                  │
    │ quote TTL expires              │   │ reservation TTL  │ failure (eligible)
    ▼                               │   ▼                  ▼
 [QuoteExpired]                     │ [Released]       [Failed] ─► reservation Released (same txn)
                                    │ user cancel
                                    ▼
                               [Released]
```

| From | Event | To | Guard | Side-effects (single DB txn) |
|---|---|---|---|---|
| — | `POST .../quote` | Quoted | operation ACTIVE, provider role permits, quantity ≤ `max_units_per_request` | store quote: price_version_id, qty, est credits, free allowance applied, expires_at (Build default: now+10 min) |
| Quoted | `POST .../premium-operations` with `quote_id`, `Idempotency-Key` | Reserved | quote not expired; price version still resolvable; step authorization (§4.3); sufficient funds/limit | lock wallet row; create `operation_reservation` + reservation lines per lot (ordering §5.3); ledger `RESERVE` entries; outbox `PremiumOperationReserved` |
| Quoted | TTL | QuoteExpired | — | none |
| Reserved | worker picks job | Executing | reservation not expired | — |
| Reserved | TTL (Build default 30 min) / cancel | Released | not started | ledger `RELEASE`; lots restored |
| Executing | completes, actual qty ≤ reserved | Settled | — | ledger `SETTLE` per lot for actual qty; `RELEASE` for remainder; `usage_event` status SETTLED |
| Executing | fails, failure eligible (platform/vendor fault, timeout, validation by platform after reservation) | Failed | — | `RELEASE` all; usage_event FAILED |
| Executing | fails, failure *not* eligible (provider-cancelled after partial processing) | Settled (partial) | partial qty measurable | settle consumed qty only |
| Settled | admin/automatic reversal (e.g. defect found, duplicate) | Reversed | within reversal window (Build default 90 days) ; reason required | ledger `REVERSAL` entries restoring **the same source lots** (provenance); promo lot already expired → restored as expired (no availability) and audit noted, see §5.6 |

Actual qty > reserved qty is **forbidden**: worker must stop at reserved quantity; extra work requires a new quote.

### 4.2 Requirements

| ID | Requirement | Acceptance (Given/When/Then) |
|---|---|---|
| V2-MON-02.1 | Provider sees estimated credits, INR-equivalent, free allowance used, and post-operation balance before confirming. | Given a quote, when shown, then UI displays unit price, qty, total, source split (promo/purchased/postpaid) and remaining balance. |
| V2-MON-02.2 | Operation cannot proceed without explicit authorization (confirm action carrying `quote_id`) and sufficient available balance or postpaid headroom. | Given available 3 credits and quote of 5, when confirmed, then 402 `wallet.insufficient_funds` with shortfall and top-up link; no reservation row. |
| V2-MON-02.3 | Only roles `OWNER` or staff with permission `billing.spend` (scoped to business) may confirm; branch-scoped staff may spend only on branch-scoped operations of assigned branches. | Given catalog editor without `billing.spend`, when confirming, then 403. |
| V2-MON-02.4 | Provider-configurable monthly spend cap and per-operation confirmation threshold (Build default: confirm dialog always; cap off). Exceeding cap → 422 `billing.spend_cap_reached`. | |
| V2-MON-03.1 | Every billable event writes `usage_event`: id, billing_account_id, business_id, branch_id?, operation_code, quantity, price_version_id, credits, correlation_id, operation_id (idempotency key), status (`RESERVED`,`SETTLED`,`FAILED`,`RELEASED`,`REVERSED`), actor_user_id, created_at, settled_at. | |
| V2-MON-03.2 | `operation_id` is globally unique per billing account (unique index `(billing_account_id, operation_id)`). Re-delivery of same id returns the original result (HTTP 200 with original body, header `Idempotent-Replay: true`) and never creates a second reservation/settlement. | Given the same `Idempotency-Key` sent 5 times concurrently, then exactly 1 reservation and ≤1 settlement exist. |
| V2-MON-03.3 | Same idempotency key with a *different* payload hash → 422 `idempotency.payload_mismatch`. | |
| V2-MON-03.4 | Worker settlement is idempotent on `(reservation_id, step)`; outbox consumer retries cannot double-settle. | Kill worker after settle commit before ack; on retry, no new ledger rows. |
| V2-MON-03.5 | `GET /v2/provider/billing/usage` supports date range (max 366 days), operation filter, branch filter, cursor pagination; totals by operation. | |
| V2-WAL-04.1 | Reservations past TTL are released by a sweeper job (every 1 min). | Given reservation older than TTL in Reserved, then Released within 2 min. |
| V2-WAL-04.2 | Executing operations stuck > `max_exec_duration` (Build default 2 h) raise alert and move to `Failed` after manual or automatic review; never silently settled. | |
| V2-WAL-04.3 | Retry of failed operation by provider requires a new quote/new operation_id; previous failure keeps zero net charge. | |

### 4.3 Error catalog (problem+json `code`)

| Code | HTTP | Meaning | UI copy (en) |
|---|---|---|---|
| `billing.price.unavailable` | 409 | No active price version | "This feature isn't available right now." |
| `billing.quote.expired` | 409 | Quote TTL passed | "Price check expired. Review the price again." |
| `billing.quote.price_changed` | 409 | New version took effect | Show new quote |
| `wallet.insufficient_funds` | 402 | Not enough available credits | "You need X more credits." |
| `billing.postpaid.limit_exceeded` | 402 | Postpaid headroom insufficient | |
| `billing.postpaid.restricted_overdue` | 403 | Overdue restriction (§7.3) | "Premium features paused until invoice is paid. Your free listing is unaffected." |
| `billing.spend_cap_reached` | 422 | Provider cap | |
| `wallet.locked_for_refund` | 409 | Credits reserved for refund | |
| `idempotency.payload_mismatch` | 422 | | |
| `feature.disabled` | 404 | Feature flag off | |

## 5. Wallet, lots and ledger (V2-WAL-01..04)

### 5.1 Data model

| Entity | Key fields | Rules |
|---|---|---|
| `billing_account` | id, business_id (unique), mode (`PREPAID`,`POSTPAID`), postpaid_limit_inr, postpaid_status, overdue_state, gst_details_ref (encrypted), created_at | One per business (legal/billing identity). Survives owner changes (§11). |
| `credit_wallet` | id, billing_account_id unique, row_version, cached totals (purchased_available, promo_available, reserved, refund_locked) | Cached totals are a projection; source of truth is lots + ledger. Updated in the same txn. |
| `credit_lot` | id, wallet_id, lot_type (`PURCHASED`,`PROMOTIONAL`), original_credits, remaining_credits, reserved_credits, refund_locked_credits, source_ref (payment_transaction_id or promotional_grant_id), granted_at, expires_at (null for PURCHASED — CHECK), status (`ACTIVE`,`EXHAUSTED`,`EXPIRED`,`REFUNDED`,`PARTIALLY_REFUNDED`) | CHECK `remaining ≥ reserved + refund_locked ≥ 0`. |
| `credit_ledger_entry` | id, wallet_id, lot_id, entry_type (`GRANT`,`RESERVE`,`RELEASE`,`SETTLE`,`REVERSAL`,`EXPIRE`,`REFUND_LOCK`,`REFUND_UNLOCK`,`REFUND_DEBIT`,`ADJUSTMENT`), delta_available, delta_reserved, delta_locked, operation_id?, reservation_id?, refund_id?, reason, actor, correlation_id, created_at, prev_entry_hash? | **Append-only**: DB role for app has INSERT/SELECT only; UPDATE/DELETE revoked; trigger rejects modification. |
| `promotional_grant` | id, campaign_code, credits, expires_at (required), disclosure_text_en/kn, conditions, granted_by, eligible_operation_codes[] (null = all) | Disclosure stored verbatim and shown to provider. |
| `operation_reservation` | id, operation_id, wallet_id, status, expires_at, lines[] (lot_id, credits) | |

Balances shown to provider: **Purchased available**, **Promotional available** (with nearest expiry), **Reserved** (in-flight), **Locked for refund**, **Postpaid used / limit** (if postpaid). Available = Σ(remaining − reserved − refund_locked) over ACTIVE, non-expired lots.

### 5.2 Requirements

| ID | Requirement | Acceptance |
|---|---|---|
| V2-WAL-01.1 | Track purchased, promotional, reserved, refund-locked and available separately (API `GET /v2/provider/wallet/balance`). | Balance endpoint values equal recomputation from ledger. |
| V2-WAL-01.2 | Top-up (`POST /v2/provider/wallet/top-ups`) creates `payment_transaction` in `PENDING`; credits granted **only** after gateway confirmation is reconciled (webhook verified by signature OR server-side status poll). Client redirect "success" alone never grants credits. | Given redirect success but no webhook, then balance unchanged and status "Confirming payment". |
| V2-WAL-01.3 | Webhooks: verify signature, dedupe on gateway event id (unique), process via outbox. Duplicate delivery = no-op. Delayed webhook → poller reconciles PENDING > 15 min (Build default). | Edge case §16-#2. |
| V2-WAL-01.4 | All balance mutations take `SELECT … FOR UPDATE` on the wallet row (or single atomic conditional UPDATE) inside one transaction with ledger inserts. | |
| V2-WAL-01.5 | Ledger hash chaining (Build default: SHA-256 of prev hash + entry) to detect tampering; nightly verifier. | |
| V2-WAL-02.1 | Purchased lots: `expires_at` NULL enforced by CHECK. | Insert purchased lot with expiry → DB error. |
| V2-WAL-02.2 | Promotional lots require `expires_at` and disclosure accepted/visible before the lot is usable. | |
| V2-WAL-02.3 | Expiry job (hourly) moves eligible promo lots to EXPIRED, writes `EXPIRE` ledger entry for `remaining − reserved` only; reserved portion handled per §5.5. | |
| V2-WAL-02.4 | Expiry history visible in wallet ledger UI and auditable. | |
| V2-WAL-03.1 | Consumption order: (1) eligible PROMOTIONAL lots ordered by `expires_at ASC, granted_at ASC, id ASC`; (2) PURCHASED lots ordered by `granted_at ASC, id ASC` (FIFO); (3) postpaid headroom (postpaid accounts only, after (1)(2) if account holds prepaid credits — Build default). | Examples §5.3. |
| V2-WAL-03.2 | A promo lot is eligible only if not expired at reservation time, not restricted from that operation code, and ACTIVE. | |
| V2-WAL-03.3 | A single reservation may span multiple lots; each line recorded. Settlement/release/reversal must reference the same lot lines (provenance preserved). | |

### 5.3 Worked consumption-ordering examples

Lots at T0 (2026-12-01): P1 promo 10 cr exp 2026-12-10; P2 promo 20 cr exp 2026-12-05; U1 purchased 50 cr granted 2026-11-01; U2 purchased 30 cr granted 2026-11-20.

**Example A — 25 credits.** Order: P2 (exp 12-05) → P1 (exp 12-10) → U1 → U2.
Reserve P2 20, P1 5. Settle → P2 remaining 0 (EXHAUSTED), P1 5. Purchased untouched.

**Example B — 60 credits.** P2 20 + P1 10 + U1 30. Ledger lines: 3 `RESERVE`, then 3 `SETTLE`. Remaining: U1 20, U2 30.

**Example C — Partial settle.** Reserved 25 as in A, operation processes only 15 units of 25. Settlement consumes in the same order as reserved lines: P2 15 settled; P2 5 + P1 5 released. Result P2 5, P1 10.

**Example D — Reversal after promo expiry.** Example A settled 12-02. Admin reverses on 12-08 (after P2 expired 12-05). Reversal writes `REVERSAL` +20 to P2 and +5 to P1. P1 is active → 5 back to available. P2 is EXPIRED → entry recorded, immediately followed by `EXPIRE` −20; net available unchanged; provider UI shows "Refunded to promotional credit that has since expired". Never converts promo credit into purchased credit.

**Example E — Operation restricted promo.** P1 restricted to `AI_IMAGE_ADVANCED`; request `ANALYTICS_EXPORT` 25 → P2 20 + U1 5.

**Example F — Postpaid account with prepaid promo.** Postpaid account with promo 10 cr, op costs 30 → promo 10, postpaid 20 (accrued to current invoice period).

### 5.4 Concurrency rules

| ID | Rule | Test |
|---|---|---|
| V2-WAL-01.6 | Serialize all mutations per wallet via row lock; lock order always wallet → lots (by id ASC) to avoid deadlocks. | |
| V2-WAL-01.7 | Two parallel requests for the same credits: exactly one succeeds if balance covers only one; other gets 402. | 50 parallel requests of 10 cr on 100 cr wallet → exactly 10 succeed, available = 0, never negative (edge §16-#1). |
| V2-WAL-01.8 | Deadlock/serialization failure → automatic retry up to 3 times with jitter, then 503 `wallet.busy` (retryable). | |
| V2-WAL-01.9 | Wallet state must be identical regardless of whether webhook and poller race to confirm the same payment (unique constraint on `payment_transaction.gateway_payment_id` + status transition guard `PENDING→SUCCEEDED` once). | |

### 5.5 Promotional expiry and in-flight reservations (V2-OI-06)

| Case | Build default (provisional) behaviour |
|---|---|
| Lot expires while reserved, operation later succeeds | Reserved portion settles from the expired lot (reservation honoured). Ledger notes `settled_after_expiry`. |
| Lot expires while reserved, operation fails | Reserved portion released then immediately expired (`RELEASE` + `EXPIRE`). No credit restored to available. |
| New reservation after expiry instant | Lot ineligible (checked at reservation time against DB clock `now()`). |
| Reminder | Notifications at T-7d and T-1d via provider channel prefs; only if remaining > 0. Dedupe key `promo-expiry:{lot}:{T-x}`. |

### 5.6 Wallet edge behaviours

- Negative available detected by reconciler → P1 alert `wallet.negative_balance`, wallet frozen for spend (not for discovery), incident runbook.
- Manual `ADJUSTMENT` entries require admin role `finance.adjust`, reason ≥ 20 chars, and second approver if |delta| > ₹5,000 (Build default).
- Chargeback received for a top-up: lock remaining credits of that lot (`REFUND_LOCK` style hold `CHARGEBACK_HOLD`), support case; never debits below zero — shortfall recorded as receivable.

## 6. Payments and reconciliation

| ID | Requirement |
|---|---|
| PAY-V2-01 | `payment_transaction`: id, billing_account_id, purpose (`TOP_UP`,`INVOICE_PAYMENT`), amount_inr numeric(12,2), gateway, gateway_order_id, gateway_payment_id (unique), status (`CREATED`,`PENDING`,`SUCCEEDED`,`FAILED`,`REFUNDED`,`PARTIALLY_REFUNDED`,`CHARGEBACK`), created_at, confirmed_at. No card/UPI credentials or raw tokens stored (gateway-hosted checkout). |
| PAY-V2-02 | `reconciliation_record` per gateway settlement report line; daily job matches gateway settlements ↔ payment_transaction ↔ ledger GRANT. Mismatch → `reconciliation.mismatch` alert. |
| PAY-V2-03 | Receipts: provider-facing receipt per successful top-up (number, date, amount, credits, GST fields — GST format pending legal, flag). |
| PAY-V2-04 | After outage, replay gateway events by time window (admin tool), idempotent. |

## 7. Postpaid (V2-BIL-01..03)

### 7.1 Eligibility (V2-BIL-01)

| ID | Requirement | Acceptance |
|---|---|---|
| V2-BIL-01.1 | Owner submits postpaid request: legal name, GSTIN (optional, validated `^[0-9]{2}[A-Z]{5}[0-9]{4}[A-Z][1-9A-Z]Z[0-9A-Z]$`), billing email, billing address (private), expected monthly usage. | |
| V2-BIL-01.2 | Admin with `finance.postpaid.approve` approves with credit limit (INR, >0, ≤ configured max), reviewer notes; or rejects with reason. States: `NotRequested → Requested → Approved | Rejected`; `Approved → Suspended → Approved`; `Approved → Revoked`. | |
| V2-BIL-01.3 | Unapproved accounts cannot incur postpaid charges: reservation path checks `mode=POSTPAID AND postpaid_status=Approved` in the same txn. | Given Requested status, when op exceeds prepaid balance, then 402, no accrual. |
| V2-BIL-01.4 | Postpaid headroom = limit − (unbilled settled + reserved + issued unpaid invoices). Concurrency rules §5.4 apply to headroom. | |

### 7.2 Monthly invoicing (V2-BIL-02)

| ID | Requirement |
|---|---|
| V2-BIL-02.1 | Billing period = calendar month in Asia/Kolkata (IST). Invoice job runs on day 1 at 02:00 IST; idempotent per (account, period). |
| V2-BIL-02.2 | `invoice` (number sequential, gap-free per financial year, Build default format `INB-FY2627-000123`), lines per operation & price version (qty, unit price, amount), adjustments (credit notes) as separate lines, tax lines (pending legal), totals. |
| V2-BIL-02.3 | Invoice total = Σ settled postpaid `usage_event` in period − reversals + adjustments; reconciliation check must equal ledger and price schedule (test: recompute from raw events). |
| V2-BIL-02.4 | Invoice states: `Draft → Issued → Paid | PartiallyPaid → Paid | Overdue → Paid | WrittenOff`; `Issued → Void` (admin, with replacement). Issued invoices are immutable; corrections via credit note. |
| V2-BIL-02.5 | Late-arriving settlement for prior period goes to next invoice, labelled with original date. |

### 7.3 Overdue (V2-BIL-03)

| Step | Build default (provisional, V2-OI-04) |
|---|---|
| Due date | Issued + 15 days |
| Reminders | Due-3d, due, due+3d |
| Overdue restriction | Due + 7 days: new postpaid premium reservations blocked (`billing.postpaid.restricted_overdue`); prepaid credits remain usable (Build default); in-flight reservations complete. |
| Never | Unpublish listing, lower ranking, hide contact, remove reviews, revoke free features, block staff logins. |
| Lift | Automatic within 5 min of payment reconciliation. |

Acceptance: Given overdue 60 days, when customer searches, then listing appears with same organic score as before overdue (V2-BIL-03 / INV-01).

## 8. Refunds (V2-REF-01..03, D035)

### 8.1 State machine

```
Requested → EligibilityReview → Reserved → (Approved | Rejected | InfoRequested)
InfoRequested → EligibilityReview (on provider response) | Rejected (no response by deadline)
Approved → Processing → Completed | Failed
Failed → Processing (retry, same payout idempotency key) | Reconcile (manual)
Rejected → (credits unlocked) terminal
EligibilityReview → Rejected (zero eligible amount)
Requested/EligibilityReview/Reserved/InfoRequested → Withdrawn (by provider)
```

| Transition | Guard / side-effect |
|---|---|
| Requested | Provider selects original `payment_transaction` (TOP_UP, SUCCEEDED) + reason (`DUPLICATE_PURCHASE`, `DISCONTINUED_SERVICE`, `ACCOUNT_CLOSURE`, `OTHER`) + note (≤1000 chars). One open refund per payment. |
| → EligibilityReview | System computes eligible amount = unused remaining of the **lot(s) created by that payment** minus reserved. Promotional credits are never refundable. |
| → Reserved | `REFUND_LOCK` ledger entry on those lots for eligible amount (V2-REF-02). Locked credits are excluded from available. |
| → Approved/Rejected/InfoRequested | Support role `finance.refund.decide`; reason code + text mandatory; provider notified with documented outcome (V2-REF-01). Approval may be partial (≤ locked). Unapproved portion `REFUND_UNLOCK`. |
| → Processing | Payout via gateway refund API, idempotency key = refund_id. |
| → Completed | `REFUND_DEBIT` from locked; lot status REFUNDED/PARTIALLY_REFUNDED; payment status updated; `refund_transaction` stores gateway refund id. |
| → Failed | Credits remain locked (no silent loss); retry with backoff (Build default 3 auto retries over 24 h), then Reconcile with alert `refund.payout_failed_repeatedly`. Reconcile outcomes: retry, or cancel → `REFUND_UNLOCK` restoring credits. |

### 8.2 Requirements

| ID | Requirement | Acceptance |
|---|---|---|
| V2-REF-01.1 | Supported reasons: duplicate purchase, discontinued service, account closure (plus OTHER at support discretion). | Every request ends in Approved/Rejected/InfoRequested documented outcome visible at `GET /v2/provider/refunds/{id}`. |
| V2-REF-01.2 | Build default windows (provisional, V2-OI-05): duplicate purchase within 30 days of payment; discontinued service — any unused credits restricted to discontinued op; account closure — any unused purchased credits. | |
| V2-REF-02.1 | Credits cannot be spent and refunded simultaneously: lock and reservation take the same wallet lock. | Edge §16-#4. |
| V2-REF-02.2 | Payout retries idempotent; gateway double-callback cannot double-debit. | |
| V2-REF-03.1 | `refund_request` links: original payment, lots, ledger entries, decision, refund_transaction, gateway outcome. | Admin view shows full chain. |
| V2-REF-03.2 | Daily reconciliation includes refunds; mismatch alerts. | |

Overlap with in-flight op: credits already reserved for an op are excluded from eligible amount at lock time; if op later fails and releases, released credits become available (not auto-added to refund); provider may amend request.

## 9. Account closure vs business closure (V2-LIF-01, D036)

### 9.1 Two independent state dimensions

| Dimension | States | Owner |
|---|---|---|
| User account | `Active → ClosureRequested → Closed` (`ClosureRequested → Active` on cancel) | Identity |
| Business management | `Managed ↔ Unmanaged` (+ `ReclaimPending` sub-state) | Provider/Lifecycle |
| Business operation | `Active`, `TemporarilyClosed`, `PermanentlyClosed`, `Suspended` | Provider (evidence-based changes) |

Changes in one dimension never implicitly change another, except: last-owner loss → `Unmanaged`.

### 9.2 Account closure workflow (V2-J5)

| ID | Requirement | Acceptance |
|---|---|---|
| V2-LIF-01.1 | `POST /v2/accounts/closure-requests` requires step-up OTP. System returns a **closure checklist**: owned businesses (sole owner?), staff roles, open refund requests, wallet purchased balance per billing account, unpaid/overdue invoices, pending transfers. | |
| V2-LIF-01.2 | Sole owner of a business is warned the business will become Unmanaged and offered (a) invite/approve another owner, (b) start transfer, (c) proceed. | |
| V2-LIF-01.3 | Unpaid postpaid invoices do **not** block personal account closure (Build default); the billing account (business-level) retains the receivable; postpaid revoked for that account; financial records retained. Edge §16-#5. | |
| V2-LIF-01.4 | Wallet credits belong to the business billing account, not the user. Closure offers refund request (reason ACCOUNT_CLOSURE) for unused purchased credits if user is the last owner; otherwise balance stays with business. | |
| V2-LIF-01.5 | Cooling-off: Build default 7 days in ClosureRequested; user may cancel. | |
| V2-LIF-01.6 | On Closed: revoke all sessions/role_assignments, cancel pending invitations/transfers initiated by the user, anonymize personal data per retention (doc 05 §4); reviews authored as customer handled per ID-05 policy. Business operational state unchanged. | Given last owner closes, then business management=Unmanaged, operation unchanged (not PermanentlyClosed). |
| V2-LIF-01.7 | Business closure (`PermanentlyClosed`/`TemporarilyClosed`) by owner or moderator (with evidence from report RPT-01) is a separate action and does not close any account. | |

## 10. Unmanaged listings and stale treatment (V2-LIF-02, V2-LIF-03, D037)

| ID | Requirement | Acceptance |
|---|---|---|
| V2-LIF-02.1 | Unmanaged listing stays discoverable: profile, categories, hours (marked "not recently confirmed" after freshness window), platform reviews, third-party labeled ratings. | |
| V2-LIF-02.2 | Contact details retained only if independently valid (verified public business phone, not a former owner's personal number). Personal mobile numbers flagged `is_personal` are hidden on Unmanaged transition. | Edge §16-#8. |
| V2-LIF-02.3 | Badge "Not currently managed by the business" (en/kn); verified-provider badge replaced by "Previously verified (date)". | |
| V2-LIF-02.4 | Subject to moderation/legal restrictions; reports still processed. | |
| V2-LIF-02.5 | Organic ranking may use freshness/trust signals (lower freshness naturally) but never billing state. | |
| V2-LIF-03.1 | On Unmanaged: all live status cleared (shown "Not recently confirmed"); stock statuses become `UNKNOWN_STALE`; prices shown as "Historical price (last confirmed DD MMM YYYY)"; active offers/promotions expired immediately. | |
| V2-LIF-03.2 | Unmanaged listings excluded from "open now / available now / in stock" filters and from availability alerts (ENG-03). | Given filter "In stock", then unmanaged offers absent. |
| V2-LIF-03.3 | Premium features (sponsored etc.) stopped; reservations released. | |
| V2-LIF-03.4 | Stale-but-managed listings follow V1 CAT-06/CAT-07 freshness rules; Unmanaged is stricter. Build default: after 180 days Unmanaged with no report activity → moderator review queue for possible archival (not auto-delete). | |

## 11. Reclaim and ownership transfer (V2-LIF-04, V2-OWN-01..04, D038 revised)

### 11.1 Reclaim of Unmanaged listing (V2-LIF-04)

Flow reuses V1 claim (PROV-01..03): claimant OTP → claim case → evidence → moderator decision. No existing owner exists, so owner approval is N/A.
- V2-LIF-04.1 Former owners/staff may reclaim but go through verification again.
- V2-LIF-04.2 On approval, management=Managed; **stock, live status and offers stay suppressed until the new manager reconfirms** each (one-tap reconfirm list). Prices remain "historical" until reconfirmed.
- V2-LIF-04.3 Billing account: retained; new owner sees balance but refund of prior purchased credits only via support (Build default) to prevent claim-for-cash abuse.

### 11.2 Normal ownership transfer state machine (V2-J6)

```
Requested → PendingOwnerApproval → Approved → (prereq check) → TransferCompleted
                                 → Rejected (terminal)
                                 → Expired (terminal, after approval window)
                                 → Cancelled (by claimant)
Any pre-complete state → SecurityHold (V2-OWN-04) → back to prior state | Rejected
Requested/PendingOwnerApproval → SupportExceptionReview (separate path, §11.3)
```

| ID | Requirement | Acceptance |
|---|---|---|
| V2-OWN-01.1 | `POST /v2/businesses/{id}/ownership-transfers` by signed-in claimant (or initiated by owner to a named recipient phone). Fields: recipient/claimant user, reason, scope (`FULL_BUSINESS`). Rate limit per business 3 open requests. | |
| V2-OWN-01.2 | All verified owners notified (in-app + preferred channel). Notice contains claimant display name and masked phone, never private addresses. | |
| V2-OWN-01.3 | Approve endpoint requires step-up reauth (fresh OTP ≤ 5 min, Build default) and a one-time approval token bound to (transfer_id, owner_id, request hash); token single-use, expires with window. | Replay of approval → 409 `transfer.approval_replayed`. |
| V2-OWN-01.4 | Approval window Build default 7 days (V2-OI-07). | |
| V2-OWN-01.5 | Prerequisite check before completion: claimant account Active and OTP-verified; no SecurityHold; business not Suspended; no other transfer completed meanwhile (version check). | |
| V2-OWN-01.6 | Completion is atomic: grant OWNER to recipient, change/retain previous owner role per approval choice (`remove` default or `keep as staff`), bump business row_version, audit, outbox notifications to both parties. | |
| V2-OWN-01.7 | Multi-owner business: Build default — approval from any one verified owner suffices, all owners notified, 24 h objection window during which another owner may reject (provisional). | |
| V2-OWN-01.8 | Staff roles and invitations are preserved; migrated V1 memberships gain no transfer privilege (only OWNER can approve). | |
| V2-OWN-01.9 | Wallet/billing account stays with the business; postpaid status reset to Requested review for new owner (Build default); pending refunds of old owner continue. | |
| V2-OWN-02.1 | Rejection, silence, expiry → existing access unchanged; claimant informed; may use support exception path. | |
| V2-OWN-02.2 | No background job may complete a transfer without an approval record or an approved exception decision (DB check: `transfer_completed ⇒ owner_approval_id IS NOT NULL OR exception_decision_id IS NOT NULL`). | |

### 11.3 Support exception (V2-OWN-03, V2-J7)

| ID | Requirement |
|---|---|
| V2-OWN-03.1 | Allowed when owner unreachable, deceased, legal control changed (sale, court order), or owner account compromised. |
| V2-OWN-03.2 | Evidence (Build default list, V2-OI-07): business registration/GST/shop licence in claimant's name or sale deed; government ID of claimant; proof of control of official business contact; optional notarized letter. Stored encrypted, restricted access, referenced via `evidence_reference` (never embedded in logs). |
| V2-OWN-03.3 | Process: notify existing owners through all channels and wait objection period (Build default 7 days) unless legal order; reviewer A recommends, reviewer B (different person, role `support.exception.approve`) decides. Self-approval blocked. |
| V2-OWN-03.4 | Decision record: decision, reasons, evidence references, reviewers, timestamp. Approved → atomic transfer as V2-OWN-01.6. Denied → unchanged, appeal allowed once. |
| V2-OWN-03.5 | Feature flag `ownership.support_exception` independent. |

### 11.4 Compromise controls (V2-OWN-04)

Risk signals → SecurityHold: approval from new device/IP within 1 h of owner phone change; recent SIM change signal (if vendor supports); claimant linked to prior rejected claims; multiple transfers on business within 30 days; approval within 60 s of request; mismatched reauth. Held transfers cannot finalize until security reviewer documents resolution. Notify the owner via previously-verified channel (not a newly changed one). Edge: forged/replayed approval → rejected (V2-OWN-01.3), security event logged.

## 12. Audit (V2-AUD-01)

| Event families | Fields | Access |
|---|---|---|
| `financial_audit_event`: quote, reserve, settle, release, reversal, top-up, grant, expire, adjustment, invoice issue/void, refund transitions, postpaid decisions | actor (user/service), actor_role, time (UTC), action, target type/id, reason, correlation_id, before/after summary (no secrets) | `audit.read.finance` only |
| `security_audit_event`: step-up auth, transfer request/approve/reject/expire, holds, exceptions, closures, role changes, admin viewing evidence | same | `audit.read.security` only |

Audit tables append-only; retention per doc 05 §4; viewing audit itself is audited.

## 13. Feature flags

| Flag | Default | Controls |
|---|---|---|
| `billing.catalog` | off | price catalog UI/API |
| `wallet.shadow_mode` | on (when billing on) | ledger computed, no real money, no charges enforced |
| `wallet.live_payments` | off | real gateway; requires legal sign-off |
| `billing.postpaid` | off | postpaid |
| `refunds.enabled` | off | refunds |
| `lifecycle.unmanaged` | off | Unmanaged transitions + stale treatment |
| `ownership.transfer_v2` | off | owner-approval transfer |
| `ownership.support_exception` | off | exception path |
| `billing.sponsored` | off | sponsored cards |

Flags evaluated server-side; flag off → endpoints return 404 `feature.disabled`; flags never change V1 behaviour.

## 14. V1 compatibility and rollout

1. V1 search/listing/review flows have no runtime dependency on V2 modules (architecture test; V2 outage cannot fail V1 requests).
2. Entitlements: V1 free tier maps to baseline entitlement; V2 adds metered entitlements only.
3. Migration: V1 owner → OWNER membership; staff unchanged; no transfer privilege added; billing_account created lazily.
4. Lifecycle/freshness fields (`management_state`, `managed_since`, `unmanaged_since`) added as additive migrations independent of `operation_state`.
5. Rollout order: shadow ledger (≥ 4 weeks, 0 reconciliation mismatches) → internal live payments → pilot providers → GA; postpaid and support exceptions separately.

## 15. API summary (proposed, not locked)

| Endpoint | Role | Notes |
|---|---|---|
| GET /v2/provider/billing/price-catalog | owner/staff | |
| GET /v2/provider/billing/usage | owner, `billing.view` | |
| POST /v2/provider/wallet/top-ups | owner, `billing.spend` | Idempotency-Key required |
| GET /v2/provider/wallet/balance, /ledger | owner, `billing.view` | ledger cursor paged |
| POST /v2/provider/premium-operations/quote | `billing.spend` | |
| POST /v2/provider/premium-operations | `billing.spend` | Idempotency-Key required |
| GET /v2/provider/invoices | owner, `billing.view` | |
| POST /v2/provider/refunds; GET /{id} | owner | |
| POST /v2/businesses/{id}/ownership-transfers | signed in | |
| POST /v2/ownership-transfers/{id}/approve, /reject | verified owner + step-up | |
| POST /v2/ownership-transfers/{id}/support-exception | claimant | |
| POST /v2/accounts/closure-requests | self + step-up | |
| POST /v2/payments/webhooks/{gateway} | gateway (signature) | not user-auth |

Every endpoint: business-scope authorization (BOLA checks), rate limiting, audit, problem+json errors.

## 16. Edge cases and expected behaviour

| # | Edge case (source §10) | Expected behaviour | Req |
|---|---|---|---|
| 1 | Two premium requests spend the same credits | Wallet row lock; one succeeds, other 402; never negative | V2-WAL-01.7 |
| 2 | Payment succeeds, webhook delayed/duplicated | Status "Confirming"; poller after 15 min; unique gateway id → single GRANT | V2-WAL-01.2/3 |
| 3 | Promo expires while reserved | §5.5 (honour on success, expire on failure) | V2-WAL-02.3 |
| 4 | Refund overlaps in-flight op | Reserved credits excluded from lock; same lock ordering | V2-REF-02.1 |
| 5 | Account closure with unpaid postpaid invoices | Closure allowed; receivable stays on billing account; postpaid revoked | V2-LIF-01.3 |
| 6 | Last owner leaves, business open | Unmanaged, operation Active, stale treatment | V2-LIF-01.6, V2-LIF-03 |
| 7 | New owner acquired business, old owner unreachable | Normal request expires → support exception with evidence | V2-OWN-03 |
| 8 | Former employee controls old public phone | Phone control is not proof of ownership; cannot approve (not OWNER); exception evidence requires legal docs; moderator may mark number invalid | V2-OWN-03.2, V2-LIF-02.2 |
| 9 | Forged/replayed approval | Single-use bound token + step-up; replay 409; security hold | V2-OWN-01.3, V2-OWN-04 |
| 10 | Third-party listing has outdated contact | Third-party data labelled; reports; never treated as owner contact for transfer notices | V2-LIF-02.2 |
| 11 | Price version changes between quote and confirm | 409 `billing.quote.price_changed` with new quote | V2-MON-01.4 |
| 12 | Gateway refund succeeds after we marked Failed | Webhook reconciles Failed→Completed idempotently; no double debit | V2-REF-03 |
| 13 | Transfer completes while refund pending | Refund continues under billing account; new owner sees status | V2-OWN-01.9 |
| 14 | Business suspended during transfer | Prerequisite check fails; transfer stays Approved-blocked until lifted or expires | V2-OWN-01.5 |

## 17. Acceptance scenarios (Gherkin samples)

```
Scenario: Duplicate operation delivery
  Given wallet with 100 purchased credits
  When POST /premium-operations with Idempotency-Key K is sent twice
  Then exactly one reservation exists and both responses are identical
  And available balance is reduced once

Scenario: Purchased credits do not expire
  Given a purchased lot granted 3 years ago
  When the expiry job runs
  Then the lot remains ACTIVE and no EXPIRE ledger entry is written

Scenario: Overdue does not affect discovery
  Given an approved postpaid business overdue by 30 days
  When a guest searches its category nearby
  Then the business appears with identical organic score and public contact

Scenario: Silence never transfers ownership
  Given a transfer PendingOwnerApproval and owner does nothing for 7 days
  Then status becomes Expired and role_assignments are unchanged

Scenario: Last owner closes account
  Given business B with one owner U
  When U's closure completes
  Then B.management_state = Unmanaged and B.operation_state is unchanged
  And B's stock statuses show "not recently confirmed"
```
