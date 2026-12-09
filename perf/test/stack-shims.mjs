// Stand-ins for docker and curl that take perf/run.sh and perf/relevance/run.sh past the stack
// start without Docker (ST-034, CS-48). docker adds each call's arguments as a line to
// $DOCKER_CALLS_FILE, answers the count of the relevance seed's documents with
// $DOCKER_RELEVANCE_SEED_COUNT (0 by default), and ends a psql call that reads its statements from
// standard input (a load, the plan logging switch) with $DOCKER_STDIN_PSQL_EXIT (0 by default);
// every other call succeeds silently. curl answers the API's ready check.
import { chmod, mkdir, writeFile } from "node:fs/promises";
import path from "node:path";

const dockerShim = `#!/usr/bin/env bash
printf '%s\\n' "$*" >>"$DOCKER_CALLS_FILE"
seed_count_query="count(*) FROM search.search_documents WHERE id BETWEEN '00000000-0000-7000-9100-"
if [[ "$*" == *"$seed_count_query"* ]]; then
  echo "\${DOCKER_RELEVANCE_SEED_COUNT:-0}"
fi
if [[ "$*" == *" psql "* && "$*" != *" -c "* && "$*" != *" -tAc "* ]]; then
  cat >/dev/null
  exit "\${DOCKER_STDIN_PSQL_EXIT:-0}"
fi
exit 0
`;

const curlShim = `#!/usr/bin/env bash
echo '{"status":"ready"}'
`;

// Git Bash on Windows takes D:/... paths.
function toShellPath(filePath) {
  return filePath.replaceAll("\\", "/");
}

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
 * The environment of a run with the stand-ins in `directory` first on PATH, docker's calls going to
 * `callsFile`, and the stand-ins' settings in `shimSettings` (DOCKER_RELEVANCE_SEED_COUNT,
 * DOCKER_STDIN_PSQL_EXIT).
 */
export function stackShimEnvironment(baseEnvironment, directory, callsFile, shimSettings = {}) {
  return {
    ...baseEnvironment,
    PATH: `${directory}${path.delimiter}${process.env.PATH}`,
    DOCKER_CALLS_FILE: toShellPath(callsFile),
    ...shimSettings,
  };
}
