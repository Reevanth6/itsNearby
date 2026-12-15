# ADR-17 Where production Postgres runs

Status: **PROPOSED** (2026-12-10). The owner decides before ST-084 starts; nothing is needed until then.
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

## Recommendation

**B.** It is the only option that keeps ADR-04's region, has PostGIS, leaves backups and failover to someone else and
grows into ADR-14 stage 2 without moving the database. Start staging on the smallest one-server plan. For the launch
the owner chooses between one server with point-in-time restore, which can meet NFR-07 (a restore drill has to prove
it), and a standby, for about $105 a month more.

**A** is a fair second choice if cost matters most: the launch needs about 8 searches a second at its peak (DEC-025). It
means moving the database while the product is growing.

## To check before deciding

- Aiven's price, memory, storage and connections for each plan in Bangalore. Its pricing page gives only "from" prices
  and doesn't say for which region.
- That our Droplets or App Platform reach it over a private network, and the round trip between them.
- That its admin user may `CREATE EXTENSION` for all three and `ALTER DATABASE … SET jit = off` (ADR-16).
- A data processing agreement that fits the DPDP Act, with backups kept in India (05 §4, launch item C1).
- `auto_explain` isn't on DigitalOcean's or Aiven's lists, so plans from production would come from
  `pg_stat_statements` and `EXPLAIN` by hand.
- Whether DigitalOcean plans PostGIS for its Advanced Edition. A support question could bring back ADR-04 as it is.

## Consequences if B is approved

- ADR-04, ADR-10 and ADR-14 stage 2 name Aiven for Postgres. ST-084 uses its Terraform provider beside DigitalOcean's.
- `Database:MaxPoolSize` is checked against the plan's connections (developer notes, "The API's connection pool").
- Migration and rollback: plain Postgres, so logical replication or `pg_dump` to any of the others (ADR-04).

## Revisit when

DigitalOcean offers PostGIS with a standby again, or ADR-14 stage 5 chooses AWS or Azure.

[do-changes]: https://docs.digitalocean.com/release-notes/upcoming/dbaas-plan-changes/
[do-extensions]: https://docs.digitalocean.com/products/databases/postgresql/details/supported-extensions/
[do-pricing]: https://docs.digitalocean.com/products/databases/postgresql/details/pricing/
[do-droplets]: https://www.digitalocean.com/pricing/droplets
[aiven-clouds]: https://aiven.io/docs/platform/reference/list_of_clouds
[aiven-extensions]: https://aiven.io/docs/products/postgresql/reference/list-of-extensions
[aiven-replicas]: https://aiven.io/docs/products/postgresql/howto/create-read-replica
[aiven-pricing]: https://aiven.io/pricing?product=pg
[rds-prices]: https://www.bytebase.com/dbcost/rds/instance/db.t4g.medium.md
