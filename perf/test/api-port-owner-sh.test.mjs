// BUG-004: infra/scripts/api-port-owner.sh lets the local scripts call localhost:5080 only when
// Docker owns that port. Each test puts a stand-in `ss` first on PATH that lists one listener, then
// runs the check from bash.
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { chmod, mkdtemp, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import path from "node:path";
import { test } from "node:test";
import { fileURLToPath } from "node:url";
import { toShellPath } from "./shell-paths.mjs";

const portOwnerScript = toShellPath(
  fileURLToPath(new URL("../../infra/scripts/api-port-owner.sh", import.meta.url)),
);

/** Runs the check with an `ss` that prints `listenerLine`; resolves to its status and stderr. */
async function checkWithListener(context, listenerLine, port = "5080") {
  const binDirectory = await mkdtemp(path.join(tmpdir(), "api-port-owner-"));
  context.after(() => rm(binDirectory, { recursive: true, force: true }));
  const standIn = path.join(binDirectory, "ss");
  await writeFile(standIn, `#!/usr/bin/env bash\nprintf '%s\n' '${listenerLine}'\n`);
  await chmod(standIn, 0o755);
  const run = spawnSync(
    "bash",
    ["-c", `source '${portOwnerScript}' && ensure_docker_owns_api_port`],
    {
      encoding: "utf8",
      env: {
        ...process.env,
        PATH: `${toShellPath(binDirectory)}${path.delimiter}${process.env.PATH}`,
        API_HOST_PORT: port,
        API_PORT_LISTENER_TOOL: "ss",
      },
    },
  );
  return { status: run.status, stderr: run.stderr };
}

test("a process other than Docker's on the port stops the run, naming it", async (context) => {
  const run = await checkWithListener(
    context,
    'LISTEN 0 512 127.0.0.1:5080 0.0.0.0:* users:(("dotnet",pid=4784,fd=12))',
  );

  assert.equal(run.status, 1);
  assert.match(run.stderr, /Port 5080 is taken by another process \(dotnet\).*BUG-004/);
});

for (const dockerProcess of ["docker-proxy", "com.docker.backend", "wslrelay", "vpnkit"]) {
  test(`Docker's ${dockerProcess} on the port is let through`, async (context) => {
    const run = await checkWithListener(
      context,
      `LISTEN 0 4096 0.0.0.0:5080 0.0.0.0:* users:(("${dockerProcess}",pid=1,fd=4))`,
    );

    assert.deepEqual(run, { status: 0, stderr: "" });
  });
}

test("a listener whose owner can't be read is let through with a warning", async (context) => {
  const run = await checkWithListener(context, "LISTEN 0 4096 0.0.0.0:5080 0.0.0.0:*");

  assert.equal(run.status, 0);
  assert.match(run.stderr, /couldn't read who listens on port 5080/);
});

test("a port that isn't a number, or 0, stops the run instead of checking nothing", async (context) => {
  // 0 gives the API any free port (infra/docker-compose.yml), which no script would know.
  for (const port of ["//api.example", "0"]) {
    const run = await checkWithListener(context, "", port);

    assert.equal(run.status, 1, port);
    assert.match(run.stderr, new RegExp(`port "${port}" isn't a number from 1 up`));
  }
});

test("a URL's port is its own, else its scheme's", () => {
  const portOf = (url) =>
    spawnSync("bash", ["-c", `source '${portOwnerScript}' && port_of_url '${url}'`], {
      encoding: "utf8",
    }).stdout.trim();
  const urls = [
    "http://localhost:6080",
    "http://localhost:6080/v1",
    "https://api.example/x",
    "http://localhost",
    "http://[::1]",
    "http://[::1]:6080",
    "http://user:secret@localhost",
  ];

  assert.deepEqual(urls.map(portOf), ["6080", "6080", "443", "80", "80", "6080", "80"]);
});
