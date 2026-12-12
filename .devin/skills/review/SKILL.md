---
name: review
description: "Two-axis code review (Standards + Spec) over a committed diff from a fixed REVIEW_BASE, followed by an adjudicated fix-and-reverify loop. Invoke when /build-hitl or /fix reaches its review step, or when asked to 'run /review' on a committed branch, PR, or diff against a spec."
---

# /review

The shared two-axis review seam. `/build-hitl`, `/build-afk`, and `/fix` call it so the review-and-fix rules live in one place; it also runs standalone on any diff.

## Interface

Inputs the caller supplies:

- `REVIEW_BASE` — the git ref the diff is measured from (SHA, branch, or tag). Required.
- `REVIEW_HEAD` — optional. The git ref the diff is measured to; defaults to `HEAD`. A caller that dispatches the axes in the background pins it so the range can't move under a later merge or a changed checkout.
- `SPEC_SOURCE` — what the diff is judged against: an issue number (`#N`), spec text, or a file path. Pass `none` only when no spec exists. Required.
- `AXES` — `both` (default) or `spec`. `spec` runs only the Spec axis; `/build-hitl`'s per-ticket check uses it.
- `REPORT_DIR` — optional. When supplied, each axis dispatch carries `REPORT_PATH=<REPORT_DIR>/<axis>-review-<pass>.md` and returns a digest — full findings land on disk without transiting the caller's context.
- `SUITE_RESULT` — optional. The caller's latest verified `dotnet test` result, forwarded to each axis for claims verification so reviewers don't pay for a re-run the caller already owns.
- `CARRIED` — optional. Findings settled in earlier passes (deferred, parked, standing notes), forwarded to both axes for presence-confirmation — carried items are never re-adjudicated.

Outputs the caller consumes:

- `REVIEW_STATUS` — `clean`, `resolved`, `deferred`, `escalated`, or `capped` (see the disposition mapping in step 6 and the caller actions below).
- `REVIEW_NOTES` — the markdown the caller pastes into the PR body.

The production adapters at this seam are the `review-standards` and `review-spec` subagent profiles in `.devin/agents/`. This skill owns adjudication, fixing, and re-verification — the profiles only report findings.

### Acting on `REVIEW_STATUS`

Callers proceed on `clean`, `resolved`, or `deferred`; stop for the user on `escalated`; and ask the user on `capped`. `REVIEW_NOTES` must reach the PR body under `### Review notes` and `### Deferred and follow-up issues`.

## GUI diffs: surface captures

When the diff touches XAML or GUI-visible code, render the surfaces it touched and hand the PNG paths to the axes — a reviewer can `read` a PNG and check it against `docs/agents/design-language.md`. Grey-on-grey and pattern-mismatch defects are invisible in a XAML diff.

    dotnet test "SwInventreeAddin.Tests/SwInventreeAddin.Tests.csproj" --disable-build-servers --filter "Name~Capture_<Surface>"

`Name~Capture_` renders the whole catalog; `Name~Capture_<Surface>` scopes to one surface; `Name~Capture_<Surface>_<state>` scopes to a single state. Captures are `[Explicit]` — the normal suite never runs them. Each render writes `<Surface>-<state>.png` under `SwInventreeAddin.Tests/bin/Debug/net48/Captures/`. The catalog lives in `SwInventreeAddin.Tests/Capture/SurfaceCapture.cs`; registering a new surface or state is one `Entry` plus its stub wiring.

## Process

Do not move to the next step until the current step's condition holds.

1. **Resolve inputs.** `git rev-parse REVIEW_BASE` must resolve and `git diff REVIEW_BASE...<REVIEW_HEAD or HEAD>` must be non-empty — a bad ref or empty diff fails here, not inside subagents. The range covers committed work only — commit before invoking, since uncommitted changes are invisible to the axes. If `SPEC_SOURCE` is an issue number, fetch the full body and **all comments** per `docs/agents/issue-tracker.md` `## Comments are part of the spec`; if it is a path, read the file.
2. **Optional lint sweep.** If the repo has a lint configuration (`.editorconfig`, `dotnet format`, StyleCop rules, `package.json` lint scripts, etc.), run it now. Fix tool-detectable findings with the tool first; only dispatch reviewers for issues a tool cannot already find. Re-run lint until it is clean or until any remaining lint issue is a real review item.
3. **Dispatch the axes.** Preferred: `run_subagent` with profiles `review-standards` and `review-spec` in parallel (`is_background=true`), passing `REVIEW_BASE` and `REVIEW_HEAD` when supplied; pass the `SPEC_SOURCE` contents to the Spec axis as its `SPEC:` block. When `REPORT_DIR` is supplied, pass each axis `REPORT_PATH=<REPORT_DIR>/<axis>-review-<pass>.md`, incrementing `<pass>` on re-review dispatches; when `SUITE_RESULT` or `CARRIED` is supplied, forward it to both axes. `SPEC_SOURCE: none` skips the Spec axis and records "no spec available". Fallback: if `run_subagent` is unavailable or denied, run `subagent_general` in the foreground — read the profile file from `.devin/agents/` and use its full text as the task, appended with the same inputs.
4. **Aggregate.** Collect each axis's findings — the digest, or the `## Standards` / `## Spec` block verbatim when no `REPORT_PATH` was supplied — and report the axes separately. Adjudicate from the digest; open the persisted file only when a digest line can't settle a ruling.
5. **Adjudicate every finding:**
   1. **Verify it against the code.** Subagent findings are opinions, not tasks; skip findings that are factually wrong or contradict the spec.
   2. **Classify within its axis:**
      - **RED** — a hard spec gap (Spec) or documented hard-standards violation (Standards). Fix it in-session only if it is mechanical and does not touch a public seam, module boundary, or behavior. Examples: assertion-style rewrites, one-line delegations to an existing ViewModel method, null-check additions, or local renames that match the spec. If the RED changes a public seam, a module's boundary, or any runtime behavior beyond the immediate fix, create a follow-up issue, link it as a blocking dependency on the PR, record it in `REVIEW_NOTES`, and return `escalated`.
      - **YELLOW** — a real quality or partial-spec issue. Fix it per `docs/agents/coding-standards.md` `**Findings get fixed.**`; design trade-offs are the agent's call, so ask the user when the fix changes behaviour they would see. A YELLOW too large for this PR is deferred — record it and the reason in `REVIEW_NOTES`, and give the deferral a named trigger (the event that reopens it) or a filed issue number; "noted in the PR" alone is not a disposition for anything fixable. A YELLOW that is just "professionalize / make reusable / add monitoring" with no spec usage is Speculative Generality — record it, do not loop on it.
      - **GREEN** — style or cosmetic. Auto-fix if it is a trivial one-line change. Otherwise record it in `REVIEW_NOTES` and move on; it does not consume a re-review pass.
   3. **Re-run the agent verification command** from `docs/agents/coding-standards.md` `## Build & Test Commands` (and any project lint configuration) after every fix.
   4. **Re-review the changed areas** after every fix that touches code or docs — required even for small diffs. Re-dispatch the relevant axis against the same `REVIEW_BASE`; when the caller pinned `REVIEW_HEAD`, re-pin it to the post-fix tip so the range includes the fix. Cap the fix → test → re-review cycle at **two passes** — the standalone default; a caller's own fix ladder (e.g. `/build-afk`'s per-ticket rounds) supersedes it. A finding still unresolved after two passes returns `capped` — stop and ask the user.
6. **Return** `REVIEW_STATUS` and `REVIEW_NOTES`. Map the final state to `REVIEW_STATUS`: no findings → `clean`; all findings fixed and re-verified → `resolved`; only YELLOW/GREEN recorded → `deferred`; a RED became a follow-up issue → `escalated`; two-pass cap hit → `capped`. Notes must list each finding's disposition (fixed / deferred-with-reason / escalated-to-issue) so the PR body shows an audit trail.
