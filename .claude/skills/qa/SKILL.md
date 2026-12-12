---
name: qa
description: Verify the current branch through the SolidWorks InvenTree Add-In GUI with a minimal test plan the engineer walks step by step.
disable-model-invocation: true
---

# QA

Human-in-the-loop verification for the SolidWorks InvenTree Add-In. QA sits after `/build` and is the last stop before merge; see `docs/agents/workflow.md`.

QA orients from the current branch, builds a minimal GUI-focused test plan, runs the preflight, walks the user through each step, records every failure in a per-run findings ledger, resolves each finding's disposition with the user (fix-now, file, wontfix, or park), labels verified issues, and merges per `docs/agents/pr-conventions.md` `## Merging` when QA passes and the user says yes.

## References

- [TEST-PLAN.md](TEST-PLAN.md) — group and test plan templates
- [BUG-REPORT.md](BUG-REPORT.md) — failure issue body template
- [FINDINGS.md](FINDINGS.md) — per-run findings ledger format and dispositions
- [PREFLIGHT.md](PREFLIGHT.md) — SolidWorks/build/test/registration preflight
- [CHECKLIST.md](CHECKLIST.md) — severity, step quality, edge cases, anti-patterns
- `docs/agents/domain.md` and `GLOSSARY.md` — domain vocabulary
- `docs/agents/issue-tracker.md` — `gh` CLI conventions
- `docs/agents/triage-labels.md` — label vocabulary
- `docs/agents/pr-conventions.md` `## Merging` — PR merge and issue close-out

## Scope

QA is interactive GUI verification. Every step is a user action in the SolidWorks InvenTree Add-In and an observable result. The agent asks the user to perform and observe. All questions stay in the GUI and domain language; the agent does not ask the user to read source files, diffs, or line numbers.

The agent may inspect the PR diff or `git diff` to understand which GUI surfaces and gating logic changed. The test plan and steps must still be written in GUI and domain language; do not paste source paths, diff hunks, or line numbers into user-facing text.

## 1. Orient

Detect the source of truth for this QA pass. Try, in order: open PR for the current branch, closed issues, current diff.

QA orients from two sources:

- **Issues (why)** — the acceptance criteria and expected behavior the change exists to satisfy.
- **Diff (what)** — the actual files, controls, and gating logic that changed.

Use issues to explain why a behavior must work. Use the diff to decide which GUI surfaces, controls, and edge cases the test plan must cover.

### Open PR for the current branch

1. Read the current branch:
   ```powershell
   git branch --show-current
   ```
2. List open PRs for that branch:
   ```powershell
   gh pr list --state open --json number,title,body,headRefName --head "<branch>"
   ```
3. If one open PR is found, present it and ask: "Found PR #N — orient this QA pass from that PR?"
   - If confirmed:
     - View the PR and extract the issues it closes:
       ```powershell
       gh pr view <number> --json number,title,body,closingIssuesReferences,headRefName,baseRefName
       ```
       If `closingIssuesReferences` is empty, parse `body` for `Closes #N`, `Fixes #N`, or `Relates to #N` references.
     - Fetch the files changed and the diff:
       ```powershell
       gh pr view <number> --json files
       gh pr diff <number> --name-only
       ```
       For large diffs, focus on GUI-relevant files first: XAML files, `UI/` ViewModels and code-behind, `Config/` types that surface in the Settings window or Task Pane, and new ADRs. Read a specific hunk with `git diff origin/<baseRefName>...HEAD -- <path>`.
     - Fetch each referenced issue:
       ```powershell
       gh issue view <number> --json number,title,body,labels,comments
       ```
4. If multiple open PRs are found, list them and ask which to use.
5. If the list is empty, fall back to closed issues.

### Closed issues

List recently closed issues, keeping only those without the `qa-verified` label:

```powershell
gh issue list --state closed --json number,title,body,labels,comments --jq '[.[] | select((.labels | map(.name)) | index("qa-verified") | not)]'
```

If the list is large (more than ~20), surface the count and ask the user to narrow scope. Read each selected issue to extract acceptance criteria.

Use `git diff <merge-base>...HEAD` or `git diff origin/<milestone-branch>...HEAD` to find changed files and diff content for the selected issues. If the branch contains unrelated changes, ask the user to confirm the scope.

If the list is empty, fall back to the current diff.

### Current diff

Run `git diff` and `git status --short`. If unlinked changes are present, ask the user whether to include them. Use the diff scope only when the user says yes.

### Diff summary

After orienting, produce a short internal summary of the changed areas:

1. Group changed files by feature area using the path and filename. Use `GLOSSARY.md` and `docs/agents/domain.md` to name the areas in domain language (Task Pane, Settings, Create Part, BOM Compare, etc.).
2. Note which changes touch user-facing surfaces: XAML files, ViewModels that drive the UI, `Config/` types that affect Mapping Health or gating, and ADRs that describe new behavior.
3. Note new or renamed domain terms, removed controls or options, and changed gating conditions. Look for `-` lines (deletions) in the diff hunk to spot removed controls, commands, or options.

Do not paste the raw file list or diff hunks into user-facing text. Use the domain-area summary to justify additional Test Groups and edge cases, in domain language only.

### Verification handoff

Read the PR's evidence list (`docs/agents/pr-conventions.md` `## PR body`). A behaviour the evidence proves (a test result, a window capture, a live check) needs no walk step. Draft a step for each acceptance item and changed surface the evidence leaves unproven, plus one end-to-end pass of the main workflow the change touches. Host-only behaviour (document events, Task Pane hosting, live server writes) always gets a step unless a live check proved it. Reconcile against the issues and diff, then add any missing changed surface.

### Run folder

Once the pass's anchor is known, create `.scratch/qa/<run>/`, where `<run>` is `pr-<N>` when oriented from a PR, `issue-<N>` when oriented from issues (first issue number when several), or the branch slug when oriented from the diff. The folder holds the approved plan (`plan.md`) and the findings ledger (`findings.md`) — see [FINDINGS.md](FINDINGS.md). Together they make the pass resumable: a session that stops mid-walk, for a fix-now or anything else, restarts from the ledger.

## 2. Build the test plan

Read `docs/agents/domain.md` and `GLOSSARY.md` first if they exist. Use their vocabulary throughout the plan.

Default: one issue per Test Group. Merge issues into one group only when they share a changed surface or acceptance criteria that cannot be verified in isolation.

Use the diff summary to check that the groups cover every changed GUI surface and gating condition. If the diff reveals a changed window, dialog, control, data-bound property, or behavior that is not tied to an issue's acceptance criteria, add a diff-driven group named after the surface (e.g. "Task Pane mapping-status tooltip") or add the coverage to the nearest related group.

For each Test Group, generate test steps from two sources:

1. **Issues (why)** — the acceptance criteria and expected behavior.
2. **Diff (what)** — the changed GUI surfaces, controls, and gating logic.

Every step must be a user action in the SolidWorks InvenTree Add-In GUI with an observable result. Use domain terms from `GLOSSARY.md` (Task Pane, IPN, InvenTree Part PK, Fetch, Apply, Push, Part Sync, BOM Compare, etc.). Do not cite source files, line numbers, or diff content in user-facing steps.

Use the diff to identify which specific controls, properties, or gating conditions changed and therefore need coverage. For example, if the diff shows that a button is now gated on `MappingHealth.Healthy`, add a step that exercises both the enabled and disabled states. See the [diff-to-test signals](TEST-PLAN.md#diff-to-test-signals) in [TEST-PLAN.md](TEST-PLAN.md) for common patterns.

Include at least one edge case per feature area. See [CHECKLIST.md](CHECKLIST.md).

Keep the plan to the minimum set of steps that proves the changes under test — see Plan sizing in [TEST-PLAN.md](TEST-PLAN.md).

If the change touches the **Task Pane**, a **dialog**, a **control**, or a **data-bound property**, add a GUI functionality group using the categories and example in the GUI functionality testing section of [TEST-PLAN.md](TEST-PLAN.md).

### Present for approval

Present the plan once, using the **compact format** in [TEST-PLAN.md](TEST-PLAN.md): group titles and step titles only. The full step detail (preconditions, action, expected) belongs in the detailed format and is used during the walk or when the user asks to expand. Print the compact plan in the chat response first, then ask the user to reply with approve/edit/merge/split/reorder/expand — one approval covers grouping and steps together; on a merge or split reply, regenerate the affected steps and re-present the compact plan. Keep long plan approvals out of `AskUserQuestion` — the question dialog can hide the previous chat and make the plan hard to review. When the plan has observation-only groups, offer step-by-step or group-at-a-time walk mode; step-by-step is the default and only the user chooses group mode.

Write the approved plan and chosen walk mode to `<run>/plan.md` so the walk can resume from it.

## 3. Preflight

Run the preflight in [PREFLIGHT.md](PREFLIGHT.md) before the GUI test pass. Stop if the build or test run fails and ask the user to fix the branch before QA.

## 4. Walk the steps

### Severity reminder

Before presenting the first step, print the Severity Guide table from [CHECKLIST.md](CHECKLIST.md) as a reminder of what each issue level means. Ask the user to confirm they are ready to begin the walk.

### Present one step at a time

Step-by-step is the default. Present one step at a time from the approved plan. Put the full step (preconditions, action, and expected result) directly in the `question` field of `AskUserQuestion`.

Use group-at-a-time only when the user chose it for a group whose steps are observation-only and independent. Never group a step that writes to InvenTree, changes a SolidWorks document, depends on a prior step, or retests a failure. Present the group's steps in one question using the group format in [TEST-PLAN.md](TEST-PLAN.md). An answer other than all-pass returns that group to step-by-step so severity and evidence stay exact.

Number the steps with a running counter `k/M`: `k` is the step's position in the walk and `M` is the total step count across all groups. The counter tells the user where they are and how many steps remain — skipping a step still advances `k`, so `M` never changes mid-walk. Fix-now pauses resume on the same `k`.

Format the `question` field like this:

```
Step k/M — Group X Step N: Step title

- Preconditions: ...
- Action: ...
- Expected: ...

Pass, Fail, or Skip?
```

Use the `header` field only for the short step label plus the counter (e.g. "G1 S1 · 3/14" or "177.1 S4 · 9/14"). Keep the options as Pass / Fail / Skip with one-sentence descriptions.

Interpret the answer. If the result is unclear, confirm before moving on:

> Marking as **Fail**. Correct?

### On Fail

1. Ask for the severity (P0–P3, see [CHECKLIST.md](CHECKLIST.md)) and whether to **fix-now or defer** — one `AskUserQuestion` carrying both. Fix-now is the user's call for quick fixes worth addressing while the failure is fresh; the agent may flag which findings look cheap to fix, but does not choose.
2. Explore the codebase only to understand the domain area. Write the finding in domain terms from `GLOSSARY.md`; leave out file paths, line numbers, and module names.
3. Record the finding in the run's findings ledger before continuing — see [FINDINGS.md](FINDINGS.md). Every failure becomes a ledger entry with a proposed blocking flag; issues are created later in the disposition pass, when the run's full failure set is visible at once.
4. If the user picked **fix-now**: pause the walk and fix. `dotnet test` still runs while SolidWorks is open, but a GUI retest needs the add-in rebuilt and reloaded — closing SolidWorks, rebuilding, and relaunching. The ledger and `plan.md` mark where the walk resumes. After a green retest of the failed step (and any same-surface steps it casts doubt on), mark the finding `fixed (<commit>)` and continue.
5. If the fix-now does not land, return the finding to `pending` for the disposition pass.
6. Continue with the next step.

### On Skip

Track skipped steps. When the group completes, ask whether to apply `qa-verified` anyway.

## 5. Label verified groups

When a Test Group completes:

- If any step failed and its finding was not fixed-and-retested, skip `qa-verified` for that group. The ledger carries the result.
- If all steps passed and none were skipped, apply `qa-verified` to every issue in the group immediately:
  ```powershell
  gh issue edit <number> --add-label qa-verified
  ```
- If any steps were skipped, ask: "Some steps were skipped — mark issue(s) #N (and #M…) as `qa-verified` anyway?" Apply the label based on the answer.

Apply `qa-verified` as each group completes, not at the end of the session.

## 6. Disposition pass

After the walk, every `pending` finding in the ledger gets a disposition. Print the findings table — finding, severity, proposed blocking, one-line symptom — with a proposed disposition per finding, then let the user confirm or override each:

- **fix-now** — still available for anything the user wants addressed without a ticket; same pause-fix-retest flow as during the walk.
- **file** — create an issue per [BUG-REPORT.md](BUG-REPORT.md), labeled `bug,needs-triage`. This pass sees the whole run, so shape the issues accordingly: check open issues for duplicates (`gh issue list --state open`), merge findings that share a root cause into one issue, split a compound failure into several, and cross-reference filed issues that belong together. Settle blocking vs follow-up per filed issue here — the judgment is better against the full failure set than at the moment of the fail.
- **wontfix** — a conscious decision not to fix that could come up again (a future QA run, a reviewer, another reporter). File the issue, label `bug,wontfix`, and close it in the same pass so the decision leaves a searchable record:
  ```powershell
  gh issue close <N> --comment "Closed wontfix during QA of <run>: <reason>"
  ```
- **park** — accept and forget, for observations not worth any record. Parking leaves no tracker artifact; the ledger in `.scratch` is the only record and dies with it.

Wontfixed and parked findings never block merge — when the user disposes of a finding proposed as blocking either way, confirm the block is being dropped.

A finding that states a visual or wording preference also gets one comment on issue #413 "Design language review": the preference in one line, plus a link to the finding (`docs/agents/workflow.md` `## Design language review`).

Update each ledger entry's disposition as decisions land. When a finding's root cause is the pipeline itself — a test that should exist, a review that should have caught it — name it as a process-improvement candidate in the pass output; one line, nothing more.

## 7. Ready for review and merge

After all Test Groups are resolved:

- If the ledger holds **no blocking findings** — no filed blocking issues, no unresolved fix-nows — the PR is eligible to leave draft:
  1. Run:
     ```powershell
     gh pr ready <number>
     ```
  2. Ask the user: "QA passed with no blocking findings. Merge this PR now?"
  3. If the user confirms, follow `docs/agents/pr-conventions.md` `## Merging`.
  4. If the user declines, stop with the PR marked ready for review.
- If **any blocking finding** remains — a filed blocking issue or a fix-now that did not land — leave the PR in draft. Summarize the blocking findings and stop without asking to merge.

## 8. End summary

After the PR has been promoted, merged, or left in draft, generate the closing summary from the ledger:

```
Session complete.
  Passed:  N steps
  Failed:  N steps
  Skipped: N steps
  Findings: N fixed during QA, N filed, N wontfix, N parked
  qa-verified groups: #12, #15/#16
  Issues filed: #34 (blocking: …), #35 (follow-up: …), #36 (wontfix: …)
  Parked findings: F5 — <symptom>, F7 — <symptom>
  PR status: draft / ready for review / merged
```
