# Build

Extends `/workflow:build` with this repo's steps.

## Playback (step 2)

The same format serves the playback before `/to-spec` publishes; there, post the confirmed playback as a comment on the published issue.

- Read `GLOSSARY.md` first and write in `/domain-voice`.
- Group by the workflow the engineer recognizes (Part Sync, BOM Compare, Create Part, Task Pane, Settings), not by ticket or module.
- Name things by UI label or `GLOSSARY.md` term. Code identifiers appear only in "how it will be built", each paired with what it does.
- "What it touches" covers stored data: InvenTree fields, SolidWorks Document Properties, the Property Mapping file.
- A behaviour the spec never settled is an **open question** in the playback, and its answer goes back into the ticket.
- End with: "Confirm this matches what you want, or correct what doesn't."

## Design (step 4)

A new layout gets a `/mattpocock-skills:prototype` before code; `/solidworks-inventree-testing` hosts it.

## Verify (step 6)

- Run `dotnet format` on the changed C# files, then the verify command in `coding-standards.md` `## Build & Test Commands`.
- The net48 suite runs only on Windows. A cloud session pushes and reads the CI run.

## Evidence (step 7)

QA is the slowest stage, so prove as much as possible before it:

1. **Window captures**: every visible change. Render each changed dialog or Task Pane state (`coding-standards.md` `## Build & Test Commands`), check it against `design-language.md`, and attach the images to the PR.
2. **Live checks**: once per PR, on the final reviewed head, when the ticket touches that side. None exist yet; a SolidWorks harness comes first, then a live InvenTree check, each a later effort the user starts.
3. **Computer use** (clicking the real Task Pane): one-off evidence only.

Captures and WPF prototypes run only on Windows: a cloud session runs them through a Remote Control session on the user's computer. The test command is safe while SolidWorks is open.
