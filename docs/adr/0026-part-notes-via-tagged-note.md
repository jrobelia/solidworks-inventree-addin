# Part Notes via a Tagged InvenTree Note on API v537+

## Context

InvenTree API v537 (2026-08-31, shipped in 1.5.x and present in 1.7.3) removed
the `notes` field from Part and moved notes to generic Note objects at
`/api/note/`. A part can now carry many notes. Server migration `common.0051`
converted each legacy `notes` value from markdown to sanitised HTML and stored
it as a primary Note titled "Note". On an upgraded server the add-in's Fetch read
an always-empty field and its Push PATCH was silently dropped (200 OK, nothing
written) — #394.

## Decision

The add-in owns exactly one Note per part and identifies it by a tag in the
note's metadata (`sw_inventree_addin_notes: true`), with a title from the
**Property Mapping** used only until the tag exists.

- **Finding the note.** The oldest tagged note on the part; else the oldest
  note whose title matches `NoteTitle` (trimmed, case-insensitive); else none.
  The primary flag is ignored. Once tagged, a note survives renames,
  primary-flag changes in InvenTree, and later notes with the same title.
- **Fetch** reads that note and never writes — tagging needs part change
  permission and Fetch must not modify the server. A note created in InvenTree
  with the mapped title is picked up on the next Fetch.
- **Push** patches that note's `content` and tags it if it was untagged. With
  no note, Push creates one with the mapped title and tags it; pushing empty
  notes creates nothing. Other notes on the part are never written.
- **`NoteTitle` in the Property Mapping**, default "SW Note", so the title can be
  localised. It is optional: a file without it, or a blank value, uses the
  default at runtime, because InvenTree requires a note title. It is not a
  SolidWorks Document Property, so it is excluded from duplicate-name checks and
  does not bump the Mapping Schema Version (ADR 0016/0017) — older files keep
  working unchanged. The editor caps it at InvenTree's 100 characters.
- **Gate on `apiVersion` ≥ 537**, read once per client from `/api/`. A failed
  read throws and is not cached; guessing "legacy" would recreate the silent
  no-op on a new server. A part record that still carries `notes` is a legacy
  server and costs no extra request.
- **Seam.** `GetPartByPkAsync` / `GetPartsByIpnAsync` take an optional
  `noteTitle`; Part Sync passes the mapping's title, while BOM Compare passes
  none and pays no note requests. `UpdatePartNotesAsync` takes the title.
- **Content format.** Note content is HTML. Push encodes the plain text from
  the SolidWorks property (`<p>` with `<br>` line breaks); Fetch strips markup
  back to plain text. Rich formatting made in the web editor does not survive a
  Fetch → Push round trip.
- The `/api/note/` `model_type` filter also returns global note templates, so
  the client filters `template=false` and re-checks `template` and `model_id`.
  The note list carries no metadata, so each candidate's tag is read from
  `/api/metadata/note/{pk}/` (the generic endpoint, not the per-model path,
  which answers with a redirect). The tag is written by metadata PATCH, which
  merges top-level keys, so other plugins' metadata is kept.

## Alternatives considered

- **Primary note.** Rejected: anyone changing the primary note in InvenTree
  silently redirects SolidWorks to a different note.
- **Title match only.** Rejected as fragile: a rename in InvenTree breaks the
  link, and duplicate titles are ambiguous.
- **Note ID stamped in the SolidWorks file.** Rejected: Save-As copies carry
  another part's note ID, several files linked to one part can disagree, and it
  needs a new Document Property and file writes. The tag keeps one link on the
  server.

## Consequences

- Notes converted by the upgrade are titled "Note" and do not match the default
  "SW Note": rename them in InvenTree, or set the mapping's title to "Note"
  (the first Push then tags them).
- Changing `NoteTitle` later does not affect already-tagged notes; untagged
  notes with the old title are no longer found.
- Fetch on v537+ costs one note-list request plus one metadata request per note
  on the part.
- Pushing notes replaces any web-editor formatting in that note with plain
  paragraphs — the overwrite the Push confirmation already warns of.
