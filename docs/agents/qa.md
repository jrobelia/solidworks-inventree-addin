# QA

Extends `/workflow:qa` with this repo's setup and steps. Templates live in [qa/](qa/).

## Overrides

- QA can start from recently closed issues or the current diff when no PR exists (`## Orient`).
- Findings live in the run's ledger, not on the PR, and a fail need not be fixed in the PR: the disposition pass can file, wontfix or park it, and only blocking findings hold the merge (`## Disposition pass`).

## Where it runs

QA that needs a build or SolidWorks runs on the user's computer (default folder `C:\SoftwareProjects\Solidworks Inventree Add-In`) through Remote Control, in a separate git worktree so the user's other local sessions are undisturbed. Code changes run in cloud threads.

## Orient

- Pick the source of truth, in order: the open PR for the current branch, recently closed issues without the `qa-verified` label, the current diff. Confirm the pick with the user. When more than about 20 closed issues qualify, give the count and ask the user to narrow the scope. Ask before including unlinked changes in the diff, or a branch's unrelated changes.
- Read the diff to find what changed, grouped by feature area in `GLOSSARY.md` names (Task Pane, Settings, Create Part, BOM Compare): user-facing surfaces (XAML, ViewModels, `Config/` types that affect Mapping Health or gating, new ADRs), removed controls, changed gating.
- Host-only behaviour (document events, Task Pane hosting, live server writes) always gets a step unless a live check proved it.
- Every step the user reads is a GUI action and an observable result in `GLOSSARY.md` terms. Source paths, diff hunks and line numbers stay in the agent's notes.

## Run folder

Create `.scratch/qa/<run>/`, where `<run>` is `pr-<N>`, `issue-<N>` (first issue when several), or the branch slug. It holds the approved plan (`plan.md`) and the findings ledger (`findings.md`, format in [qa/FINDINGS.md](qa/FINDINGS.md)). A pass that stops mid-walk resumes from them.

## Plan

- One issue per Test Group; merge issues only when they share a surface. A changed surface no issue covers gets its own group, named after the surface.
- At least one edge case per feature area ([qa/CHECKLIST.md](qa/CHECKLIST.md)). Sizing, formats and diff-to-test signals: [qa/TEST-PLAN.md](qa/TEST-PLAN.md).
- Present the compact plan in the chat, outside any question dialog; one approval covers groups and steps. Save it to `plan.md`.

## Preflight

Run [qa/PREFLIGHT.md](qa/PREFLIGHT.md) before the walk. A failed build or test run stops QA.

## Walk

- Print the Severity Guide from [qa/CHECKLIST.md](qa/CHECKLIST.md), then start.
- Step-by-step is the default. Number steps `Step k/M` across all groups, in the format in [qa/TEST-PLAN.md](qa/TEST-PLAN.md); a skipped step still advances `k`, so `M` stays fixed. Group-at-a-time is the user's choice, and only for observation-only, independent steps: a step that writes to InvenTree, changes a document, depends on a prior step or retests a failure is always walked alone. Any answer other than all-pass returns that group to step-by-step.
- On a fail, ask severity (P0–P3) and fix-now or defer in one question; fix-now is the user's call. Record the finding in the ledger before moving on. A GUI retest after a fix needs SolidWorks closed, a rebuild and a relaunch. After a green retest of the failed step, and of any same-surface steps it casts doubt on, mark the finding `fixed (<commit>)` and resume on the same `k`; a fix-now that does not land goes back to `pending`.
- When a group passes, apply `qa-verified` to its issues. When steps were skipped, ask first.

## Disposition pass

After the walk, each pending finding gets one disposition, confirmed by the user:

- **fix-now**: fixed and retested in this pass.
- **file**: an issue per [qa/BUG-REPORT.md](qa/BUG-REPORT.md), labelled `bug,needs-triage`, after the duplicate check; findings that share a root cause share an issue.
- **wontfix**: filed, labelled `bug,wontfix`, and closed with the reason, so the decision is searchable.
- **park**: no record beyond the ledger.

Wontfix and park never block the merge; when the user gives either to a finding proposed as blocking, confirm the block is dropped. When a finding's root cause is the pipeline itself (a missing test, a review that should have caught it), name it as a process-improvement candidate in one line.

A finding that states a visual or wording preference also gets one comment on issue #413 "Design language review": the preference in one line, plus a link to the finding. `design-language.md` changes only in a deliberate pass the user starts, with that issue as its input.

## Finish

With no blocking finding left, mark the PR ready and ask to merge. With one left, keep the PR in draft, summarise the blocking findings, and stop; merge per [pr-conventions.md](pr-conventions.md) `## Merging`. Close with a summary from the ledger: steps passed, failed and skipped; findings by disposition; `qa-verified` issues; issues filed; PR status.
