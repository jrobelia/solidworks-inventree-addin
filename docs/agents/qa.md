# QA

Extends `/workflow:qa` with this repo's setup and steps. Templates live in [qa/](qa/).

## Where it runs

QA that needs a build or SolidWorks runs on Jon's computer (default folder `C:\SoftwareProjects\Solidworks Inventree Add-In`), in a separate git worktree. Code changes run in cloud threads.

## Size the walk (step 1)

- Read the PR diff to find what changed, grouped by feature area in `GLOSSARY.md` names (Task Pane, Settings, Create Part, BOM Compare): user-facing surfaces (XAML, ViewModels, `Config/` types that affect Mapping Health or gating, new ADRs), removed controls, changed gating.
- Host-only behaviour (document events, Task Pane hosting, live server writes) always gets a step unless a live check proved it.
- One issue per Test Group; merge issues only when they share a surface. A changed surface no issue covers gets its own group, named after the surface.
- At least one edge case per feature area ([qa/CHECKLIST.md](qa/CHECKLIST.md)). Sizing, formats and diff-to-test signals: [qa/TEST-PLAN.md](qa/TEST-PLAN.md).
- Every step the user reads is a GUI action and an observable result in `GLOSSARY.md` terms. Source paths, diff hunks and line numbers stay in the agent's notes.
- Present the compact plan in the chat, outside any question dialog; one approval covers groups and steps.
- Run [qa/PREFLIGHT.md](qa/PREFLIGHT.md) before the walk. A failed build or test run stops QA.

## Walk (step 2)

- Number steps `Step k/M` across all groups, in the format in [qa/TEST-PLAN.md](qa/TEST-PLAN.md); a skipped step still advances `k`, so `M` stays fixed.
- A GUI retest after a fix needs SolidWorks closed, a rebuild and a relaunch.
- When a group passes, apply `qa-verified` to its issues. When steps were skipped, ask first.

## Report (step 3)

A fail that states a visual or wording preference also gets one comment on issue #413 "Design language review": the preference in one line, plus a link to the finding. `design-language.md` changes only in a deliberate pass the user starts, with that issue as its input.

Merge per [pr-conventions.md](pr-conventions.md) `## Merging`.
