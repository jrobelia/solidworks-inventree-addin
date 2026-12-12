# Work process

How a piece of work moves from an idea or issue to a merge. `AGENTS.md` `## Who decides` owns the line between the user's calls and the agent's; this doc applies it at each stage.

## Terms

Process words, kept out of `GLOSSARY.md`, which holds the add-in's own language. Route, stop, and playback are defined by their sections below.

- **Seam declaration**: see `coding-standards.md` `### Seam declaration`.
- **Finding**: one item a review raises; see `coding-standards.md` `## Review findings`.
- **Evidence list**: the PR section naming each check run and what it proves; see `pr-conventions.md` `## PR body`.
- **QA walk**: the user's step-by-step GUI test in SolidWorks, run with `/qa`.

## Stops

The user is needed at three stops:

1. **Playback**, at ticket start: the user confirms the shared understanding.
2. **QA walk**: the user passes or fails each step.
3. **Merge**: the user says yes; merge per `pr-conventions.md` `## Merging`.

Between stops the agent runs on its own: design, tests, review, fixes, PR updates. Behaviour questions that come up between stops are batched into one message, never trickled.

## Routes

The user names the work. Before starting, the agent proposes the route in one line ("plain bug: `/build`"); the user can overrule it.

| Situation | Route | Started by |
|---|---|---|
| Raw incoming issue | `/triage` | user |
| New feature, or a change to stored data | `/grill-with-docs`, then `/to-spec` and `/to-tickets` | user |
| Effort too big or foggy for one session | `/wayfinder`, then `/to-spec` | user |
| Ticket ready to build, or a bug | `/build`, which opens with the playback | agent |
| Hard bug: intermittent, flaky, no reliable repro, or a performance regression | `/build`, which runs `/diagnosing-bugs` for the fix | agent |
| A question that needs a runnable answer: a new layout, a state model to feel out | `/prototype` | agent, or user by name |
| Codebase upkeep | `/improve-codebase-architecture` | user |

Watch for prototype cases on every route: a new layout always gets one before code.

## Playback

Every ticket starts with a playback, run with `/spec-playback`. It gives the user and the agent a shared understanding before code, and it teaches the user how the software works.

## Verification before QA

QA is the slowest stage, so prove as much as possible before it, spending tokens only where a check applies:

1. **Unit tests**: every change.
2. **Window captures**: every visible change. Render each changed dialog or Task Pane state and check it against `design-language.md` before the user sees it. The PR carries the images.
3. **Live checks**: once per PR, on the final reviewed head, when the ticket touches that side. None exist yet; a SolidWorks harness comes first, then a live InvenTree check, each a later effort the user starts.
4. **Computer use** (clicking the real Task Pane): one-off evidence only.

The net48 suite, window captures, and WPF prototypes run only on Windows. A cloud session pushes and reads the CI run for the suite, and runs captures and prototypes through a Remote Control session on the user's machine; the test command is safe while SolidWorks is open.

The PR's evidence list feeds the QA plan, which `/qa` sizes from it.

## QA

The user starts `/qa` on their machine through Remote Control, in a separate git worktree so other local sessions are undisturbed.

## Design language review

A QA finding that states a visual or wording preference is fixed in its PR as usual, and gets one comment on issue #413 "Design language review": the preference in one line, plus a link to the finding. `design-language.md` changes only in a deliberate pass the user starts, with that issue as its input.
