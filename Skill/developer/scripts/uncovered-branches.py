#!/usr/bin/env python3
"""Lists the branches that no test takes in the backend files this change touches, before the long coverage gate.

It reads what a test run with coverage left in backend/artifacts/coverage/raw, so run the tests of the change first, from
backend/ (developer-notes.md, section 3):

    dotnet test tests/ItsNearby.UnitTests --settings coverage.runsettings \
      --collect "XPlat Code Coverage" --results-directory artifacts/coverage/raw
    dotnet test tests/ItsNearby.IntegrationTests --filter "FullyQualifiedName~<the change's test classes>" (the same options)

A file of the change that other tests cover too can be listed: read each line, and say which test takes it.

Usage: python Skill/developer/scripts/uncovered-branches.py [base]     (default: origin/main)
Exit code: 0 when it lists nothing, 1 when it lists something, 2 when there is nothing to read.
"""
import collections
import pathlib
import re
import subprocess
import sys
import xml.etree.ElementTree as ElementTree

CONDITION = re.compile(r".*\((\d+)/(\d+)\)")


def git(*arguments):
    run = subprocess.run(["git", *arguments], capture_output=True, text=True, encoding="utf-8", check=True)
    return run.stdout.splitlines()


def changed_files(base):
    """The backend's own files that the change touches, new ones too, as git names them."""
    start = git("merge-base", base, "HEAD")[0]
    paths = git("diff", "--name-only", "--diff-filter=AMR", start, "--", "backend/src")
    paths += git("ls-files", "--others", "--exclude-standard", "--", "backend/src")
    return {path for path in paths if path.endswith(".cs")}


def branches_taken(reports):
    """For each file and line: the most branches one report saw taken, and how many there are."""
    seen = collections.defaultdict(lambda: (0, 0))
    for report in reports:
        for covered_class in ElementTree.parse(report).getroot().iter("class"):
            path = covered_class.get("filename").replace("\\", "/")
            for line in covered_class.iter("line"):
                condition = CONDITION.match(line.get("condition-coverage") or "")
                if condition:
                    key = (path, int(line.get("number")))
                    seen[key] = (max(seen[key][0], int(condition[1])), int(condition[2]))
    return seen


def main():
    root = pathlib.Path(git("rev-parse", "--show-toplevel")[0])
    reports = list((root / "backend/artifacts/coverage/raw").glob("**/*.xml"))
    if not reports:
        print("uncovered-branches: no coverage in backend/artifacts/coverage/raw; run the tests first", file=sys.stderr)
        return 2
    changed = changed_files(sys.argv[1] if len(sys.argv) > 1 else "origin/main")
    listed = [
        f"{path}:{line}: {taken} of {total} branches taken"
        for (absolute, line), (taken, total) in sorted(branches_taken(reports).items())
        for path in changed
        if taken < total and absolute.endswith(path.removeprefix("backend/src/"))
    ]
    # All of them, always: a list cut short is how four of these reached CI (lessons.md).
    print("\n".join(listed) or f"uncovered-branches: none in the {len(changed)} backend files of the change")
    return 1 if listed else 0


if __name__ == "__main__":
    sys.exit(main())
