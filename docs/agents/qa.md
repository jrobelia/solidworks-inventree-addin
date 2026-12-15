# QA

Extends `/workflow:qa` with this repo's setup and steps. Templates live in [qa/](qa/).

## Where it runs

QA that needs a build or SolidWorks runs on Jon's computer (default folder `C:\SoftwareProjects\Solidworks Inventree Add-In`), in a separate git worktree. Code changes run in cloud threads.

## Size the walk (step 3)

- Group the changes by feature area in `GLOSSARY.md` names (Task Pane, Settings, Create Part, BOM Compare): user-facing surfaces (XAML, ViewModels, `Config/` types that affect Mapping Health or gating, new ADRs), removed controls, changed gating.
- Host-only behaviour (document events, Task Pane hosting, live server writes) always gets a step unless a live check proved it.
- Plan format, edge cases and diff-to-test signals: [qa/TEST-PLAN.md](qa/TEST-PLAN.md), [qa/CHECKLIST.md](qa/CHECKLIST.md).
- Run [qa/PREFLIGHT.md](qa/PREFLIGHT.md) before the walk. A failed build or test run stops QA.

## Walk (step 4)

- A GUI retest after a fix needs SolidWorks closed, a rebuild and a relaunch.
- When a group passes, apply `qa-verified` to its issues. When steps were skipped, ask first.

## Report (step 5)

A fail that states a visual or wording preference also gets one comment on issue #413 "Design language review": the preference in one line, plus a link to the finding. `design-language.md` changes only in a deliberate pass the user starts, with that issue as its input.

Merge per [pr-conventions.md](pr-conventions.md) `## Merging`.
