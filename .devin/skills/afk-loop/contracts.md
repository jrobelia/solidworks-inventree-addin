# AFK loop contracts

## Module design

The public interface is the Bash/PowerShell entry point: prepare a finite ticket set, smoke-test worker policy, execute an approved run, or resume its checkpoint. Inputs include the confirmed base, ticket snapshots, approved seams and evidence mapping, explicit ADR-reference dispositions, bounded repair budgets, model overrides, and separately approved remote effects. Outputs are checkpoint JSON, timestamped progress, pinned deterministic logs, phase reports, evidence, a best-effort usage summary, and optional draft PR references.

The worker seam is job.json plus result.json. Production adapters are local CLI, GitHub CLI, Git, and dotnet processes. Regression adapters exercise the same entry point with stub commands and isolated real Git repositories. Deleting the driver restores worktree coordination, retries, evidence validation, and publication state to every agent prompt. Internal Python helpers own those mechanics; the two shell adapters do not duplicate them.

Model selection extends the existing launcher environment; its defaults and override precedence are documented in SKILL.md under Model selection. The production Devin CLI and regression stub consume the same explicit `--model` argument. Worker job/result formats and custom agent profiles are unchanged.

## Source and dependency disposition

The starting reference is the toolkit AFK loop at commit `29445dd39ca7be0d05e85ff2999c2ae6a3354a0c`. This is an adapted workflow, not a copy of its plugin environment.

| Source | Local treatment |
| --- | --- |
| Launcher, dispatch sequence, bounded ladder, watchdog, replay and transcripts | Retained as local driver behavior |
| `afk-implement`, `afk-review`, `afk-repair`, `afk-verify` | Internal prompt files, not discoverable subskills |
| `inventree-ticket-build`, plugin paths and branch rules | This repo's AGENTS.md, tracker and PR conventions |
| `review-inventree-ticket` and subagent dispatch | Independent CLI axes plus read-only adjudication |
| Reviewer criteria | Existing `.devin/agents/review-spec.md` and `review-standards.md` checklist headings; no profile dispatch |
| `test-inventree-plugin`, Docker, editable installs and live server | Isolated dotnet tests and existing WPF captures |
| `pr` | Driver-generated body following local PR conventions, with acceptance evidence and complete review reports |
| `retro`, gist and image/video uploading, older-gh attachment fallback | Deferred; local logs and artifacts remain available |
| Frontier discovery and brief triage sweep | Interactive preparation per SKILL.md `Frontier intake`; confirmed finite list passed to the serial driver |
| Continuous frontier intake, parallel implementation and stacked/batched merges | Deferred; no automatic replenishment during a run |

Shared skill dependencies are `tdd`, `codebase-design`, and `domain-voice`, each already present here. Human preparation uses `spec-playback`; completion hands off to `qa`. Workers do not call orchestration skills. The legacy standalone WPF harness contains host-build instructions that do not apply to this loop; use the isolated test output and off-screen capture catalog instead.

## Approval

`--prepare --tickets N ... --base <branch>` performs read-only tracker queries and writes `.scratch/afk-loop/<run>/APPROVAL.json`. It does not assign tickets, create worktrees, run workers, or publish. Native blockers and body-level `Blocked by` references both apply. Parent and closed-blocker bodies and comments are included. The actual canonical checkout must match the pinned base when execution begins.

The agent runs preparation in the current session and reads its approval file directly. Only worker launch, policy probes, and worker resumes require the user's authenticated terminal. A GitHub authentication blocker does not move preparation into that terminal; resolve GitHub authentication, then retry preparation in-session.

Before `--run <run>`, confirm playback and every consequential ruling. Populate each ticket's seam declaration (consumed interface, production/test adapters, deletion-test result) and the complete acceptance mapping:

```json
{
  "id": "AC1",
  "text": "The approved acceptance criterion",
  "kind": "automated"
}
```

Kinds are `automated`, `visual`, `host`, and `not-applicable`. Host checks are never certified by this agent. Not-applicable must be a confirmed scope ruling. New choices discovered after launch return blocked.

Set `confirmed` only after human approval. `policy_verified` is earned by the neutral user-terminal policy probe, which `--run` performs first when unverified; `--smoke <run>` runs the same probe standalone. `allow_claim` and `allow_publish` default false; the corresponding runtime flags are separate authorizations. These flags are not permission to merge, close issues, release claims, delete branches, remove existing worktrees, or upload evidence.

The checkpoint's `approval_hash` covers the approved inputs, excluding only the machine-owned `policy_verified` field. A successful policy probe must not invalidate a later resume. Base, snapshots, seams, acceptance criteria, reference dispositions, and remote-effect approvals remain covered. `POLICY.json` and its protected hook evidence are validated separately; setting the flag alone never proves permission safety. The existing CLI and stub adapters exercise this same approval/checkpoint interface.

Prior work is reported from open PRs, matching branches and merged ancestry. Intake stops for maintainer disposition rather than adopting or discarding implementations. Preserve these raw findings. Only a maintainer-approved design-reference commit can be exempted through that ticket's optional `prior_work_references` list:

```json
{
  "commit": "<full Git commit id>",
  "reason": "Maintainer-approved ADR design reference, not an implementation."
}
```

The consumed interface is the full commit id plus a non-empty approval reason, not a subject prefix or a documentation-wide allowlist. The production Git adapter verifies the immutable commit; isolated repository fixtures exercise the same CLI and approval interface. Deleting this validation would force callers to judge file scope, commit identity, and stored/live prior-work findings independently.

Each approved reference must be a distinct, non-merge commit that only adds or modifies regular Markdown files directly under `docs/adr/`. Empty commits, deletions, renames, non-regular files, source code, and executable instruction files cannot be exempted. Both stored and freshly detected history apply the same exact-commit exception. PRs, matching branches, and every other ancestry match still block; no existing implementation is adopted automatically. Launch/resume revalidates the reference commits, and approval-hash checks protect the recorded dispositions once a run starts.

Read ticket comments for referenced canonical specifications and ADRs; unresolved links or contradictions remain blockers. GitHub assignment records ownership but is not an atomic distributed lock. The OS-released repository lock serializes local loop instances across worktrees.

## Worker job

The driver creates an immutable job.json per dispatch. The first prompt line identifies its absolute path. Read the contract using the job's `contracts` path, not the current working directory.

Job fields include version, ticket, phase, round, attempt, input_head, base, worktree, job_dir, ticket_dir, spec_file, package_dir, contracts, approved criteria and seam, full specification snapshot, current findings, deterministic checks, axis reports, previous verification, and writable/salvage flags.

The `spec_file` path names a markdown rendering of the full snapshot — ticket title, body, comments, then each context issue — with real newlines. Workers read it for the complete specification; `job.json` embeds the same snapshot as single-line JSON strings that the read tool truncates beyond its line limit.

Worker writes are path-scoped: `.git`, `.devin`, `.agents`, `.env*`, and `inventree_servers.json` are denied, and secret files (`.env*`, `inventree_servers.json`) are not readable either. A settled correction that lands on a protected path cannot be executed by any worker phase — the adjudicator records it as a maintainer handoff, outside the repair work order.

Every command runs from worktree. Implementation and repair may edit approved source and write this job's artifacts. Review, adjudication and verification write this job's reports/evidence only. The policy probe is separate from ticket implementation. Every prompt carries an execution-environment briefing — one command per call, no pipes or chaining, the permitted command set, repeated `-m` commit flags — and the result.json skeleton, so workers do not rediscover guard boundaries or invent result shapes.

A salvage dispatch is read-only bookkeeping on existing work. It must verify the previous reports and targeted evidence support its claims. A missing report or unproven implementation is blocked, not an invented pass. The driver still runs the authoritative full gate afterward.

## Worker result

Final action: persist job_dir/result.json. Chat is not the routing channel. Use UTF-8 JSON; UTF-8 BOM and Windows newlines are accepted. Never source a result as shell code.

```json
{
  "version": 1,
  "ticket": 50,
  "phase": "review-spec",
  "round": 1,
  "attempt": 2,
  "input_head": "<exact dispatched commit>",
  "head": "<exact resulting or exercised commit>",
  "status": "clean",
  "reason": "",
  "report": "report.md",
  "findings": [],
  "criteria": []
}
```

Use the job's exact identity fields. Status is clean, findings, or blocked. Reports must be non-empty and resolve inside job_dir. An implementation/repair clean result requires a committed change and a clean worktree. Read-only phases must preserve the dispatched commit and source. Blocked names the precise missing decision, evidence, permission, or environment requirement.

Findings contain distinct ids, severity, an exact anchor, the governing source, and a settled correction. Open findings go to adjudication or repair; active carried findings are machine-readable job input, and complete dispositions remain in reports. A clean review result asserts that every carried ruling and standing note still has a valid anchor and reason; a re-opened item belongs in findings, not only in report prose. A fresh repair inherits the work order and files, not the implementation session's history. Both full review axes run again after a repair; no delta-review optimization is implied.

When both review axes return clean for the same exercised commit, the deterministic gate is green, neither verdict carries findings, and both reviews explicitly confirm every active carried finding, the driver writes the adjudication record itself and starts evidence verification without a model adjudication session. Stale evidence, a red gate, findings, or a re-opened carried item still dispatch the adjudicator. This shortcut removes only an empty decision; it never replaces the two independent reviews or evidence verification.

Verification accounts for every approved criterion exactly once:

```json
{
  "id": "AC1",
  "status": "automated",
  "artifact": "jobs/verify-r1-a5/evidence.txt",
  "reason": ""
}
```

Automated and visual rows name non-empty artifacts relative to ticket_dir; visual requires PNG evidence. A not-proven automated/visual criterion produces findings with the missing proof and settled correction. Host rows use host-pending and a reason containing the GUI prerequisites, action, and expected result. Not-applicable gives its confirmed scope reason. Verification cannot change the approved evidence kind to escape a check.

## Deterministic gate

The driver owns the full gate on the committed head:

- `dotnet test "SwInventreeAddin.Tests/SwInventreeAddin.Tests.csproj" --disable-build-servers`
- `dotnet format "Solidworks Inventree Add-In.sln" --verify-no-changes`

It records commands, exit codes, log hashes, and the unchanged clean commit. A green baseline is required before implementation. A red changed-code gate can inform review and a settled repair, but cannot earn clean adjudication or publication. Environment failure is blocked. The normal suite does not include Explicit captures; request the required SurfaceCapture test by filter, inspect its PNG, and copy it with a single scoped cp command into job_dir.

No dotnet build, host output replacement, registration, SolidWorks closure or restart is part of unattended work. Tests write the add-in to bin_unit_test. The screenshot catalog is not universal coverage; implementation adds only the surface/state a ticket needs.

## Checkpoints and recovery

STATUS.json is atomically replaced after transitions; PROGRESS.md appends timestamps. Logs, prompt files, jobs and reports use unique attempts. SessionStart records the exact child session id; the driver never chooses the newest unrelated CLI session. Implementation/repair start fresh. Each axis and verification may resume its own session.

A missing verdict is not a pass, even with exit code zero. Retry a verdictless empty crash; nudge a known live session or salvage existing work without repeating implementation. A result document that fails the contract — unparseable JSON, mismatched identity fields, missing report — gets a corrective nudge to its own session naming the exact validation failure; the session rewrites the document without repeating the phase's work. A head or worktree that contradicts the result is not a document defect and stays a hard blocker. An expired resume id falls back to fresh context outside the infrastructure retry budget. An advertised model rate-limit window pauses the dispatch until the advertised reset plus a margin — outside the retry budget — and resumes the dead session when it was resumable; accumulated waiting that outlasts the configured cap ends the run in a rate-limited state with the resume hint. Timeouts terminate the spawned process tree only. Local locks release when the process exits.

Run exit states: `0` ready-for-qa, `2` blocked (ticket verdicts, spec or evidence failures, exhausted retries), `3` rate-limited (an infrastructure pause that `--resume` continues), `130` interrupted. A completed ticket's recorded verdict is replayed once per resume rather than re-derived or re-printed as new.

Resume keeps the original base, approved delivery contract, package fingerprint and budgets. Machine policy-status transitions do not change the delivery-contract hash. Re-fetch bodies/comments and reject spec drift, a changed base, an unrelated moved worktree, missing or changed logs/reports/artifacts, and corrupt checkpoints. A moved or dirty in-flight implementation remains preserved; never discard it automatically. Recorded evidence is not replayed after the code it certifies changes. A fresh run requires a clean canonical checkout because the baseline gate runs there; resume and publication do not — publication confirms only the pinned base commit and unchanged specification, and unrelated canonical changes never block it.

Default review budget is three review rounds, allowing at most two regular repairs with confirming review. Default post-verification budget is one repair-confirm cycle. Infrastructure retries are separate. Budgets are bounded and configurable; an exhausted ladder produces a human handoff.

## Policy and publication

Generated worker configuration lives under `.devin/afk-loop/<run>/` and is ignored by Git. Each worktree gets only owned scoped local permissions, never a copy of broad personal grants. Existing worktree configuration is preserved and blocks automatic replacement. Subagents are disabled. A PreToolUse guard restricts commands, paths, protected metadata, remote effects and nested workflows. SessionStart records attribution.

Windows permissions are not OS isolation. The installed CLI must load and honor this policy in the actual user-terminal smoke test; unit tests of a guard cannot prove that. Missing grants or organization restrictions remain blockers. The launcher does not silently use dangerous mode, change existing policies, copy credentials, or unset authentication variables.

With separately approved --publish, publish only the converged commit, create/update a draft on the confirmed base, include acceptance mapping, deterministic commands, full review notes, host checks and /qa handoff, and check CI. Keep publication/CI failure visible; a pushed branch or draft does not certify success. No log, image, transcript or gist upload is automatic. Claims remain recorded on pause/block for a named next owner; abandonment or release requires human disposition.

Final success is ready-for-qa. Only the existing human /qa workflow can apply qa-verified, promote a draft or request a merge.
