# itsNearby decision log

Decisions made after the requirement set (`ReqSec/`). Newest first. Format: `Skill/product-owner/SKILL.md`.

## DEC-001 No branch protection on `main` for now   (2026-11-29)
Status: APPROVED (by owner)
Question: GitHub returns 403 for branch protection on a free private repository ("Upgrade to GitHub Pro or make this repository public"). Should we pay for GitHub Pro, make the repository public, or go without protection?
Decision: Go without enforced branch protection for now. Working rule instead: **never merge a PR whose CI is red**, and never push directly to `main`; every change goes through a PR with architect review.
Rationale / citations: ARC-08.3 (CI gates), backlog Definition of Done §2 and §4. A public repository would expose the codebase; Pro is not yet needed with a single developer.
Affects: ST-006 (branch-protection part dropped from its scope), every PR merge.
Revisit when: a second person gets write access, or staging deploys run automatically from `main` (ST-084), whichever comes first.
