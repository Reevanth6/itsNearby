// Stand-ins for docker and curl that take perf/run.sh, perf/relevance/run.sh and
// perf/load-lock-check.sh past the stack start without Docker (ST-034, CS-48). docker adds each
// call's arguments as a line to $DOCKER_CALLS_FILE, answers the count of the relevance seed's
// documents with $DOCKER_RELEVANCE_SEED_COUNT, a call ending in the count of all documents (only
// that query ends there) with $DOCKER_DOCUMENT_COUNT, the count of a seed's index-state rows
// with $DOCKER_SEED_INDEX_STATE_COUNT, the events and index jobs the worker has to go with
// $DOCKER_INDEX_BACKLOG and the seeded shop owners with $DOCKER_PROVIDER_OWNER_COUNT (all 0 by
// default), and the count of the synthetic documents with $DOCKER_SYNTHETIC_SEED_COUNT (by default
// what the last load was told to write), and ends a psql call that reads its statements from standard input (a load, the plan logging switch, a gate
// session) with $DOCKER_STDIN_PSQL_EXIT (0 by default) once its input ends, or, with
// DOCKER_STDIN_PSQL_FAILS_TO_CONNECT=true, at once with psql's exit 2 and a connection error; every
// other call succeeds silently. curl answers the API's ready check.
import { chmod, mkdir, writeFile } from "node:fs/promises";
import path from "node:path";
import { toShellPath } from "./shell-paths.mjs";

const dockerShim = `#!/usr/bin/env bash
printf '%s\\n' "$*" >>"$DOCKER_CALLS_FILE"
seed_count_query="count(*) FROM search.search_documents WHERE id BETWEEN '00000000-0000-7000-9100-"
if [[ "$*" == *"$seed_count_query"* ]]; then
  echo "\${DOCKER_RELEVANCE_SEED_COUNT:-0}"
elif [[ "$*" == *"\${seed_count_query/-9100-/-9000-}"* ]]; then
  loaded_count="$(grep -o 'document_count=[0-9]*' "$DOCKER_CALLS_FILE" | tail -n 1)"
  echo "\${DOCKER_SYNTHETIC_SEED_COUNT:-\${loaded_count#document_count=}}"
elif [[ "$*" == *"platform.outbox_events WHERE published_at IS NULL"* ]]; then
  echo "\${DOCKER_INDEX_BACKLOG:-0}"
elif [[ "$*" == *"FROM provider.businesses WHERE slug LIKE 'perf-owner-"* ]]; then
  echo "\${DOCKER_PROVIDER_OWNER_COUNT:-0}"
elif [[ "$*" == *"SELECT count(*) FROM search.search_documents" ]]; then
  echo "\${DOCKER_DOCUMENT_COUNT:-0}"
elif [[ "$*" == *"SELECT count(*) FROM search.search_index_state WHERE aggregate_id BETWEEN"* ]]; then
  echo "\${DOCKER_SEED_INDEX_STATE_COUNT:-0}"
fi
if [[ "$*" == *" psql "* && "$*" != *" -c "* && "$*" != *" -tAc "* ]]; then
  if [[ "\${DOCKER_STDIN_PSQL_FAILS_TO_CONNECT:-}" == true ]]; then
    echo "psql: error: connection to server failed" >&2
    exit 2
  fi
  cat >/dev/null
  exit "\${DOCKER_STDIN_PSQL_EXIT:-0}"
fi
exit 0
`;

const curlShim = `#!/usr/bin/env bash
echo '{"status":"ready"}'
`;

/** Writes the docker and curl stand-ins into a new directory, to put first on PATH. */
export async function writeStackShims(directory) {
  await mkdir(directory, { recursive: true });
  for (const [name, script] of [
    ["docker", dockerShim],
    ["curl", curlShim],
  ]) {
    await writeFile(path.join(directory, name), script);
    await chmod(path.join(directory, name), 0o755);
  }
}

/**
 * This process's environment without the developer's PERF_* settings, which could change or stop a
 * perf script, and without PATH whatever its case (Windows passes `Path`), for the caller to set.
 */
export function environmentWithoutPerfSettings() {
  return Object.fromEntries(
    Object.entries(process.env).filter(
      ([name]) => !name.startsWith("PERF_") && name.toUpperCase() !== "PATH",
    ),
  );
}

/**
 * `baseEnvironment` with PATH replaced by `directory` then this process's PATH (other stand-ins on
 * the base's PATH, such as a git one, drop out), docker's calls going to `callsFile`, and the
 * stand-ins' settings in `shimSettings` (the DOCKER_ names at the top of this file).
 */
export function stackShimEnvironment(baseEnvironment, directory, callsFile, shimSettings = {}) {
  return {
    ...baseEnvironment,
    PATH: `${directory}${path.delimiter}${process.env.PATH}`,
    DOCKER_CALLS_FILE: toShellPath(callsFile),
    ...shimSettings,
  };
}
