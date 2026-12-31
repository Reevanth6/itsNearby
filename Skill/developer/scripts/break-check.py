#!/usr/bin/env python3
"""Proves that tests can fail: breaks one guard at a time, runs the tests that should notice, and puts the file back.

Usage: python -u Skill/developer/scripts/break-check.py <cases.py> [case name ...]

The cases file (kept outside the repository) is Python and defines:

    CHECKS = {"unit": ["dotnet", "test", "backend/tests/ItsNearby.UnitTests", "-c", "Debug", "--filter", "..."]}
    CASES = [("the name of the break", "path/from/the/root.cs", "text as it is", "text as broken", "unit")]

Exits 0 only when every break is caught. The rules are the lessons that scripts written by hand kept repeating:
- the tests run unbroken first, and nothing is broken when they fail; they run again at the end;
- the verdict is the run's exit code: CAUGHT needs a failed test by name, SURVIVED is a run that passed, and NOT BUILT
  and UNCLEAR prove nothing;
- a file is put back whatever happens, with a fresh time, so that the next build sees it. After a run that was killed
  outright, the next one puts the file back first;
- one run at a time.
"""
import atexit
import filecmp
import os
import pathlib
import re
import runpy
import shutil
import subprocess
import sys
import tempfile

ROOT = pathlib.Path(__file__).resolve().parents[3]
# One folder for each checkout: the copy of the file that is broken now, and where it belongs.
KEPT = pathlib.Path(tempfile.gettempdir()) / f"break-check-{ROOT.name}"
COPY = KEPT / "copy"
PLACE = KEPT / "place.txt"
PASSED = "PASSED"
CAUGHT = "CAUGHT"
NOT_BUILT = re.compile(r": error [A-Z]+\d+|error TS\d+|Failed to compile|Compilation failed|Build FAILED")
# xUnit, Vitest, Playwright, flutter_test and node:test, in that order. node:test names a file that doesn't load as it
# names a failed test, so a file's name proves nothing.
FAILED_TEST = re.compile(r"\[FAIL\]|^\s*(FAIL|×)\s|^\s*\d+\) \[|\[E\]$|^\s*✖ (?!failing tests|.*\.test\.mjs )")
COLOURS = re.compile(r"\x1b\[[0-9;]*m")


def put_back():
    """Restores the file a break was left in, if any."""
    if not PLACE.exists():
        return
    path = pathlib.Path(PLACE.read_text(encoding="utf-8"))
    shutil.copyfile(COPY, path)
    os.utime(path)
    if not filecmp.cmp(COPY, path, shallow=False):
        sys.exit(f"could not put {path} back; its copy is {COPY}")
    PLACE.unlink()


def as_in(file_bytes, text):
    """The text with the line ends the file has: a Windows checkout may hold CRLF."""
    return text.replace("\n", "\r\n" if b"\r\n" in file_bytes else "\n").encode()


def is_in_file_once(path, text):
    file_bytes = (ROOT / path).read_bytes()
    return file_bytes.count(as_in(file_bytes, text)) == 1


def run(command):
    """PASSED, CAUGHT, NOT BUILT or UNCLEAR, and the lines that say why."""
    program = shutil.which(command[0]) or command[0]
    done = subprocess.run([program, *command[1:]], cwd=ROOT, capture_output=True)
    lines = COLOURS.sub("", (done.stdout + done.stderr).decode("utf-8", errors="replace")).splitlines()
    if done.returncode == 0:
        return PASSED, []
    failed = [line.strip() for line in lines if FAILED_TEST.search(line)]
    if failed:
        return CAUGHT, failed
    problems = [line.strip() for line in lines if NOT_BUILT.search(line)]
    return ("NOT BUILT", problems) if problems else ("UNCLEAR", lines[-5:])


def passes_unbroken(checks, when):
    is_passing = True
    for name, command in checks.items():
        verdict, lines = run(command)
        print(f"unbroken {when}: {name} {'passes' if verdict == PASSED else 'FAILS'}", *lines[:5], sep="\n  ")
        is_passing &= verdict == PASSED
    return is_passing


def verdict_of(case, checks):
    """Breaks one guard, runs its tests, and puts the file back."""
    _, path, old, new, check = case
    file = ROOT / path
    shutil.copyfile(file, COPY)
    PLACE.write_text(str(file), encoding="utf-8")
    whole = file.read_bytes()
    file.write_bytes(whole.replace(as_in(whole, old), as_in(whole, new)))
    verdict, lines = run(checks[check])
    put_back()
    return ("SURVIVED" if verdict == PASSED else verdict), lines


def take_the_only_run():
    KEPT.mkdir(exist_ok=True)
    lock = KEPT / "lock"
    try:
        lock.touch(exist_ok=False)
    except FileExistsError:
        sys.exit(f"another run is on; if none is, delete {lock} and start again")
    atexit.register(lock.unlink)
    put_back()
    atexit.register(put_back)


def main():
    sys.stdout.reconfigure(encoding="utf-8", line_buffering=True)
    if len(sys.argv) < 2:
        sys.exit(__doc__)
    given = runpy.run_path(sys.argv[1])
    chosen = sys.argv[2:]
    take_the_only_run()

    cases = [case for case in given["CASES"] if not chosen or case[0] in chosen]
    if not cases or len(cases) < len(chosen):
        sys.exit(f"no such case: {chosen}")
    unusable = [name for name, path, old, new, _ in cases if old == new or not is_in_file_once(path, old)]
    if unusable:
        sys.exit(f"the text to break isn't in its file exactly once: {unusable}")
    checks = {name: given["CHECKS"][name] for name in sorted({case[4] for case in cases})}
    if not passes_unbroken(checks, "before"):
        sys.exit("the tests must pass before anything is broken")

    not_caught = []
    for case in cases:
        verdict, lines = verdict_of(case, checks)
        print(f"{verdict}: {case[0]}", *lines[:3], sep="\n  ")
        if verdict != CAUGHT:
            not_caught.append(case[0])
    is_whole = passes_unbroken(checks, "after")
    print(f"caught {len(cases) - len(not_caught)} of {len(cases)}", *not_caught, sep="\n  not caught: ")
    sys.exit(0 if is_whole and not not_caught else 1)


if __name__ == "__main__":
    main()
