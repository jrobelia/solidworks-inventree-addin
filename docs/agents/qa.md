# QA

Extends `/workflow:qa` with this repo's setup and steps. Templates live in [qa/](qa/).

## Where it runs

QA that needs a build or SolidWorks runs on Jon's computer (default folder `C:\SoftwareProjects\Solidworks Inventree Add-In`). Code changes run in cloud threads. All QA files live in that folder's `.scratch\qa\`:

- `build\` is the one QA worktree, shared by every PR. SolidWorks loads the add-in from the registered path, and a dev registration lasts until Jon runs the installer, so this folder is registered once and reused. Check out the commit under test there (a PR's head, or a branch that combines several PRs) with `git checkout --detach <commit>`. If the folder is missing, create it from the main folder with `git worktree add --detach .scratch\qa\build <commit>`.
- `pr-<numbers>\` holds one run's findings, pictures and probes, such as `pr-410-411`. PRs tested together share one.

## Size the walk (step 3)

- Group the changes by feature area in `GLOSSARY.md` names (Task Pane, Settings, Create Part, BOM Compare): user-facing surfaces (XAML, ViewModels, `Config/` types that affect Mapping Health or gating, new ADRs), removed controls, changed gating.
- Host-only behaviour (document events, Task Pane hosting, live server writes) always gets a step unless a live check proved it.
- Step format, GUI coverage and diff-to-test signals: [qa/TEST-PLAN.md](qa/TEST-PLAN.md). Common edge cases: [qa/CHECKLIST.md](qa/CHECKLIST.md).
- Run [qa/PREFLIGHT.md](qa/PREFLIGHT.md) before the walk.

## Walk (step 4)

- A GUI retest after a fix needs SolidWorks closed, a rebuild and a relaunch.
- When a group passes, apply `qa-verified` to its issues. When steps were skipped, ask first.

## Report (step 5)

A fail that states a visual or wording preference also gets one comment on issue #413 "Design language review": the preference in one line, plus a link to the finding. `design-language.md` changes only in a deliberate pass the user starts, with that issue as its input.

Merge per [pr-conventions.md](pr-conventions.md) `## Merging`.
