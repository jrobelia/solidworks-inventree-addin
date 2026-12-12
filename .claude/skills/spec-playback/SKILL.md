---
name: spec-playback
description: "Play back a ticket, bug, or spec to the engineer in plain terms (what changes, what it touches, decisions made, how it will be built) and hold for confirmation. Use at the start of every ticket, before a spec publishes, or when asked what the work will actually do."
---

# Spec playback

A start-of-ticket briefing: restate the work in the engineer's terms and wait for them to confirm or correct it. It has two jobs. It gives the engineer and the agent a **shared understanding** before code, and it teaches the engineer how the software works. Small mismatches survive every later stage that reads the spec faithfully; this is the last cheap place to catch them.

## When it runs

- **Ticket start**: every ticket and bug, as the first step of `/build`. A multi-ticket batch gets one playback covering every ticket.
- **Spec publish**: end of `/to-spec`, before the spec reaches the tracker. Post the confirmed playback as a comment on the published issue; comments are part of the spec (`docs/agents/issue-tracker.md`).
- **Standalone**: `/spec-playback` on any spec, issue, or ticket set.

## Write the playback

Read `GLOSSARY.md` first and write in `/domain-voice`. Group by the workflow the engineer recognizes (Part Sync, BOM Compare, Create Part, Task Pane, Settings), never by ticket or module. Four parts:

1. **What changes for the engineer.** For each workflow: the trigger and the result ("You click Create Part with the IPN field blank; the server assigns the IPN and the add-in stamps it on the document"), the defaults and empty states, and the errors and blocks (unreachable server, Mapping Health not Healthy, a cancelled dialog): what the engineer sees, and what does not happen.
2. **What it touches.** The workflows, stored data (InvenTree fields, SolidWorks Document Properties, the Property Mapping file), and settings within reach of the change, including ones that should stay unchanged. This shows the engineer the reach of the work.
3. **Decisions I made.** Every place the work chose between defensible options, listed flat so the engineer can veto in one scan. Each one names the option taken and the one passed over.
4. **How I'll build it.** A few sentences on the shape of the solution and why: which part of the add-in does the work, what new piece appears, how it is tested. Use software terms, each explained in a plain clause the first time it appears. Mechanical analogies are out: the engineer knows mechanics and is here to learn software. This part is for understanding, not approval.

For a bug, part 1 becomes: what is broken, and what will be true after.

Rules:

- Name things by UI label or `GLOSSARY.md` term. Code identifiers appear only in part 4, each paired with what it does.
- Re-narrate from the spec and the conversation that produced it; reformatting the user-story list is not a playback.
- A behaviour the spec never settled is an **open question** in the playback, not a guess. Its answer goes back into the spec or ticket.
- One screen. If it needs a second read, cut.

## Confirm

End with: "Confirm this matches what you want, or correct what doesn't." Then wait. Fold corrections and answers back into the spec or ticket, and re-play only what changed.

**Done when:** the engineer has confirmed, and every correction is in the spec or ticket.
