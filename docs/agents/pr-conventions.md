# Pull request conventions

Extends `/workflow:build` steps 3, 5 and 7 (branch, commits, PR body) and the merge stop in `/workflow:core`.

## Base branch

Development happens on a `milestone-N` branch for the milestone in progress (currently `milestone-3`), not on `main`. Branch from it and target PRs at it. When unsure which is active, read the base of an open PR: `gh api repos/{owner}/{repo}/pulls/<number> --jq .base.ref`. When a new milestone starts, update the current name here; every other doc points here.

## Branch names

- Claude cloud sessions: the `claude/...` branch the session assigns. One PR per branch.
- Local work, single ticket: `build/issue-<number>`.
- Local work, batch (parent spec plus children on one branch): `build/spec-<parent>-<child>-<child>-...`, children in frontier order (e.g. `build/spec-44-45-46-47`).
- Local work, bug: `fix/issue-<number>`.
- If a name already exists, append or increment a trailing `-<N>` suffix until free.

A branch that has already merged is finished. Start new work on a fresh branch from the up-to-date active milestone branch.

## Commits

- One clear reason per commit. Match the style of `git log --oneline -15` (`fix(task-pane): …`, `docs(agents): …`).
- Reference the issue in the body: `Closes #<number>`, `Fixes #<number>`, or `Relates to #<number>`.
- On Windows PowerShell, which has no heredoc, pass several `-m` flags, or write a long message to a temp file and `git commit -F` it.

## When to open a PR vs. update one

- If the branch already has an open PR and the work belongs to it, push and update that PR.
- Otherwise push and open a new PR.

## PR body

A PR body contains, in this order:

- `Closes #<ticket>` for each ticket or bug; `Part of #<parent>` to reference a parent spec without closing it.
- **Design note**: when a public interface changed, the module design declaration from `/workflow:coding-standards` and why this cut.
- For a bug fix: the root cause in one line and the regression test added.
- Acceptance criteria copied from the ticket(s).
- **Evidence list**: each check run (test command and result, window captures with the images attached, live checks) and what it proves. See `build.md` `## Evidence (step 7)`.
- **Review table**: one row per finding from `/code-review`, with columns finding, disposition (fixed, dismissed, nit, standing note, filed issue, behaviour question), and reason. See `/workflow:build` step 6.
- Changed GUI flows and edge cases, so the QA plan can target them.
- If the diff edits a `.puml`/`.pen` source or renames a shipped string, the rendered artifacts it makes stale (generated PNGs, signed-off mockups).
- The QA handoff line, last:

  `Run /workflow:qa on this branch. It takes the PR out of draft when QA passes and asks whether to merge.`

## Merging

After the user's yes, merge with a merge commit to match the repo's history:

```
gh api -X PUT repos/{owner}/{repo}/pulls/<number>/merge -f merge_method=merge
```

Use squash or rebase only when the user asks. Delete the source branch after the merge.

GitHub auto-closes an issue only when a PR merges into the **default** branch. A PR into a milestone branch leaves its `Closes #N` issues open, so close each one by hand after the merge, or add the `qa-verified` label.
