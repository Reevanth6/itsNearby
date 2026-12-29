"""ST-116, BUG-044: promtool cases for an alert rule that reads several measures of one process.

PromQL's `or` drops a series on its right whose labels match one on its left, whatever the metric's name, so
`max(a or b)` over two gauges of one worker reads `a` alone. Prints what promtool reads, for the rule and the
measures below: `rules` (the rule's query from rules.yaml, as a recording rule) or `tests` (each measure late with the
others at 0, and the query must give the late one). Used by observability-check.sh.
"""
import re
import sys

RULE = "itsnearby-claim-evidence-retention-late"
MEASURES = [
    "provider_claim_evidence_oldest_due_seconds",
    "provider_claim_evidence_oldest_undated_seconds",
    "provider_claim_words_oldest_due_seconds",
    "provider_claim_draft_oldest_late_seconds",
    "provider_claim_listing_draft_oldest_due_seconds",
]
THREE_DAYS = 259200


def query_of(rules, uid):
    """The rule's own `expr`, which stands on one line in single quotes."""
    rule = rules.split(f"- uid: {uid}\n", 1)[1].split("- uid: ", 1)[0]
    return re.search(r"expr: '(.*)'", rule).group(1)


def rules_file(query):
    return f"groups:\n  - name: checked\n    rules:\n      - record: checked\n        expr: '{query}'\n"


def tests_file():
    lines = ["rule_files: [rules.yml]", "evaluation_interval: 1m", "tests:"]
    for late in MEASURES:
        lines += ["  - interval: 1m", f"    name: {late} alone", "    input_series:"]
        for measure in MEASURES:
            value = THREE_DAYS if measure == late else 0
            lines += [
                f"      - series: '{measure}{{job=\"itsnearby-worker\", instance=\"one\"}}'",
                f"        values: '{value}x5'",
            ]
        lines += [
            "    promql_expr_test:",
            "      - expr: checked",
            "        eval_time: 3m",
            f"        exp_samples: [{{ labels: 'checked', value: {THREE_DAYS} }}]",
        ]
    return "\n".join(lines) + "\n"


if __name__ == "__main__":
    rules_path, wanted = sys.argv[1:]
    with open(rules_path, encoding="utf-8") as source:
        print(rules_file(query_of(source.read(), RULE)) if wanted == "rules" else tests_file(), end="")
