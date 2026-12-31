# The local compose stack as perf/run.sh and perf/relevance/run.sh use it; both source this file after setting
# repo_root, and perf/lib/log-readers.sh after it. The compose project is itsnearby unless COMPOSE_PROJECT_NAME
# names another: every checkout then shares one database, and a named one has a stack and a database of its own.
compose=(docker compose -f "$repo_root/infra/docker-compose.yml" -f "$repo_root/perf/compose.perf.yml" --profile app)
source "$repo_root/infra/scripts/api-port-owner.sh"
api_base_url_on_host="http://localhost:$api_host_port"
ready_timeout_seconds=180

# Waits until the API answers ready (its migrations ran and its startup preparation is done), at most
# ready_timeout_seconds. First makes sure the answer will come from the compose API (BUG-004).
wait_for_ready_api() {
  local waited_seconds=0
  ensure_docker_owns_api_port || return 1
  until [[ "$(curl -s "$api_base_url_on_host/health/ready" || true)" == *'"ready"'* ]]; do
    if [[ "$waited_seconds" -ge "$ready_timeout_seconds" ]]; then
      echo "API not ready after ${ready_timeout_seconds}s" >&2
      return 1
    fi
    sleep 2
    waited_seconds=$((waited_seconds + 2))
  done
}

# Runs psql in the stack's Postgres, stopping at the first error.
psql_in_stack() {
  "${compose[@]}" exec -T postgres psql -U itsnearby -d itsnearby -v ON_ERROR_STOP=1 -q "$@"
}

# The id prefixes of the search documents each script loads: perf/run.sh's synthetic documents
# (perf/data/search-documents.sql) and the relevance seed (perf/relevance/seed.sql). Each script removes its own
# before loading (a run killed outright, with no EXIT trap, leaves them) and refuses to load next to the other's:
# they belong to a run of the other script from another shell, which the run lock doesn't see (perf/lib/run-lock.sh),
# or to a killed one, and only a person can tell which.
synthetic_document_id_prefix="00000000-0000-7000-9000"
relevance_seed_id_prefix="00000000-0000-7000-9100"

# The SQL condition selecting the search documents whose ids start with the prefix $1.
id_prefix_condition() {
  echo "id BETWEEN '$1-000000000000' AND '$1-ffffffffffff'"
}

# Deletes the search documents whose ids start with the prefix $1, then VACUUMs: repeated loads otherwise grow the
# indexes run after run (ST-033 drift). Never fails, as it also runs on exit.
remove_search_documents() {
  psql_in_stack -c "DELETE FROM search.search_documents WHERE $(id_prefix_condition "$1")" >/dev/null || true
  psql_in_stack -c "VACUUM search.search_documents" >/dev/null || true
}

# The slug prefixes of the businesses each script writes behind its documents (perf/data/provider-branches.sql).
synthetic_business_slug_prefix="perf-synthetic-"
relevance_business_slug_prefix="perf-relevance-"
provider_branches_sql="$repo_root/perf/data/provider-branches.sql"

# Puts public businesses and branches behind the search documents whose ids start with the prefix $1, their slugs
# starting $2, with $3 percent of the branches open now and live AVAILABLE and $4 percent (default 0) with special
# hours today (perf/data/provider-branches.sql).
load_provider_branches() {
  psql_in_stack -v document_prefix="$1" -v slug_prefix="$2" -v open_percent="$3" -v special_percent="${4:-0}" \
    < "$provider_branches_sql"
}

# Deletes the provider rows load_provider_branches wrote with the slug prefix $1, and their availability rows. Never
# fails, as it also runs on exit.
remove_provider_branches() {
  local branch_ids="SELECT branch.id FROM provider.branches branch JOIN provider.businesses business
    ON business.id = branch.business_id WHERE business.slug LIKE '$1%'"
  psql_in_stack >/dev/null <<SQL || true
BEGIN;
DELETE FROM search.branch_availability WHERE branch_id IN ($branch_ids);
DELETE FROM provider.branch_live_status WHERE branch_id IN ($branch_ids);
DELETE FROM provider.branch_hours WHERE branch_id IN ($branch_ids);
DELETE FROM provider.branch_special_hours WHERE branch_id IN ($branch_ids);
DELETE FROM provider.branches WHERE id IN ($branch_ids);
DELETE FROM provider.businesses WHERE slug LIKE '$1%';
COMMIT;
SQL
}

# The SQL that deletes the catalog rows whose ids lie from the prefix $1 to the prefix $2. 0056's guards let an offer
# and its histories go only once it was REMOVED over 30 days ago, so the offers are first dated so.
catalog_removal_sql() {
  local id_range="BETWEEN '$1-000000000000' AND '$2-ffffffffffff'"
  cat <<SQL
UPDATE catalog.offers SET status = 'REMOVED', removed_at = now() - interval '31 days' WHERE id $id_range;
DELETE FROM catalog.offer_price_history WHERE offer_id $id_range;
DELETE FROM catalog.offer_stock_confirmations WHERE offer_id $id_range;
DELETE FROM catalog.offer_service_confirmations WHERE offer_id $id_range;
DELETE FROM catalog.offers WHERE id $id_range;
DELETE FROM catalog.catalog_items WHERE id $id_range;
SQL
}

# Deletes the catalog rows behind the search documents of the prefix $1 (perf/data/stocked-shops.sql), then VACUUMs.
# Never fails, as it also runs on exit.
remove_catalog_rows() {
  { echo "BEGIN;"; catalog_removal_sql "$1" "$1"; echo "COMMIT;"; } | psql_in_stack >/dev/null || true
  psql_in_stack -c "VACUUM catalog.offers, catalog.catalog_items" >/dev/null || true
}

# The id prefix and the slug prefix of every row perf/data/provider-owners.sql writes.
provider_owner_id_prefix="00000000-0000-7000-9002"
provider_owner_slug_prefix="perf-owner-"
provider_owners_sql="$repo_root/perf/data/provider-owners.sql"

# Deletes everything perf/data/provider-owners.sql wrote but the users, and the documents the worker made of it; does
# nothing when there is none. The worker is stopped meanwhile: a delivery that had read an offer before its delete
# would write the document back after it. What still waits in the outbox then finds no offer and writes nothing. On the
# shared stack that pauses the worker for every session (perf/README.md says how a run gets a stack of its own). Never
# fails, as it also runs on exit.
remove_provider_owners() {
  local owner_count id_range="BETWEEN '$provider_owner_id_prefix-000000000000' AND
    '$provider_owner_id_prefix-ffffffffffff'"
  owner_count="$(psql_in_stack -tA -c \
    "SELECT count(*) FROM provider.businesses WHERE slug LIKE '$provider_owner_slug_prefix%'")" || return 0
  if [[ "$owner_count" == 0 ]]; then return 0; fi
  "${compose[@]}" stop worker >/dev/null || true
  psql_in_stack >/dev/null <<SQL || true
BEGIN;
DELETE FROM search.search_documents WHERE id $id_range;
DELETE FROM search.search_index_state WHERE aggregate_id $id_range;
DELETE FROM search.branch_availability WHERE branch_id $id_range;
$(catalog_removal_sql "$provider_owner_id_prefix" "$provider_owner_id_prefix")
DELETE FROM identity.role_assignments WHERE id $id_range;
DELETE FROM provider.branches WHERE id $id_range;
DELETE FROM provider.businesses WHERE id $id_range;
COMMIT;
SQL
  "${compose[@]}" start worker >/dev/null || true
}

index_backlog_timeout_seconds=300

# Waits until the worker has nothing left to index: no event unpublished and no index job due. A scenario that writes
# (provider-offer-update) leaves some behind, whose indexing the next one's figures would hold. Fails, saying why, when
# some is left after index_backlog_timeout_seconds or what is left can't be counted.
wait_for_indexing() {
  local backlog waited_seconds=0
  while true; do
    backlog="$(psql_in_stack -tA -c "SELECT (SELECT count(*) FROM platform.outbox_events WHERE published_at IS NULL)
      + (SELECT count(*) FROM platform.jobs WHERE queue = 'search-index' AND status IN ('QUEUED', 'RUNNING')
        AND run_at <= now())")" || backlog=""
    if [[ ! "$backlog" =~ ^[0-9]+$ ]]; then
      echo "Could not count the events and index jobs the worker has to go." >&2
      return 1
    fi
    if [[ "$backlog" == 0 ]]; then return 0; fi
    if [[ "$waited_seconds" -ge "$index_backlog_timeout_seconds" ]]; then
      echo "The worker still has $backlog events and index jobs to go after ${index_backlog_timeout_seconds}s." >&2
      return 1
    fi
    sleep 2
    waited_seconds=$((waited_seconds + 2))
  done
}

# Prints how many search documents have ids starting with the prefix $1.
count_search_documents() {
  psql_in_stack -tA -c "SELECT count(*) FROM search.search_documents WHERE $(id_prefix_condition "$1")"
}

# The last id prefix of each seed's range: perf/run.sh's offers belong to branches ...-9001-<n>
# (perf/data/search-documents.sql), the relevance seed's to its own documents.
synthetic_seed_last_prefix="00000000-0000-7000-9001"
relevance_seed_last_prefix="$relevance_seed_id_prefix"

# The SQL condition selecting the search_index_state rows whose ids lie from the prefix $1 to the prefix $2.
index_state_range_condition() {
  echo "aggregate_id BETWEEN '$1-000000000000' AND '$2-ffffffffffff'"
}

# ST-051 design §18: the indexer writes a search_index_state row for every document it writes or deletes, and the
# seeds write none, so a row in the seed's range (prefix $1 to prefix $2) means a document source rewrote a seeded
# document during the run: a rebuild, a category reindex, or an event the worker found waiting in the outbox. The run
# then measured other documents. A document it deleted took its row along (SearchDocumentWriter), so the seed's
# documents are counted too: they must be the $3 that were loaded (ST-060 design §23.16 item 3). Prints why and fails,
# also when either can't be counted.
refuse_reindexed_seed() {
  local reindexed_count seed_count
  if ! reindexed_count="$(psql_in_stack -tA -c \
    "SELECT count(*) FROM search.search_index_state WHERE $(index_state_range_condition "$1" "$2")")"; then
    echo "Could not count search.search_index_state's rows, so whether the indexer rewrote seeded documents is" \
      "unknown; nothing recorded." >&2
    return 1
  fi
  if [[ "$reindexed_count" != 0 ]]; then
    echo "The indexer rewrote $reindexed_count seeded search documents during the run (search.search_index_state" \
      "holds their ids): a rebuild, a category reindex or a waiting event ran, so the run measured other" \
      "documents; nothing recorded (Docs/guides/developer-notes.md)." >&2
    return 1
  fi
  if ! seed_count="$(count_search_documents "$1")"; then
    echo "Could not count the seeded search documents, so whether the indexer deleted any is unknown; nothing" \
      "recorded." >&2
    return 1
  fi
  if [[ "$seed_count" != "$3" ]]; then
    echo "$3 search documents were seeded and $seed_count are left: something deleted or added some during the run," \
      "so it measured other documents; nothing recorded (Docs/guides/developer-notes.md)." >&2
    return 1
  fi
}

# Deletes the search_index_state rows from the prefix $1 to the prefix $2, so the next run's check starts clean.
# Never fails, as it also runs on exit.
remove_seed_index_states() {
  psql_in_stack -c "DELETE FROM search.search_index_state WHERE $(index_state_range_condition "$1" "$2")" \
    >/dev/null || true
}

# Writes the line $1 into the API container's log (its main process's standard output), as a marker the log readers
# (perf/lib/log-readers.sh) count after. Needs sh in the API image (aspnet:10.0 has it; a chiseled image would not),
# and exec must run as the main process's user to open its output (both run as USER $APP_UID, backend/Dockerfile).
mark_api_log() {
  "${compose[@]}" exec -T api sh -c 'printf "%s\n" "$1" > /proc/1/fd/1' mark "$1"
}
