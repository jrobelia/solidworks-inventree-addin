# Part Notes via the Primary Note on InvenTree API v537+

## Context

InvenTree API v537 (2026-08-31, shipped in 1.5.x and present in 1.7.3) removed
the `notes` field from Part and moved notes to generic Note objects at
`/api/note/`. Server migration `common.0051` converted each legacy `notes`
value from markdown to sanitised HTML and stored it as a `primary=True` Note
titled "Note". On an upgraded server the add-in's Fetch read an always-empty
field and its Push PATCH was silently dropped (200 OK, nothing written) — #394.

## Decision

`InventreeHttpClient` keeps the `IInventreeClient` seam unchanged and decides
the notes path internally.

- **Gate on `apiVersion` ≥ 537**, read once per client from `/api/`. A failed
  read throws and is not cached; guessing "legacy" would recreate the silent
  no-op on a new server.
- **Fetch** uses the part's `notes` field when the detail record carries one —
  only pre-v537 servers do, so legacy servers pay no extra request. When the
  field is absent and the gate is open, Notes comes from the part's primary
  Note. `GetBomAsync`'s sub-part fan-out skips note resolution; BOM lines do
  not carry notes.
- **Push** patches the primary Note's `content`, or creates a primary Note
  (`model_type=part`, title "Note", matching the migration) when the part has
  none. Pushing empty notes to a part with no primary Note creates nothing.
  Other notes on the part are never read or written.
- **Content format.** Note content is HTML. Push encodes the plain text from
  the SolidWorks property (`<p>` with `<br>` line breaks); Fetch strips markup
  back to plain text, mapping block ends and `<br>` to newlines. Rich
  formatting made in the web editor does not survive a Fetch → Push round trip.
- The `/api/note/` `model_type` filter also returns global note templates, so
  the client filters `template=false` and re-checks `primary`, `template`, and
  `model_id` on each result rather than trusting the server filter.

## Consequences

- Part Sync and its stubs are unaffected; notes semantics stay "one string per
  part".
- On v537+ servers each Part Sync Fetch costs one extra request, and BOM
  Compare's per-IPN/per-PK part lookups cost one extra request per part.
- Pushing notes replaces any web-editor formatting in the primary Note with
  plain paragraphs — the same overwrite the Push confirmation already warns of.
