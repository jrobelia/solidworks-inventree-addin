# InvenTree Link for SOLIDWORKS

A SolidWorks add-in that bridges SolidWorks parts and assemblies with an InvenTree inventory server.

## Language

**IPN** (InvenTree Part Number):
The string that identifies a part in InvenTree; may be user-supplied or server-assigned (e.g., by an InvenTree plugin when the user leaves the IPN field blank during part creation). Stored as a SolidWorks Document Property and used to look up the part at fetch time.
_Avoid_: part number, PN

**InvenTree Part PK**:
The server-assigned integer primary key for an InvenTree part; stored as a SolidWorks Document Property so subsequent operations can address the part directly without an IPN lookup. Distinct from PKs on other InvenTree objects (supplier parts, purchase orders, build orders, etc.).
_Avoid_: PK, InvenTree PK

**SolidWorks Document Property**:
A SolidWorks custom property on a part or assembly document.
_Avoid_: custom property, SW property

**Property Mapping**:
The user-configurable JSON file that maps InvenTree field names (name, notes, revision, description, IPN) to corresponding SolidWorks Document Property names, and that maps SolidWorks BOM column headers to InvenTree BOM line item fields. It also holds the **Note Title**.
_Avoid_: field mapping, property config

**Property Mappings**:
The user-facing title for the editor window and UI sections that configure the **Property Mapping** file. The singular **Property Mapping** remains the canonical term for the file itself.

**Mapping Schema Version**:
A version marker inside the **Property Mapping** JSON file.
_Avoid_: schema, mapping version

**Property Mapping Schema**:
The versioned structure of the **Property Mapping** JSON file. When the schema is older or newer than the add-in's supported version, the **Settings** window and **Task Pane** warn that the **Property Mapping Schema** is out of date and **Mapping Health** blocks Part Sync until the file is reviewed and saved or the add-in is upgraded.
_Avoid_: schema, mapping version

**Mapping Health**:
The add-in's evaluation of the current **Property Mapping**. Only `Healthy` allows Part Sync actions. `NeedsUpgrade`, `NewerSchema`, and `Invalid` block all Part Sync, including **Fetch**, until the mapping file is reviewed and saved or the add-in is upgraded.
_Avoid_: mapping status, mapping state

**Task Pane**:
The persistent SolidWorks side panel that hosts the add-in UI.
_Avoid_: sidebar, panel, control

**Task Pane State**:
One of five states: EMPTY (no active document), UNSUPPORTED (unsupported active document — currently a Drawing), UNLINKED (supported document with no IPN and no stamped InvenTree Part PK), LINKED (a supported document has an IPN or stamped InvenTree Part PK, but no session valid for the current document generation and identifiers), POPULATED (a populated session belongs to the current active-document generation and identifiers). Busy, failure, and confirmation are presentation concerns, not states.

**Fetch**:
Retrieve an InvenTree part by IPN (or InvenTree Part PK) from the server and display its field values as a preview in the Task Pane.
_Avoid_: load, sync, pull

**Link Mismatch**:
The condition where the **InvenTree Part PK** stamped on a document resolves to an InvenTree part whose IPN or Revision disagrees with the document's stamped values. Surfaced during **Fetch** as a confirmation prompt before the Task Pane loads the PK-addressed part.

**Apply** (Apply to SW Doc):
Write fetched InvenTree preview values into the SolidWorks Document Properties of the active document. Direction: InvenTree → SW. Labelled "Apply to SW Doc" in the UI.
_Avoid_: write, import, save to document

**Push**:
Send SolidWorks Document Property values to InvenTree, updating the server record. Direction: SW → InvenTree.
_Avoid_: upload, sync, export

**Part Sync**:
The umbrella term for a Fetch followed by one or more Apply or Push operations on a single part.
_Avoid_: sync, update, comparison

**BOM Compare**:
The assembly-level workflow: diff the SolidWorks BOM table against the InvenTree BOM and selectively push lines.
_Avoid_: BOM sync, BOM check

**BOM Keyword**:
A user-configurable string the engineer includes in their SolidWorks BOM feature name (e.g., "InvenTree BOM") to identify which table to use during BOM Compare. Defaults to `"inventree"`.
_Avoid_: BOM filter, table name, BOM template

**SW Note**:
The one InvenTree Note per part that carries the **Notes** the add-in Fetches and Pushes, on servers that keep notes as Note objects (InvenTree API v537+). The add-in marks it with a metadata tag on its first Push; until then it is the oldest note on the part titled with the **Note Title**. Other notes on the part are never written.
_Avoid_: primary note (the primary flag plays no part)

**Note Title**:
The **Property Mapping** setting that names the **SW Note** (default "SW Note"; any language). It finds an untagged note and titles the notes the add-in creates; a tagged note keeps working after it is renamed, and Push never retitles it.
_Avoid_: note name, notes property (it is not a SolidWorks Document Property)

**BOM Column Alias**:
A comma-separated list of SolidWorks BOM column header names that the add-in treats as the same InvenTree BOM line item field (e.g. IPN, Qty, Length, Reference, Note).
_Avoid_: BOM column mapping, BOM header

**Cut-Length Line**:
A BOM line for stock cut to length, such as a weldment cut list row: the length of one piece times a number of pieces (`4 × 600 mm`). A SolidWorks BOM row is a cut-length line when its Length cell holds an amount; its Qty is then the piece count. InvenTree stores the length as the line's amount and the count as its piece count.
_Avoid_: length row, stock line

**BOM Diff State**:
The per-line classification result of a BOM Compare: Match / New / Conflict / InvenTreeOnly / NoIpn / IpnNotFound / Ambiguous / IpnMismatch.

**Create Part**:
The workflow of creating a new InvenTree part record from the active SolidWorks document.

**Viewport Capture**:
Rendering the active SolidWorks 3D viewport to an image file for upload to InvenTree as a part thumbnail.

**Document Type**:
The type of the active SolidWorks document: Part, Assembly, Drawing, or Unknown.
_Avoid_: file type, SW type

**Document Token**:
The add-in's session-scoped identity for the active SolidWorks document: the file path for a saved document, the window title for an unsaved one. A different token marks a document switch and advances the **Task Pane** document generation; an equal token marks a refresh of the same document. Save As or rename produces a new token.
_Avoid_: document id, SW id

**Status Entry**:
One unit of add-in status: text + severity + persistence class + the domain fact or action it reports. Status surfaces display a projection of entries — suppressed entries are retained and re-emerge; they are never overwritten. See ADR-0024.
_Avoid_: status message, status text

**Transient Status**:
A **Status Entry** class for action lifecycle: an in-progress phase ("Fetching…") then a terminal result ("Fetch complete", "Error: …"). Reigns on the **Task Pane** status strip until the next action result or an invalidating state change, then decays — never on a timer.
_Avoid_: toast, notification

**Persistent Status**:
A **Status Entry** class projected from domain facts (server configured, credential saved, last-probe connection verdict, Mapping Health, document/link state). Emitted only when attention is needed — healthy facts emit no entry. An Error-tier entry persists until the condition is remedied.
_Avoid_: indicator, banner

## Relationships

- An **IPN** links a SolidWorks document to an InvenTree part, but an IPN may resolve to multiple InvenTree parts — disambiguated by Revision
- A **Property Mapping** governs which **SolidWorks Document Properties** are read or written during **Fetch**, **Apply**, and **Push**, and which SolidWorks BOM column headers are recognized during **BOM Compare**
- An **InvenTree Part PK** is associated with exactly one InvenTree part and is distinct from the **IPN**
- **BOM Compare** operates on an Assembly **Document Type** and uses the **BOM Keyword** to locate the source table
- **Mapping Health** determines whether **Fetch**, **Apply**, **Push**, **Create Part**, and **BOM Compare** are allowed
- Each BOM line in a **BOM Compare** result carries exactly one **BOM Diff State**

## Example dialogue

> **Dev:** "When the engineer clicks Compare BOM, do we re-fetch from InvenTree?"
> **Domain expert:** "No — Compare BOM runs against the Part Sync session already in memory. The button stays disabled until the Task Pane is POPULATED; **Fetch** is what populates the session."

## Flagged ambiguities

- "sync" is used loosely but means different things: **Part Sync** (field comparison + apply/push) vs **BOM Compare** (BOM diff + push). Use the specific term.
- `BomCompareViewModel` previously used "Apply" (`ApplyAsync`, `ApplyEnabled`) for its SW → InvenTree BOM push operation — conflicting with **Apply** (InvenTree → SW). Resolved: renamed to `PushAsync` / `PushEnabled` / `IsPushing` to match the UI label "Push Selected to InvenTree" and the domain term.
