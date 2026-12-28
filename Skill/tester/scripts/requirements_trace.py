"""Requirement traceability for the tester skill (every ReqSec requirement must be validated).

Builds the requirement inventory from ReqSec/0*.md and matches it against the coverage map.

Usage (from the repository root):
  python Skill/tester/scripts/requirements_trace.py                 # summary: defined vs tracked vs passing
  python Skill/tester/scripts/requirements_trace.py --inventory     # (re)write references/requirements-inventory.md
  python Skill/tester/scripts/requirements_trace.py --story ST-010  # every requirement of a story and its status;
                                                                    # exit code 1 if any is not passing yet
"""
import argparse
import re
import sys
from collections import OrderedDict
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
REQSEC = ROOT / "ReqSec"
COVERAGE_MAP = ROOT / "Skill" / "tester" / "references" / "coverage-map.md"
INVENTORY = ROOT / "Skill" / "tester" / "references" / "requirements-inventory.md"
BACKLOG = ROOT / "Docs" / "delivery" / "backlog.md"

# SRCH-05.1, ID-02.0, API-10.3, V2-OWN-01.3, UX-INV-05, AC-ID-02.a, EVT-01
ID = r"[A-Z][A-Z0-9]{1,5}(?:-[A-Z]{1,4})?-[0-9X]{1,3}(?:\.(?:[0-9]{1,3}|[a-z]))?[a-z]?"
ID_PATTERN = re.compile(rf"\b{ID}\b")
# ID-01..05, LOC-01..01.9, API-10.1–10.5, API-10.1-10.5, SQ-1..9
RANGE_PATTERN = re.compile(rf"\b({ID})\s*(?:\.\.|–|—)\s*((?:[A-Z][A-Z0-9-]*-)?[0-9]{{1,3}}(?:\.[0-9]{{1,3}})?)\b")
# "| SRCH-05.1 | text |" and "| NFR-01 Search latency | text |" (ID and its title in one cell)
TABLE_ID_ROW = re.compile(rf"^\|\s*\**({ID})\**(?:\s[^|]*)?\|(.*)$")
# "- DB-01.1 OTP code: ..." (rule lists in 03)
BULLET_ID_ROW = re.compile(rf"^-\s+\**({ID})\**\s+(.*)$")
# "AC-ID-05.a: Given a deletion request, ..." (acceptance criteria in 01)
ACCEPTANCE_ROW = re.compile(r"^(AC-[A-Z]{1,6}-[0-9]{1,3}\.[a-z]):\s+(.*)$")
# A cell of IDs starts with one, or with a document section: "02 §4.2 (Home), UX-WEB-01"
ID_CELL = re.compile(rf"(?:{ID}\b|0[0-9] §)")
PASSING = {"AUTO_PASS", "MANUAL_PASS"}
ID_COLUMNS = {"ID", "IDs", "Journey"}
TEST_STATUSES = ["AUTO_PASS", "MANUAL_PASS", "FAIL", "RETEST", "NONE"]
BUILD_STATUSES = ["NOT_BUILT", "PARTIAL", "BUILT", "FLAGGED_OFF"]


def split_id(requirement_id):
    """'API-10.3' -> ('API', [10, 3]); 'UX-INV-05' -> ('UX-INV', [5])."""
    prefix, _, number = requirement_id.rpartition("-")
    parts = re.findall(r"[0-9]+", number)
    return prefix, [int(part) for part in parts]


def expand_range(start, end):
    """All IDs from start to end at the same depth, e.g. API-10.1–10.5 -> API-10.1 ... API-10.5."""
    prefix, start_numbers = split_id(start)
    end = end.rpartition("-")[2] if "-" in end else end
    end_numbers = [int(part) for part in re.findall(r"[0-9]+", end)]
    width = len(start.rpartition("-")[2].split(".")[0])
    if len(start_numbers) == 1 and len(end_numbers) == 1:
        return [f"{prefix}-{n:0{width}d}" for n in range(start_numbers[0], end_numbers[0] + 1)]
    if len(start_numbers) == 2 and len(end_numbers) == 2 and start_numbers[0] == end_numbers[0]:
        major = f"{start_numbers[0]:0{width}d}"
        return [f"{prefix}-{major}.{n}" for n in range(start_numbers[1], end_numbers[1] + 1)]
    if len(start_numbers) == 1 and len(end_numbers) == 2:  # LOC-01..01.9 = LOC-01 and LOC-01.1 … 01.9
        major = f"{start_numbers[0]:0{width}d}"
        return [f"{prefix}-{major}"] + [f"{prefix}-{major}.{n}" for n in range(1, end_numbers[1] + 1)]
    return [start]


def ids_in(text):
    """Every ID in a piece of text, with ranges expanded."""
    found = set(ID_PATTERN.findall(text))
    for start, end in RANGE_PATTERN.findall(text):
        found.update(expand_range(start, end))
    return found


def read_requirements():
    """ID -> (document, section, short text) for every table row, rule bullet or acceptance criterion."""
    requirements = OrderedDict()
    for document in sorted(REQSEC.glob("0*.md")):
        section = ""
        for line in document.read_text(encoding="utf-8").splitlines():
            if line.startswith("#"):
                section = line.lstrip("#").strip()
                continue
            match = TABLE_ID_ROW.match(line) or BULLET_ID_ROW.match(line) or ACCEPTANCE_ROW.match(line)
            if match and match.group(1) not in requirements:
                text = re.sub(r"\s+", " ", match.group(2).split("|")[0]).strip(" *")
                requirements[match.group(1)] = (document.name[:2], section, text)
    return requirements


def id_cell_of(cells, id_column):
    """The row's cell of IDs. A row that starts with a name has them in the next cell, also under an "ID" header."""
    own, following = cells[id_column], cells[id_column + 1] if id_column + 1 < len(cells) else ""
    return following if not ID_CELL.match(own) and ID_CELL.match(following) else own


def read_coverage():
    """
    ID -> [(build, test), ...] for every coverage-map row that names it in its ID column ("ID", "IDs" or
    "Journey"; ranges expanded). IDs mentioned in behaviour or notes text don't count: "guest scope arrives with
    API-70.7" says nothing about API-70.7 being built.
    """
    coverage = {}
    id_column = None
    for line in COVERAGE_MAP.read_text(encoding="utf-8").splitlines():
        if not line.startswith("|"):
            id_column = None  # the next table starts with its own header
            continue
        if line.startswith("|---"):
            continue
        cells = [cell.strip() for cell in line.strip().strip("|").split("|")]
        if id_column is None:
            id_column = next((i for i, cell in enumerate(cells) if cell in ID_COLUMNS), 0)
            continue
        test = next((cell for cell in cells if cell in TEST_STATUSES), None)
        build = next((cell for cell in cells if cell in BUILD_STATUSES), None)
        if test is None:
            continue
        for requirement_id in ids_in(id_cell_of(cells, id_column)):
            coverage.setdefault(requirement_id, []).append((build, test))
    return coverage


def status_of(requirement_id, coverage):
    """
    Coverage of exactly this ID. A parent row does not vouch for a sub-requirement (ID-02 sign-in says nothing
    about ID-02.0 consents): map rows name sub-IDs explicitly, or use a range (ID-02.1..02.2). When several rows
    name the ID, the worst one counts: it passes only when every row naming it passes.
    """
    rows = coverage.get(requirement_id)
    if not rows:
        return None, None
    return next((row for row in rows if row[1] not in PASSING), rows[0])


def summary(requirements, coverage):
    tracked = [i for i in requirements if status_of(i, coverage)[1]]
    passing = [i for i in requirements if status_of(i, coverage)[1] in PASSING]
    print(f"Requirements defined in ReqSec: {len(requirements)}")
    print(f"Tracked in the coverage map:    {len(tracked)}")
    print(f"Passing (AUTO/MANUAL_PASS):     {len(passing)}")
    print(f"Not tracked yet:                {len(requirements) - len(tracked)}"
          " (run --inventory; add map rows as stories are built)")


def write_inventory(requirements, coverage):
    lines = [
        "# Requirement inventory (generated)",
        "",
        "Every requirement ID defined in `ReqSec/0*.md`, with its status in the coverage map. **Generated by**",
        "`python Skill/tester/scripts/requirements_trace.py --inventory`; do not edit by hand. The tester re-runs it",
        "at the start of every session (tester SKILL.md, project rules).",
        "",
    ]
    tracked = sum(1 for i in requirements if status_of(i, coverage)[1])
    passing = sum(1 for i in requirements if status_of(i, coverage)[1] in PASSING)
    lines += [f"**{len(requirements)} requirements; {tracked} tracked in the coverage map; {passing} passing.**", ""]
    current_document = None
    for requirement_id, (document, section, text) in requirements.items():
        if document != current_document:
            current_document = document
            lines += ["", f"## ReqSec/{document}", "", "| ID | Section | Requirement | Build | Test |", "|---|---|---|---|---|"]
        build, test = status_of(requirement_id, coverage)
        short_text = (text[:110] + "…") if len(text) > 110 else text
        short_text = short_text.replace("|", "/")
        lines.append(f"| {requirement_id} | {section[:40]} | {short_text} | {build or '-'} | {test or 'NOT TRACKED'} |")
    INVENTORY.write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\n")
    print(f"Wrote {INVENTORY.relative_to(ROOT)}")


def story_requirements(story):
    for line in BACKLOG.read_text(encoding="utf-8").splitlines():
        if line.startswith(f"| {story} |"):
            return sorted(ids_in(line.split("|")[3]))
    sys.exit(f"{story} is not in {BACKLOG.relative_to(ROOT)}")


def check_story(story, requirements, coverage):
    requirement_ids = story_requirements(story)
    print(f"{story}: {len(requirement_ids)} requirement IDs from the backlog row\n")
    if not requirement_ids:
        print("No requirement IDs in the backlog row: cite them (e.g. 05 §3 -> its IDs) before the story can be DONE.")
        return 1
    print("| ID | Defined in | Build | Test |")
    print("|---|---|---|---|")
    not_passing = []
    for requirement_id in requirement_ids:
        build, test = status_of(requirement_id, coverage)
        defined = f"ReqSec/{requirements[requirement_id][0]}" if requirement_id in requirements else "(not a table row)"
        print(f"| {requirement_id} | {defined} | {build or '-'} | {test or 'NOT TRACKED'} |")
        if test not in PASSING:
            not_passing.append(requirement_id)
    if not_passing:
        print(f"\nNot passing yet: {', '.join(not_passing)} -> the story cannot be DONE")
        return 1
    print("\nEvery requirement of the story is passing.")
    return 0


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--inventory", action="store_true", help="write references/requirements-inventory.md")
    parser.add_argument("--story", help="check one story, e.g. ST-010")
    arguments = parser.parse_args()
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")  # Windows consoles default to cp1252
    requirements, coverage = read_requirements(), read_coverage()
    if arguments.story:
        sys.exit(check_story(arguments.story, requirements, coverage))
    if arguments.inventory:
        write_inventory(requirements, coverage)
    summary(requirements, coverage)


if __name__ == "__main__":
    main()
