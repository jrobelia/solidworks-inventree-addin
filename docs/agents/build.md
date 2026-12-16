# Build

Extends `/workflow:build` with this repo's steps.

## Playback (step 2)

- Group by the workflow the engineer recognizes (Part Sync, BOM Compare, Create Part, Task Pane, Settings).
- "What it touches" covers stored data: InvenTree fields, SolidWorks Document Properties, the Property Mapping file.

## Design (step 4)

A new layout always gets a `/mattpocock-skills:prototype` before code. `/solidworks-inventree-testing` hosts a WPF prototype; it runs only on Windows, so a cloud session runs it through Remote Control on the user's computer.

## Verify (step 6)

Run `dotnet format` on the changed C# files before the verify command.

## Evidence (step 7)

1. **Window captures**: every visible change. Render each changed dialog or Task Pane state (`coding-standards.md` `## Build & Test Commands`), check it against `design-language.md`, and attach the images to the PR. Captures run only on Windows: a cloud session runs them through Remote Control on the user's computer.
2. **Live checks**: once per PR, on the final reviewed head, when the ticket touches that side. None exist yet; a SolidWorks harness comes first, then a live InvenTree check, each a later effort the user starts.
3. **Computer use** (clicking the real Task Pane): one-off evidence only.
