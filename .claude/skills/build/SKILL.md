---
name: build
description: "Build a ticket, a batch of tickets, or a bug into a reviewed draft PR: playback, seam design, tests first, code review with findings fixed, evidence list, QA handoff. Use when the user hands over a ticket or bug to build."
---

# Build

Turns confirmed work into a draft PR ready for `/qa`. The user's only stop inside this skill is the playback in step 2; everything after it runs on its own (`docs/agents/workflow.md` `## Stops`).

## Steps

1. **Read the work.** Fetch each ticket's body and **all comments**, its parent spec, and its blockers per `docs/agents/issue-tracker.md`. Check for an open branch or PR that already covers it. A bug whose report says intermittent, flaky, race, no reliable repro, or performance regression is a hard bug: run `/diagnosing-bugs` in place of the test-first sub-step of step 4.
   **Done when:** every ticket's body and comments are read, every blocker is closed, and prior work is either adopted or ruled out.

2. **Play it back.** Run `/spec-playback` for the whole batch at once. Wait for the user.
   **Done when:** the user has confirmed and every correction is in the ticket.

3. **Branch.** Cut the branch from the milestone branch per `docs/agents/pr-conventions.md` `## Branch names`. Record the base commit.
   **Done when:** the branch is checked out on a clean tree.

4. **Build each ticket**, blockers first:
   - **Design.** When the ticket creates, changes, or removes a public seam, follow `AGENTS.md` `## Design discipline` and write the seam declaration. For a seam with two plausible shapes, design it twice and pick one. The choice is yours; record it and why in the PR's design note. Ask the user only when the choice changes behaviour or stored data, and batch those questions.
   - **Test first.** Run `/tdd`, red then green. For a bug, the first red test reproduces it.
   - **Verify.** Run `dotnet format` on the changed C# files, then the agent verification command (`docs/agents/coding-standards.md` `## Build & Test Commands`). A cloud session cannot run the net48 suite: push and treat the CI run as the result, or run it through Remote Control on the user's machine.
   - **Commit**, referencing the ticket, per `pr-conventions.md` `## Commits`.
   **Done when:** every ticket is committed and the agent verification command is green on the branch.

5. **Gather evidence.** Run the checks in `workflow.md` `## Verification before QA` that apply: window captures for every visible change, checked against `docs/agents/design-language.md`, and live checks when the ticket touches that side. Record each check and what it proves for the evidence list.
   **Done when:** every visible change has a capture, and every applicable check has a result.

6. **Review.** Run `/code-review` against the base branch. Work every finding through `coding-standards.md` `## Review findings`.
   **Done when:** every finding has a disposition in the review table and the verification command is green after the last fix.

7. **Open the draft PR** per `pr-conventions.md` `## PR body`: design note, evidence list, review table, QA handoff line. Send the user any batched behaviour questions with it.
   **Done when:** the branch is pushed, the draft PR is open, and its checks are green.
