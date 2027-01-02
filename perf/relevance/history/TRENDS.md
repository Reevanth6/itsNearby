# Relevance trends

One row per corpus run, newest first. Written by `perf/relevance/evaluate.mjs`; see `perf/relevance/README.md`.

| Date | Git sha | Corpus | Queries (judged by a person) | Pass rate (reference) | nDCG@10 | Verdict | Note |
|---|---|---|---|---|---|---|---|
| 2027-01-02 | 9ee876a2 | 50dba23c5e61 | 289 (0) | 99 % (99 %) | 0.817 | ok | BUG-089, BUG-090: the final form, on main with BUG-091 |
| 2027-01-02 | 483f6dd2 | 3aa09d9fe2b8 | 286 (0) | 98.6 % (98.6 %) | 0.816 | ok | BUG-089, BUG-090: a place read stops when it has enough; ties at the cut by id |
| 2027-01-01 | 4d9f6d13 | 50dba23c5e61 | 289 (0) | 99 % (98.3 %) | 0.817 | ok | BUG-091: a second look leaves out "products" and "items" when no category is named |
| 2027-01-01 | fc06b2fb | 50dba23c5e61 | 289 (0) | 98.3 % (none) | 0.812 | ok: first run of corpus version 50dba23c5e61: nothing to compare with | BUG-091: before the fix, with three queries of general words, as the reference |
| 2026-12-31 | ddf85c41 | 3aa09d9fe2b8 | 286 (0) | 98.6 % (98.3 %) | 0.816 | ok | BUG-094: "lock repair" asks for a locksmith too (migration 0090 complete) |
| 2026-12-31 | 9e5a1e48 | 3aa09d9fe2b8 | 286 (0) | 98.3 % (97.6 %) | 0.813 | ok | BUG-094: "lock" and "brush" know the longer words they stand in (migration 0090) |
| 2026-12-31 | 15b1e006 | 3aa09d9fe2b8 | 286 (0) | 97.6 % (none) | 0.803 | ok: first run of corpus version 3aa09d9fe2b8: nothing to compare with | BUG-094: before the fix, with seven lock and brush queries, as the reference |
| 2026-12-31 | 09e59c90 | bd9750704cec | 279 (0) | 98.9 % (98.9 %) | 0.816 | ok | ST-060 Q6: an offer comes first when it names what was asked for (DEC-114) |
| 2026-12-31 | 2f96a3b6 | bd9750704cec | 279 (0) | 98.9 % (none) | 0.771 | ok: first run of corpus version bd9750704cec: nothing to compare with | ST-060 Q6: before an offer has to name what was asked for (DEC-114) |
| 2026-12-31 | 05fccb4b | df910f62b54e | 277 (0) | 97.5 % (none) | 0.77 | ok: first run of corpus version df910f62b54e: nothing to compare with | ST-060 Q6: the seed carries what the indexer writes; before the ranking change |
| 2026-12-30 | a24f7868 | a6aa4aa037d0 | 272 (0) | 99.3 % (98.9 %) | 0.784 | ok | BUG-085: a word inside a longer one is no misspelling |
| 2026-12-30 | 568386c5 | a6aa4aa037d0 | 272 (0) | 98.9 % (none) | 0.782 | ok: first run of corpus version a6aa4aa037d0: nothing to compare with | BUG-085: before the fix, with two cement queries, as the reference |
| 2026-12-30 | 1b3868f1 | 05c3e70dc25c | 276 (0) | 98.6 % (none) | 0.776 | ok: first run of corpus version 05c3e70dc25c: nothing to compare with | ST-060 Q6: offers outside their shop's trade, descriptions and attributes; no ranking change |
| 2026-12-30 | 93f879ef | dfb9a89c2b94 | 270 (0) | 99.3 % (99.3 %) | 0.787 | ok |  |
| 2026-12-30 | 4d3873e4 | dfb9a89c2b94 | 270 (0) | 99.3 % (none) | 0.787 | ok: first run of corpus version dfb9a89c2b94: nothing to compare with | BUG-084: words only the listings know; two new queries |
| 2026-12-29 | 349a3456 | 2e4841dce384 | 268 (0) | 99.3 % (97.8 %) | 0.787 | ok | DEC-110: shops with premises first; common words name nothing; two edits from 10 letters |
| 2026-12-29 | 883e4c96 | 2e4841dce384 | 268 (0) | 97.8 % (95.9 %) | 0.781 | ok | DEC-110: shop words, shops listed first, and a second look when nothing is found |
| 2026-12-29 | 2e66a5ec | 2e4841dce384 | 268 (0) | 95.9 % (none) | 0.765 | ok: first run of corpus version 2e4841dce384: nothing to compare with | DEC-110: before the change, the corpus with its 15 new queries, as its reference |
| 2026-12-29 | 70d9ab41 | abf290ebd8d3 | 253 (0) | 98 % (none) | 0.779 | ok: first run of corpus version abf290ebd8d3: nothing to compare with | ST-119: the seed's stock is fresh again (BUG-041's 1 day); a new corpus version |
| 2026-12-28 | 5322716d | 0f619594d7f8 | 253 (0) | 97.6 % (98 %) | 0.775 | ok | ST-119: open serious reports and completeness in the ranking, the plain read |
| 2026-12-25 | 7e1dca1a | 0f619594d7f8 | 253 (0) | 98 % (98 %) | 0.779 | ok |  |
| 2026-12-25 | 01dd0a39 | 0f619594d7f8 | 253 (0) | 98 % (none) | 0.779 | ok: first run of corpus version 0f619594d7f8: nothing to compare with | ST-113: the first run of the corpus with rental searches, as its reference |
| 2026-12-25 | 6ff056a0 | a3d2c7728e5f | 240 (0) | 97.9 % (97.9 %) | 0.772 | ok | ST-113: rental words; the corpus of before must not move |
| 2026-12-24 | 3dd13049 | a3d2c7728e5f | 240 (0) | 97.9 % (none) | 0.772 | ok: first run of corpus version a3d2c7728e5f: nothing to compare with | The first run of corpus a3d2c7728e5f (ST-060 slice 6), as its reference |
| 2026-12-17 | 205f6ce | 2552b1153e21 | 219 (0) | 98.2 % (98.2 %) | 0.784 | ok | ST-051 slice 4b: the BRANCH document source and the card name; the seeded corpus must not move |
| 2026-12-13 | cef46ac | 2552b1153e21 | 219 (0) | 98.2 % (98.2 %) | 0.784 | ok |  |
| 2026-12-12 | 4377407 | 2552b1153e21 | 219 (0) | 98.2 % (89.5 %) | 0.784 | ok | ST-034 migration 0030: query vocabulary for words no document holds |
| 2026-12-12 | 513ebdc | 2552b1153e21 | 219 (0) | 89.5 % (none) | 0.703 | warn: first run of corpus version 2552b1153e21: nothing to compare with; pass rate 89.5 % is under the NFR-05 90 % | ST-035 queryPlace: after the code, with eh-053/eh-054 grading the city-wide fan installer (e7efe36) |
| 2026-12-12 | 53fcb4a | c7a44f8c2fae | 219 (0) | 89 % (88.6 %) | 0.702 | warn: pass rate 89 % is under the NFR-05 90 % |  |
| 2026-12-12 | a56ef70 | c7a44f8c2fae | 219 (0) | 88.6 % (none) | 0.7 | warn: first run of corpus version c7a44f8c2fae: nothing to compare with; pass rate 88.6 % is under the NFR-05 90 % | ST-035 queryPlace: before the code; eh-053 and eh-054 should fail |
| 2026-12-12 | 07ccd04 | 91e510977999 | 219 (0) | 89.5 % (none) | 0.699 | warn: first run of corpus version 91e510977999: nothing to compare with; pass rate 89.5 % is under the NFR-05 90 % | ST-035 queryPlace: before the code (hs-057 and hs-058 added; hs-057 should fail) |
| 2026-12-11 | 5241301 | a552be4cb7b3 | 217 (0) | 89.4 % (89.4 %) | 0.702 | warn: pass rate 89.4 % is under the NFR-05 90 % | DEC-025 tuning round: after |
| 2026-12-11 | d1d3c7c | a552be4cb7b3 | 217 (0) | 89.4 % (89.4 %) | 0.702 | warn: pass rate 89.4 % is under the NFR-05 90 % | DEC-025 tuning round: before |
| 2026-12-09 | 458dae1 | a552be4cb7b3 | 217 (0) | 89.4 % (89.4 %) | 0.702 | warn | ST-034 DEC-024: tuned search SQL |
| 2026-12-09 | e05e37e | a552be4cb7b3 | 217 (0) | 89.4 % (none) | 0.702 | warn | ST-034 reference run, before the corpus gaps are worked |
