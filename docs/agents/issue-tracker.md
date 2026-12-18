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

## Relationships

Parents and blockers are native GitHub links, not text in the body.

- **Sub-issue**: `gh issue create --parent <parent> ...`, or `gh issue edit <child> --parent <parent>`.
- **Blocking**: `gh issue create --blocked-by <n>,<n> ...`, or `gh issue edit <child> --add-blocked-by <blocker>`. A ticket can start when every blocker is closed.
- **Open blockers**: `gh api repos/{owner}/{repo}/issues/<n> --jq .issue_dependencies_summary.blocked_by`; 0 means it can start.
- **Children of a parent**: `gh api repos/{owner}/{repo}/issues/<parent>/sub_issues`.
- **gh older than 2.94** (no `--parent` or `--blocked-by`): `gh api -X POST repos/{owner}/{repo}/issues/<parent>/sub_issues -F sub_issue_id=<child-id>` and `gh api -X POST repos/{owner}/{repo}/issues/<child>/dependencies/blocked_by -F issue_id=<blocker-id>`. Each id is the issue's database id, `gh api repos/{owner}/{repo}/issues/<n> --jq .id`, not its `#number`.

## Milestones

Milestones are Jon's. Agents read them and never create, rename or move them.

- Numbered milestones (`Milestone 3.5`, `Milestone 4`) run in number order: finish the lowest open one first.
- Other open milestones are side tracks, shown beside the current numbered one unranked, unless they have a due date, which sets their place.
- `Parking Lot` and `Icebox` hold parked work and come last in any frontier or list of work.
- List open milestones before filing or picking work: `gh api repos/{owner}/{repo}/milestones --jq '.[] | {title, due_on, open_issues}'`.
- A ticket filed from a spec gets the spec's milestone (`gh issue create --milestone "<title>"`).
- "Build <milestone>" means building its open tickets as one batch, in blocker order.

## When a skill says "publish to the issue tracker"

Create a GitHub issue.

## When a skill says "fetch the relevant ticket"

Run `gh issue view <number> --json title,body,comments,labels`.

## Comments are part of the spec

When an agent reads a GitHub issue, it must read the full body **and all comments**. A comment that clarifies or overrides the body is part of the spec. Triage agent briefs and clarifying decisions often land as comments, so skipping them misses requirements.

## Wayfinding operations

How `/wayfinder` maps onto GitHub issues. Use `gh api` (REST); the `{owner}/{repo}` placeholders resolve from the clone.

- **Map**: one issue labelled `wayfinder:map`.
- **Ticket**: a sub-issue of the map (see **Relationships**), labelled `wayfinder:<type>` (`research`, `prototype`, `grilling`, `task`).
- **Blocking**: native issue dependencies (see **Relationships**).
- **Claim**: assign the ticket to the user driving the map.
- **Frontier**: list the map's sub-issues (`gh api repos/{owner}/{repo}/issues/<map>/sub_issues`) and keep those that are open, unassigned, and have no open blocker.
