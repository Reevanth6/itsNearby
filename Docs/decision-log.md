# itsNearby decision log

Decisions made after the requirement set (`ReqSec/`). Newest first. Format: `Skill/product-owner/SKILL.md`.

## DEC-002 Repository public for now; still no branch protection   (2026-11-29)
Status: APPROVED (by owner)
Question: The owner made the repository public (no GitHub Pro for now). That makes branch protection free. Should it be turned on while public? Should commits use the GitHub no-reply email instead of a personal one?
Decision: The repository stays **public until development is done**, then goes private again. Branch protection stays **off** (DEC-001 still applies: never merge on red). The commit email stays unchanged.
Rationale / citations: owner decision. The history was checked for secrets before it went public: none found, only dev-only placeholder credentials. Anything pushed while public stays public, because forks and clones keep it.
Affects: everything pushed from now on, including ReqSec and the product docs. CI now uses `permissions: contents: read` (ST-006).
Revisit when (make the repository private, at the first of these): before ST-084 (staging infra); before committing anything business-confidential (lawyer feedback, vendor contracts or pricing, partner data); at the latest when launch-readiness work starts (ST-085) and before any public announcement or store listing.

## DEC-001 No branch protection on `main` for now   (2026-11-29)
Status: APPROVED (by owner)
Question: GitHub returns 403 for branch protection on a free private repository ("Upgrade to GitHub Pro or make this repository public"). Should we pay for GitHub Pro, make the repository public, or go without protection?
Decision: Go without enforced branch protection for now. Working rule instead: **never merge a PR whose CI is red**, and never push directly to `main`; every change goes through a PR with architect review.
Rationale / citations: ARC-08.3 (CI gates), backlog Definition of Done §2 and §4. A public repository would expose the codebase; Pro is not yet needed with a single developer.
Affects: ST-006 (branch-protection part dropped from its scope), every PR merge.
Revisit when: a second person gets write access, or staging deploys run automatically from `main` (ST-084), whichever comes first.
