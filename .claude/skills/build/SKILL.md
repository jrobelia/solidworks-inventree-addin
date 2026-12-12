---
name: build
description: "Build a ticket, a batch of tickets, or a bug into a reviewed draft PR ready for QA. Use when the user hands over a ticket or bug to build."
---

# Build

Turns confirmed work into a draft PR ready for `/qa`. The user's only stop inside this skill is the playback in step 2 (`docs/agents/workflow.md` `## Stops`).

## Steps

1. **Read the work.** Fetch each ticket's body and **all comments**, its parent spec, and its blockers per `docs/agents/issue-tracker.md`. Check for an open branch or PR that already covers it. An open blocker stops the build: report it to the user.
   **Done when:** every ticket's body and comments are read, every blocker is closed, and prior work is either adopted or ruled out.

2. **Play it back.** Run `/spec-playback`. Wait for the user.
   **Done when:** the user has confirmed and every correction is in the ticket.

3. **Branch.** Cut the branch per `docs/agents/pr-conventions.md` `## Branch names`. Record the base commit.
   **Done when:** the branch is checked out on a clean tree.

4. **Build each ticket**, blockers first:
   - **Design.** When the ticket creates, changes, or removes a public seam, follow `AGENTS.md` `## Design discipline`. For a seam with two plausible shapes, design it twice and pick one. Record the choice and why in the PR's design note.
   - **Test first.** Run `/tdd`, red then green. For a bug, the first red test reproduces it. A hard bug (`workflow.md` `## Routes`) runs `/diagnosing-bugs` instead.
   - **Verify.** Run `dotnet format` on the changed C# files, then the agent verification command (`docs/agents/coding-standards.md` `## Build & Test Commands`). A cloud session follows `workflow.md` `## Verification before QA` for where it runs.
   - **Commit**, referencing the ticket, per `pr-conventions.md` `## Commits`.
   **Done when:** every ticket is committed and the agent verification command is green on the branch.

5. **Review.** Run `/code-review` against the base branch. Work every finding through `coding-standards.md` `## Review findings`.
   **Done when:** every finding has a disposition in the review table and the verification command is green after the last fix.

6. **Gather evidence** on the reviewed head, per `workflow.md` `## Verification before QA`. A capture or live check that leads to a fix sends that fix back through verify and a review of the changed area.
   **Done when:** every visible change has a capture, every applicable check has a result on the final head, and each is recorded for the evidence list.

7. **Open the draft PR** per `pr-conventions.md` `## PR body`. Send the user any batched behaviour questions with it.
   **Done when:** the branch is pushed, the draft PR is open, and its checks are green.
