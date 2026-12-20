# ADR-17 Where production Postgres runs

Status: **ACCEPTED** (2026-12-20, owner). Phased: DigitalOcean Standard now, Aiven Business in DigitalOcean Bangalore (`do-blr`) at the first trigger below. Decided by: owner. Decision record: the "Database hosting (managed PostgreSQL)" doc, Decision section, option "Phased".
Scope: staging and production. Would change ADR-04 (the managed database), ADR-10 (its cost) and ADR-14 stage 2 (read
replicas). Local development and CI don't change.

## Context

ADR-04 puts Postgres with PostGIS on DigitalOcean's managed service in Bangalore. ADR-10 budgets $60 a month for it at
launch, with a standby, and ADR-14 adds read replicas as search grows. DigitalOcean has changed its plans since (pages
read on 2026-12-10):

- **Standard Edition** has PostGIS. Since 30 November 2026 (15 October for accounts that never had a cluster), a new
  one has at most 4 GiB of memory, no standby and no read-only nodes ([plan changes][do-changes],
  [extensions][do-extensions]).
- **Advanced Edition** has the larger plans, from $130 a month for 8 GiB and 2 vCPUs, but supports only the extensions
  on its list, and PostGIS isn't on it ([pricing][do-pricing], [extensions][do-extensions]). Search, localities and
  service areas all need PostGIS.

So ADR-04's service still works for a launch on one small server, and no longer grows from there.

What we need: Postgres 16 with PostGIS, `pg_trgm` and `unaccent`; data in India; point-in-time restore (NFR-07: at most
1 h of data lost, back within 4 h); enough connections for every API server and the worker (DEC-025 item 2); read
replicas by ADR-14 stage 2.

## Options

| | A. DigitalOcean Standard, 4 GiB | B. Aiven, in DigitalOcean's Bangalore region | C. Our own Postgres on Droplets | D. Everything on AWS Mumbai (RDS) |
|---|---|---|---|---|
| PostGIS, `pg_trgm`, `unaccent` | Yes | Yes ([list][aiven-extensions]) | Yes | Yes (to confirm for the version we pick) |
| Near our servers | Same provider and city | Same provider and city (`do-blr`, [list][aiven-clouds]) | Same provider and city | Only if the API moves too |
| Standby | No | Yes, from the Business plans (2 servers) | We build and test the failover | Yes (Multi-AZ) |
| Read replicas | No | Yes ([docs][aiven-replicas]) | We build them | Yes |
| Database a month | Within ADR-10's $60 (confirm) | From $75 for one server, from $180 with a standby ([pricing][aiven-pricing]) | About $63 for each 8 GiB, 2 vCPU server ([pricing][do-droplets]), and our time | About $61 for one 4 GiB server or $175 for one of 8 GiB, storage extra ([third-party list][rds-prices]) |
| Backups, upgrades, patches | DigitalOcean | Aiven | Us | AWS |
| Work now | None | One more supplier and its Terraform provider | The most: failover, backups, monitoring, restore drills | New Terraform for everything (ADR-04's portability path) |
| When we outgrow it | Move to B, C or D with logical replication | A larger plan or a replica | A larger Droplet or a replica | A larger instance or a replica |

## Decision

**Phased.** Start on DigitalOcean Standard (option A, one node, 1–2 GiB, resize up to 4 GiB as needed, about $15–61 a
month). Move to Aiven Business in `do-blr` (option B, two nodes with automatic failover, from about $180 a month, Bangalore
price to confirm) when the first trigger below is hit. Start the move about two weeks before expected.

Reason: while there are no users, Standard is enough and costs least. Aiven is the target for high availability, and it
keeps ADR-04's region and PostGIS support, and it leaves backups and failover to the vendor.

**Accepted risk, phase 1:** Standard has no standby. A server failure means minutes of downtime, and the SLA is 99.5 %.
Daily backups and point-in-time recovery still protect the data.

**Alternatives not chosen:**
- Aiven from day one (option B now) was not chosen. It is the fallback if a trigger is hit before launch preparation is
  ready.
- DigitalOcean Advanced Edition (about $280 a month, 8 GiB) is an alternative only if it is offered in BLR1 and one vendor
  matters more than about $100 a month.
- A single 4 GiB Standard node as the long-term answer (option C) and AWS Mumbai (option D) are rejected. Self-managed
  Postgres (option E) is not recommended without a dedicated DBA/SRE.

## Phased plan

| Phase | Setup | Cost (USD/month) | Move on when |
|---|---|---|---|
| 1. Build and soft launch | DO Standard, single node, 1–2 GiB, resize to 4 GiB as needed | $15–30, up to about $61 | Any trigger below is hit |
| 2. Public launch and growth | Aiven Business on DO Bangalore, 2 nodes with automatic failover | from about $180 (confirm Bangalore price) | A read replica or more than one standby is needed |
| 3. Scale | Aiven Premium (3 nodes) or a larger Business plan | from about $270 | — |

**Triggers to start the move to Aiven** (start about two weeks before expected):
- Public launch, first paying customers, or any uptime promise to customers.
- Memory use stays above 70–80 %, or data outgrows the 4 GiB Standard ceiling.
- A need for a standby or read replica, which Standard no longer allows.

**Set up phase 1 so the move is easy:**
- Choose a Postgres major version that Aiven also offers.
- Keep the database connection string in one environment variable.
- Use a connection pooler (PgBouncer) from day one.
- Use only extensions supported by both DigitalOcean and Aiven.
- Store files in object storage (DO Spaces), not as large objects in Postgres.
- Keep schema changes in migration files in the code repository.
- Run one test restore from a DO backup.

**Migration checklist, DO Standard to Aiven:** the move uses Aiven's migration tool (console or `aiven-db-migrate`) with
logical replication, so the DO database stays online while data copies across.
- [ ] Create the Aiven Business service in `do-blr` on the same or a newer Postgres major version.
- [ ] Enable logical replication on the DO source and allow Aiven's IP to connect.
- [ ] Start continuous migration and wait until replication lag is near zero.
- [ ] Freeze schema changes until cutover (replication does not copy them).
- [ ] Test the app against Aiven in staging.
- [ ] Cutover: pause writes for a few minutes, switch the connection string, check row counts.
- [ ] Keep the DO cluster read-only for 1–2 weeks as a rollback, then delete it.

## Before the first trigger (owner: architect)

- Confirm the Bangalore price for Aiven Business: `avn service plans --service-type pg --cloud do-blr`.
- Confirm networking: how DO Droplets or App Platform reach Aiven in `do-blr` (VPC peering or TLS with an IP allow-list),
  and the latency.
- Run a restore drill on a trial service: point-in-time restore and a forced failover, timing how long the app takes to
  reconnect.
- Check whether DigitalOcean Advanced Edition is offered in BLR1 (only relevant to the fallback above).

## Still to check (open before the relevant step)

- Aiven's Bangalore price, memory, storage and connections for each plan (its pricing page gives only "from" prices).
- That its admin user may `CREATE EXTENSION` for all three and `ALTER DATABASE … SET jit = off` (ADR-16). Needed before
  the move, not for phase 1.
- A data processing agreement with Aiven that fits the DPDP Act, with backups kept in India (05 §4, launch item C1).
  Needed before the move.
- `auto_explain` isn't on DigitalOcean's or Aiven's lists, so plans from production come from `pg_stat_statements` and
  `EXPLAIN` by hand.
- Whether DigitalOcean plans PostGIS for its Advanced Edition (affects the fallback only).

## Consequences

- ADR-04, ADR-10 and ADR-14 stage 2 change when the first trigger is hit: Aiven Business replaces DigitalOcean for
  Postgres. Until then, ADR-04 holds for the database on DigitalOcean Standard.
- ST-084 sets up DigitalOcean Standard for staging and production phase 1. The Aiven Terraform provider is added at the
  move, not before.
- `Database:MaxPoolSize` is checked against the plan's connections for DigitalOcean Standard now, and again at the move
  (developer notes, "The API's connection pool").
- Migration and rollback: plain Postgres, so logical replication or `pg_dump` to any of the others (ADR-04).

## Revisit when

- A trigger in "Triggers to start the move to Aiven" is hit.
- DigitalOcean offers PostGIS with a standby again, or ADR-14 stage 5 chooses AWS or Azure.

[do-changes]: https://docs.digitalocean.com/release-notes/upcoming/dbaas-plan-changes/
[do-extensions]: https://docs.digitalocean.com/products/databases/postgresql/details/supported-extensions/
[do-pricing]: https://docs.digitalocean.com/products/databases/postgresql/details/pricing/
[do-droplets]: https://www.digitalocean.com/pricing/droplets
[aiven-clouds]: https://aiven.io/docs/platform/reference/list_of_clouds
[aiven-extensions]: https://aiven.io/docs/products/postgresql/reference/list-of-extensions
[aiven-replicas]: https://aiven.io/docs/products/postgresql/howto/create-read-replica
[aiven-pricing]: https://aiven.io/pricing?product=pg
[rds-prices]: https://www.bytebase.com/dbcost/rds/instance/db.t4g.medium.md
