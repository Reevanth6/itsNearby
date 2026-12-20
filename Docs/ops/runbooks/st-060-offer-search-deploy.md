# Runbook: deploying ST-060 slices 3, 4 and 6 (offers in search and on profiles, exact models)

Slices 3 (offer search documents, migration 0060) and 4 (public offer reads) **deploy together** (design
`Docs/design/ST-060-offers.md` §20, B-12): nothing about offers is public until both are live.

## Why a rebuild is needed

Slice 2 already writes `OfferingChanged` (EVT-15) for every published offer, but until slice 3's worker runs, no
consumer listens for it, so the dispatcher marked those events published and they will never be delivered. Offers
published before the deploy therefore have no search document until a rebuild writes them (A-4, B-12).

## Steps

1. Deploy the migration, the worker and the API as usual. Migration 0060 takes a short lock on
   `search.search_documents`; after 5 s waiting it rolls back and the next deploy runs it again. It also builds
   `ix_sd_business` without `CONCURRENTLY`, which blocks writes to the table while it builds: quick while the table
   holds only branch documents, so **0060 runs before the first OFFER rebuild** (step 3), in every environment. An
   environment that already holds offer documents without 0060 builds the index `CONCURRENTLY` in a migration of its
   own first, and 0060's `CREATE INDEX` is then skipped by hand (ARC-08.4).
2. Wait until every worker replica runs the new build (a dispatcher in an older worker skips the new consumer).
3. Start the OFFER rebuild once (developer notes, "The search indexer"):

   ```sql
   INSERT INTO platform.jobs (id, queue, type, payload, run_at)
   VALUES (gen_random_uuid(), 'search-index', 'search.rebuild',
           '{"docKind":"OFFER","afterId":"00000000-0000-0000-0000-000000000000"}', now());
   ```

   The worker logs "Search rebuild of OFFER documents finished" when it is done (200 documents a job).
4. Check that every public offer has a document and nothing else does. Run it after the rebuild has finished and
   while no reindex jobs are queued; a write in between can make the two counts differ by a few for a moment, so
   run it again before acting on a difference.

   ```sql
   SELECT (SELECT count(*) FROM catalog.v_public_offers) AS public_offers,
          (SELECT count(*) FROM search.search_documents WHERE doc_kind = 'OFFER') AS offer_documents,
          (SELECT count(*) FROM platform.jobs
           WHERE type IN ('search.rebuild', 'search.reindex-branch-offers') AND status IN ('QUEUED', 'RUNNING'))
            AS jobs_pending;
   ```

   With `jobs_pending` at 0, `public_offers` must equal `offer_documents`. If not, list the difference:

   ```sql
   SELECT offer_id FROM catalog.v_public_offers
   EXCEPT SELECT id FROM search.search_documents WHERE doc_kind = 'OFFER';
   ```

   and start the rebuild again (step 3). A difference that stays after a second rebuild is a bug: stop and open one
   (`Docs/delivery/bugs.md`).
5. Look for dead jobs on the search queue, which mean a branch's offers or an event's documents are stale:

   ```sql
   SELECT type, count(*) FROM platform.jobs WHERE queue = 'search-index' AND status = 'DEAD' GROUP BY type;
   ```

## A branch whose offers look stale or are missing

A dead chain after a place or status change leaves the branch's offers **unsearchable** (hidden, S-16) until a new
chain rewrites them, and the stale restart below runs only when another change to that branch arrives (security
review C-15, architect review of slice 3). The alert on `DEAD` `search.reindex-branch-offers` jobs (step 5, ST-084)
is the signal; then list the branches left hidden:

```sql
SELECT document.branch_id, count(*) AS hidden_offers, reindex.running_since
FROM search.search_documents document
LEFT JOIN search.branch_offer_reindex reindex ON reindex.branch_id = document.branch_id
WHERE document.doc_kind = 'OFFER' AND NOT document.is_searchable
GROUP BY document.branch_id, reindex.running_since
HAVING reindex.running_since IS NULL OR reindex.running_since < now() - interval '30 minutes';
```

and queue a pass for each, as below. With many branches, the OFFER rebuild (step 3) rewrites every offer instead.

A branch's offers follow a change to its place or status through `search.reindex-branch-offers` jobs, coalesced on
`search.branch_offer_reindex` (design §23.4.2). If that branch's job died, the next change to the branch starts a new
chain once the old one has been silent for `Search:Indexing:BranchReindexStaleMinutes` (30). To rewrite one branch's
offers now, mark its chain stale and queue a pass:

```sql
INSERT INTO search.branch_offer_reindex AS reindex (branch_id, requested_generation, running_generation, running_since)
VALUES (:branch_id, 1, 1, now())
ON CONFLICT (branch_id) DO UPDATE SET requested_generation = reindex.requested_generation + 1,
  running_generation = reindex.requested_generation + 1, running_since = now()
RETURNING running_generation;

INSERT INTO platform.jobs (id, queue, type, payload, run_at)
VALUES (gen_random_uuid(), 'search-index', 'search.reindex-branch-offers',
        json_build_object('branchId', :branch_id, 'generation', :generation_returned_above,
                          'afterId', '00000000-0000-0000-0000-000000000000')::jsonb, now());
```

A chain already running for that branch finds the new generation at its next batch and stops.

## Slice 6 (the exact-model path, migrations 0062 to 0064)

Before the first deploy that carries 0062, in each environment (design §23.14 item 1):

1. Check the database's collation, so you know which index serves a model search:

   ```sql
   SELECT datcollate FROM pg_database WHERE datname = current_database();
   ```

   `en_US.utf8` (the `postgis/postgis` image's) or `C`: both use 0062's `text_pattern_ops` index. Any other value:
   stop and ask the developer, since the measurements were made on `en_US.utf8`.
2. 0062 builds `ix_sd_identity_prefix` without `CONCURRENTLY` (one transaction a file), so the worker's writes to
   `search.search_documents` wait while it builds; searches go on. The build reads only offers with a brand and a
   model. After 5 s waiting for its lock it rolls back and the next deploy runs it again. Deploy it outside the busy
   hours until its time on dataset v6 is recorded in the design.
3. 0064 adds the BRAND vocabulary. It may reach a shared database only once the owner has approved the brand list
   (design §23.14 item 3).
4. The deploy changes the cursor's purpose (`itsnearby.search.cursor.v2`): a "show more" from a page served before
   it answers `400 invalid_cursor` and the client starts again at page 1. Expected; no action.
