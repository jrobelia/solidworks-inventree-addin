# Work process

How a piece of work moves from an idea or issue to a merge. `AGENTS.md` `## Who decides` owns the line between the user's calls and the agent's; this doc applies it at each stage.

## Terms

Process words, kept out of `GLOSSARY.md`, which holds the add-in's own language.

- **Route**: the path a piece of work takes through the skills (see `## Routes`).
- **Stop**: a point where the work waits for the user. There are three (see `## Stops`).
- **Playback**: the start-of-ticket briefing that gives the user and the agent a shared understanding before code (see `## Playback`).
- **Seam declaration**: the public interface, its production and test adapters, and the deletion-test result, per `coding-standards.md` `## Module Design`.
- **Evidence list**: the PR section that names each automated check run and what it proves (see `## Verification before QA`).
- **Finding**: one item a review raises. Its disposition rules are in `coding-standards.md` `## Review findings`.
- **QA walk**: the user's step-by-step GUI test in SolidWorks, run with `/qa`.

## Stops

The user is needed at three stops:

1. **Playback**, at ticket start: the user confirms the shared understanding.
2. **QA walk**: the user passes or fails each step.
3. **Merge**: the user says yes.

Between stops the agent runs on its own: design, tests, review, fixes, PR updates. Behaviour questions that come up between stops are batched into one message, never trickled. A multi-ticket batch has one playback for the whole batch and runs ticket to ticket without stopping.

## Routes

The user names the work. Before starting, the agent proposes the route in one line ("plain bug: playback then `/build`"); the user can overrule it.

| Situation | Route | Started by |
|---|---|---|
| Raw incoming issue | `/triage` | user |
| New feature, or a change to stored data | `/grill-with-docs`, then `/to-spec` and `/to-tickets` | user |
| Effort too big or foggy for one session | `/wayfinder`, then `/to-spec` | user |
| Ticket ready to build, or a bug | playback, then `/build` | agent |
| A question that needs a runnable answer: a new layout, a state model to feel out | `/prototype` | agent, or user by name |
| Codebase upkeep | `/improve-codebase-architecture` | user |

Watch for prototype cases on every route: a new layout always gets one before code.

## Playback

Every ticket starts with a playback, run with `/spec-playback`. It is how the user stays oriented and learns how the software works, so it explains, in plain words without jargon or mechanical analogies:

- **What changes for the engineer**: trigger, result, empty states, errors.
- **What it touches**: the workflows and stored data within reach of the change.
- **Decisions I made**: every choice between defensible options, listed flat for a one-scan veto.
- **How I'll build it**: the shape of the solution and why, in a few sentences. This part is for understanding, not approval.

For a bug: what is broken, what will be true after, and what else it touches. Keep it to one screen.

## Build

After the playback stop, the agent runs `/build`: seam declaration when a public seam changes, tests first, `/code-review` with findings fixed, draft PR. Code-design choices are the agent's; the PR records them in a short design note.

## Verification before QA

QA is the slowest stage, so prove as much as possible before it, spending tokens only where a check applies:

1. **Unit tests**: every change.
2. **Window captures**: every visible change. Render each changed dialog or Task Pane state and check it against `design-language.md` before the user sees it. The PR carries the images.
3. **Prototype**: every new layout, before code.
4. **Live checks**: once per PR, on the final reviewed head, when the ticket touches that side. None exist yet; a SolidWorks harness is planned first, then a live InvenTree check.
5. **Computer use** (clicking the real Task Pane): one-off evidence only.

Window captures and WPF prototypes render only on Windows. A cloud thread runs them through a Remote Control session on the user's machine; the test command is safe while SolidWorks is open.

The PR's evidence list names each check run and what it proves. The QA plan then walks only what the evidence leaves unproven, plus one end-to-end pass of the main workflow.

## QA

Run `/qa` on the user's machine through Remote Control, in a separate git worktree so other local sessions are undisturbed. The agent proposes a disposition for each failure; the user confirms it.

## Design language review

A QA finding that states a visual or wording preference is fixed in its PR as usual. Then add one comment to issue #413 "Design language review": the preference in one line, plus a link to the finding. `design-language.md` changes only in a deliberate pass the user starts, with that issue as its input.

## Merge

On the user's yes, merge per `pr-conventions.md` `## Merging`.
