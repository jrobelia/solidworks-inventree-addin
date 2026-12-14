# Build

Extends `/workflow:build` with this repo's steps.

## Playback (step 2)

The same format serves the playback before `/to-spec` publishes; there, post the confirmed playback as a comment on the published issue.

- Read `GLOSSARY.md` first.
- Re-narrate from the spec and the conversation behind it; a reformatted user-story list is not a playback.
- Group by the workflow the engineer recognizes (Part Sync, BOM Compare, Create Part, Task Pane, Settings), not by ticket or module.
- Name things by UI label or `GLOSSARY.md` term. Code identifiers appear only in "how it will be built", each paired with what it does.
- "What it touches" covers stored data (InvenTree fields, SolidWorks Document Properties, the Property Mapping file) and settings within reach, including ones that stay unchanged. Errors and blocks say what the engineer sees and what does not happen.
- Each decision names the option taken and the one passed over.
- A behaviour the spec never settled is an **open question** in the playback, and its answer goes back into the ticket.
- End with: "Confirm this matches what you want, or correct what doesn't." After corrections, re-play only what changed.

## Design (step 4)

Watch for prototype cases on every route: a new layout always gets a `/mattpocock-skills:prototype` before code, and so does a state model to feel out. `/solidworks-inventree-testing` hosts a WPF prototype; it runs only on Windows, so a cloud session runs it through Remote Control on the user's computer.

## Verify and review (step 6)

Run `dotnet format` on the changed C# files before the verify command.

**Override:** the backstop is the fourth pass, not round 3. A pass is one round of fixes followed by a re-review of the changed areas; it is clean when it leaves nothing to fix. When the fourth pass still finds something to fix, stop patching and rethink that part, as step 6 describes. The redesign is reviewed from pass one; if it reaches the backstop too, rule on what remains with step 6's unfixed reasons.

## Evidence (step 7)

1. **Window captures**: every visible change. Render each changed dialog or Task Pane state (`coding-standards.md` `## Build & Test Commands`), check it against `design-language.md`, and attach the images to the PR. Captures run only on Windows: a cloud session runs them through Remote Control on the user's computer.
2. **Live checks**: once per PR, on the final reviewed head, when the ticket touches that side. None exist yet; a SolidWorks harness comes first, then a live InvenTree check, each a later effort the user starts.
3. **Computer use** (clicking the real Task Pane): one-off evidence only.
