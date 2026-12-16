# Issue tracker: GitHub

Issues and PRDs for this repo live as GitHub issues. Use the `gh` CLI for all operations.

## Conventions

- **Create an issue**: `gh issue create --title "..." --body "..."`. Use a heredoc for multi-line bodies.
- **Read an issue**: `gh issue view <number> --json title,body,comments,labels`. Prefer `--json` over `--comments`: an empty `comments` array unambiguously means no comments, while empty `--comments` output cannot be told apart from a render failure — and a silently missed comment is a silently missed spec line.
- **List issues**: `gh issue list --state open --json number,title,body,labels,comments --jq '[.[] | {number, title, body, labels: [.labels[].name], comments: [.comments[].body]}]'`
- **Comment on an issue**: `gh issue comment <number> --body "..."`
- **Apply / remove labels**: `gh issue edit <number> --add-label "..."` / `--remove-label "..."`
- **Close**: `gh issue close <number> --comment "..."`

Infer the repo from `git remote -v` — `gh` does this automatically when run inside a clone.

## When a skill says "publish to the issue tracker"

Create a GitHub issue.

## When a skill says "fetch the relevant ticket"

Run `gh issue view <number> --json title,body,comments,labels`.

## Comments are part of the spec

When an agent reads a GitHub issue, it must read the full body **and all comments**. A comment that clarifies or overrides the body is part of the spec. Triage agent briefs and clarifying decisions often land as comments, so skipping them misses requirements.

## Parent and child issues

This repo uses the conventions from `to-tickets`:

- A **child issue** references its parent in a `## Parent` section.
- A child issue lists its blockers in a `## Blocked by` section, or uses the tracker's native blocking / sub-issue links when available.
- To find child issues of parent `#N`, list open issues and filter for bodies containing `## Parent` followed by `#N`.
- To order child issues by dependency, resolve each issue's `## Blocked by` references (or native blocking links). Match `## Blocked by` entries against issue numbers (`#M`), URLs, or titles of known child issues; if ambiguous, ask. Issues with no blockers come first; otherwise process blockers before the issue that depends on them.

## Wayfinding operations

How `/wayfinder` maps onto GitHub issues. Use `gh api` (REST); the `{owner}/{repo}` placeholders resolve from the clone.

- **Map**: one issue labelled `wayfinder:map`.
- **Ticket**: a native sub-issue of the map, labelled `wayfinder:<type>` (`research`, `prototype`, `grilling`, `task`). Attach it with `gh api repos/{owner}/{repo}/issues/<map>/sub_issues -X POST -F sub_issue_id=<ticket database id>`; the database id comes from `gh api repos/{owner}/{repo}/issues/<ticket> --jq .id`.
- **Blocking**: native issue dependencies, per `triage-labels.md` `## Blocked issues`.
- **Claim**: assign the ticket to the user driving the map.
- **Frontier**: list the map's sub-issues (`gh api repos/{owner}/{repo}/issues/<map>/sub_issues`) and keep those that are open, unassigned, and have no open blocker.
