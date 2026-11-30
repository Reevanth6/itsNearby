# Product discovery

A continuous loop that looks for new features and improvements. Each one has to be backed by evidence and clear the product owner's review before it reaches the owner. **Nothing enters a backlog without the owner's decision.**

## Who does what

| Role | Skill | Job |
|---|---|---|
| Researcher | [researcher](../../Skill/researcher/SKILL.md) | Scans competitors, customer and provider pain points, Bengaluru context, language, regulation and technology. Records sourced **findings** and raises raw **ideas**. |
| Business analyst | [business-analyst](../../Skill/business-analyst/SKILL.md) | Validates ideas (duplicates, evidence, invariants, strategy), analyses impact and cost, scores them (RICE), drafts the first story and puts the best ones in the **review pack**. |
| Product owner | [product-owner](../../Skill/product-owner/SKILL.md) | Reviews each proposal against the requirements, ADRs and release plan (AGREE / ADJUST / OBJECT). Adds owner-approved ideas to the future backlog. |
| **Owner (you)** | — | Decides: approve (release, priority), defer, reject, or ask for more research. |

```
Researcher ──findings, ideas──► Business analyst ──proposals──► Product owner review ──► Owner decides
    ▲                                  │                                                     │
    └────── research requests ◄────────┘          APPROVED → Docs/delivery/future-backlog.md → stories when the release starts
```

## Files

| File | What it holds |
|---|---|
| [review-pack.md](review-pack.md) | **Your inbox.** At most 5 proposals awaiting your decision, plus dropped ideas and a short market pulse |
| [ideas.md](ideas.md) | Every idea, its status, the BA's validation, your decision; research requests |
| [research-log.md](research-log.md) | Every finding with its sources and confidence; theme rotation |
| [../delivery/future-backlog.md](../delivery/future-backlog.md) | Approved ideas waiting for their release to be expanded into stories |

## Deciding

- **In Claude Code:** say *"review the discovery pack"*. The business analyst walks you through each proposal and records your decisions. The product owner adds approved ones to the future backlog.
- **By hand:** fill in a proposal's `Decision (owner):` line. The next background cycle records it.

## Running it

**On demand:** ask Claude to *"run a research cycle on <topic>"* (researcher) or *"validate the new ideas"* (business analyst).

**In the background:** [discovery-cycle.ps1](../../Skill/business-analyst/scripts/discovery-cycle.ps1) runs one full cycle unattended: researcher → business analyst → product owner review.

- **Where it works:** a separate git worktree (`..\itsNearby-discovery`, branch `discovery/pipeline`), so it never touches your checkout. Each cycle merges `origin/main` in first and commits its results locally. It **never pushes**.
- **What it may do:** each stage is a headless Claude Code run that can read the repository, search the web and edit only `Docs/discovery/` (the product owner stage may also edit `Docs/delivery/future-backlog.md`). Anything else is denied. Each stage has a spend cap.
- **Notifications:** when new proposals are waiting, it shows a Windows notification.
- **Logs:** `%LOCALAPPDATA%\itsNearby\discovery\logs`.

```powershell
# One cycle now
powershell -ExecutionPolicy Bypass -File Skill\business-analyst\scripts\discovery-cycle.ps1
# Schedule it (Windows Task Scheduler, your user, runs while you're signed in; catches up after the laptop was off)
powershell -ExecutionPolicy Bypass -File Skill\business-analyst\scripts\discovery-cycle.ps1 -Register -Days Monday,Wednesday,Friday -At 09:17
# Stop it
powershell -ExecutionPolicy Bypass -File Skill\business-analyst\scripts\discovery-cycle.ps1 -Unregister
```

The skills must be on `origin/main` before the first background cycle, because the worktree is created from it. To try it from another branch, pass `-BaseRef <branch>`.

**Getting the results into `main`:** merge `discovery/pipeline` like any other branch (docs only, so the architect hook skips it). While the repository is public, everything you push is public, including competitor research and future plans.
