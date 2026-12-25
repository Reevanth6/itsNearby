// perf/lib/coprocess.sh (ST-034, CS-44/CS-48): write_to_coprocess, which perf/load-lock-check.sh
// uses to drive its gate session, run in bash under set -euo pipefail against real coprocesses.
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { fileURLToPath } from "node:url";
import { describe, it } from "node:test";
import { toShellPath } from "./shell-paths.mjs";

const coprocessScript = toShellPath(fileURLToPath(new URL("../lib/coprocess.sh", import.meta.url)));
const runTimeoutMs = 20_000;

/** Runs `lines` in bash with the library sourced and an EXIT trap that says it ran. */
function runWithLibrary(lines) {
  const script = [
    "set -euo pipefail",
    'source "$1"',
    "trap 'echo \"exit trap ran\"' EXIT",
    ...lines,
  ].join("\n");
  return spawnSync("bash", ["-c", script, "coprocess-test", coprocessScript], {
    encoding: "utf8",
    timeout: runTimeoutMs,
  });
}

describe("write_to_coprocess", () => {
  it("passes the lines to a coprocess that reads them", () => {
    const result = runWithLibrary([
      "coproc echoer { cat; }",
      // A copy of the output, which bash closes once it reaps the coprocess.
      'exec {output}<&"${echoer[0]}"',
      'input="${echoer[1]}"',
      'write_to_coprocess "$input" "SET lock_timeout = \'25s\';" "BEGIN;"',
      "exec {input}>&-",
      'cat <&"$output"',
    ]);

    assert.equal(result.status, 0, result.stderr);
    assert.equal(result.stdout, "SET lock_timeout = '25s';\nBEGIN;\nexit trap ran\n");
  });

  it("fails on a broken pipe instead of ending the shell, then resets SIGPIPE", () => {
    // The coprocess closes its input, says so, and keeps running: the write meets a broken pipe,
    // whose SIGPIPE would end bash without its EXIT trap (exit 141) if it weren't ignored.
    const result = runWithLibrary([
      "coproc reader { exec 0<&- 2>/dev/null; echo closed; exec sleep 5; }",
      'reader_process="$reader_PID"',
      'read -r line <&"${reader[0]}"',
      'write_to_coprocess "${reader[1]}" "COMMIT;" && echo "written" || echo "failed $?"',
      'echo "SIGPIPE trap after: [$(trap -p PIPE)]"',
      'kill "$reader_process"',
    ]);

    assert.equal(result.status, 0, result.stderr);
    assert.equal(result.stdout, "failed 1\nSIGPIPE trap after: []\nexit trap ran\n");
    assert.equal(result.stderr, "");
  });

  it("fails silently on the pipe bash closed when it reaped the coprocess", () => {
    const result = runWithLibrary([
      // It waits for a line, so its process id and descriptor are read before bash reaps it, which
      // unsets both.
      "coproc quick { read -r _; }",
      'quick_process="$quick_PID"',
      'input="${quick[1]}"',
      'echo go >&"$input"',
      'wait "$quick_process" || true',
      'write_to_coprocess "$input" "COMMIT;" && echo "written" || echo "failed $?"',
    ]);

    assert.equal(result.status, 0, result.stderr);
    assert.equal(result.stdout, "failed 1\nexit trap ran\n");
    assert.equal(result.stderr, "");
  });
});
