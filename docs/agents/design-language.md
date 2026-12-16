# UI design language

The add-in's visual vocabulary — the patterns reused whenever a change touches `SwInventreeAddin/UI/*.xaml` or adds anything the engineer can see (a control, a grouped section, a status surface, a dialog). The enforceable rules live in `coding-standards.md` `## UI Design Language`; this doc is the vocabulary they cite. Find the matching pattern here before inventing a new one — when none fits, say so in the PR so the new pattern can be reviewed on its own merits.

Tokens are defined in `SwInventreeAddin/UI/DesignTokens.xaml` — this doc says when to reach for each one.

## Surfaces

- **Task Pane** (`TaskPaneView.xaml`) — the persistent SolidWorks side panel. Bottom-docked status bar; scrollable content stacked in sections.
- **Settings window** (`SettingsWindow.xaml`) — modal dialog; Server Connection card + credential form, Property Mappings, BOM keyword, footer action row.
- **Dialogs** (`BomCompareWindow`, `CreatePartWindow`, `PropertyMappingEditorWindow`, `MessageDialog`, `PushRevisionConfirmDialog`, `BomTableMissingDialog`, `ImageCropWindow`) — owned, centered pop-ups for focused tasks and prompts.

## Chrome — every window

- A 4px `BrushAccentBlue` accent stripe runs across the top of every window.
- Dialogs are `SizeToContent="Height"`, `ResizeMode="NoResize"`, `WindowStartupLocation="Manual"`.
- Centering and ownership come from `WindowCentering.Attach(this, owner)` — top-level windows are owned by the SolidWorks window handle, child dialogs by the window that opened them (ADR-0015).
- Message-box-style prompts go through `MessageDialog` — never `MessageBox.Show` (it can't center on the owner; ADR-0015).

## Typography and text roles

- `FontBody` is Segoe UI; `FontSizeBody` is 12; `FontSizeHeading` is 13.
- Primary text uses `BrushForeground`; help text uses `BrushSubtle` in a wrapped `TextBlock` directly under the field it explains.
- Section titles use `SectionTitleStyle` (SemiBold body text); inside a banded section header the same style is bumped to `FontSizeHeading`. Each section's one-line intro and per-field help text use `SectionIntroStyle` (11px `BrushSubtle`, wrapped).
- Field labels use `FieldLabelStyle`; comparison-grid column headers use `ColumnHeaderStyle`; muted headers over editable column pairs use `SubtleColumnHeaderStyle` (11px SemiBold `BrushSubtle`, left-aligned).

## Sections and containers

- **Task Pane section header** — a grey band (`BrushSectionHeader`, `Padding="6,4"`) with a 3px `BrushAccentBlue` stripe down its left edge and a SemiBold `FontSizeHeading` title.
- **Settings section header** — the same banded header as the Task Pane (grey band + 3px blue left stripe + `SectionTitleStyle` title at `FontSizeHeading`), inset within the window's body padding. The band is the separator — no `Separator` elements between sections — and a one-line `SectionIntroStyle` intro follows it. Whitespace stays between the window's top accent stripe and the first band. All section content — intros, edit surfaces, status bars, and action rows — spans the band's full body width.
- **Card** — a `Border` with `BrushBorder` 1px, `Padding="10,8"`, `Margin="0,8,0,0"`, headed by a SemiBold label, on `BrushCardSummary` (#f9f9f9) — the grey *summary* surface for a saved-state digest like the Server Connection status card. Grey is summary, white is edit. A card that carries an action row keeps standard chrome buttons — contrast comes from the light summary fill vs grey buttons, never a one-off button fill.
- **Bordered group** — same chrome (`BrushBorder` 1px, `Padding="10,8"`, `Margin="0,8,0,0"`) on `Background="White"` — the canvas color. It fences one logical *choice or edit region* (the credential group — username+password OR API key; the mapping file radios + paths). The group's label sits **outside** the box in `FieldLabelStyle` — "Credential" leads its box the way "Server URL" leads its field. White keeps the edit surface distinct from a grey summary card when the two stack, and matches the field-fill convention: interactive surfaces are white, chrome and summary are grey.

## Fields and input

- `SWFieldStyle` (TextBox, 28px) and `SWPasswordBoxStyle` — white background, `BrushBorder` 1px, a `BrushAccentBlue` 2px focus ring.
- `ValueFieldStyle` — `SWFieldStyle` for read-only value display: the tooltip echoes the field's own text and is suppressed while the text is empty (no empty tooltip rectangle on a blank field). Never set a local `ToolTip` on a field using it — a local value outranks the suppression trigger; a field needing a different tooltip uses a different style.
- `InvenTreeFieldStyle` — `ValueFieldStyle` with cream `BrushInventreeField` and read-only. Reserved for values that came *from* InvenTree — the color itself signals "server data, not editable".
- Spacing tokens: `PanelPadding` (Task Pane content margin), `RowSpacing` between stacked controls, `SectionSpacing` between sections.

## Buttons and icons

- `PrimaryButtonStyle` (InvenTree blue) — exactly one per dialog: the commit action (`Save`, `IsDefault`).
- `SecondaryButtonStyle` (chrome grey) — everything else. 28px normally, 24px inside card toolbars.
- `DangerButtonStyle` — the destructive role: `BrushStatusError` text and a 1px `BrushStatusError` outline on a transparent fill, with a `#FDECEA` light-red hover tint (style-level `IsMouseOver` trigger — it outranks the inherited grey template hover). Reserved for actions that discard something saved (e.g. Remove API key on the status card).
- Icon pattern: label `TextBlock` followed by a Segoe MDL2 glyph `TextBlock` at `FontSize="13"`, `Margin="6,0,0,0"`. The glyph map lives in ADR-0009.
- Button rows use a `Grid` with `*` / `8` / `Auto` columns — a status bar or stretchy content on the left, buttons on the right separated by 8px columns.
- `CardToolbarButtonStyle` — a `SecondaryButtonStyle` carrying only the 24px/0-margin card-toolbar chrome (standard grey fill — buttons match other buttons). A card's action row (e.g. the Server Connection card toolbar) sits under a 1px `BrushBorder` divider and spans the card: change actions grouped left on this style, the destructive action anchored right.
- `CardToolbarDangerButtonStyle` — the card-toolbar variant of the destructive role: `DangerButtonStyle` at the same 24px/0-margin chrome. A destructive action inside a card toolbar wears this, never `DangerButtonStyle` plus local overrides.

## Status — color means severity

Every status surface displays **Status Entries** — text + severity + persistence class + the domain fact or action it reports (ADR-0024; vocabulary in `GLOSSARY.md`). Entries are **Transient** (an action's in-progress phase, then its terminal result) or **Persistent** (a domain fact surfaced only when it needs attention — healthy facts emit no entry). The Task Pane strip is the aggregation surface: it projects the top entry — a reigning transient at any severity, else the highest-severity persistent — and lists suppressed entries in its tooltip. Every other bar is a scoped projection of its own domain. Which domain emits which entries: `docs/agents/status-producer-map.md`.

- The severity palette is `BrushStatusSuccess` / `BrushStatusWarning` / `BrushStatusError` / `BrushStatusNone`, plus `BrushStatusNotTested` (hollow-dot grey) and `BrushAccentBlue` (configured, unprobed).
- **Status bar** — `StatusBarControl`: a 32px strip with a 4px severity stripe and selectable read-only text (`StatusBarTextStyle`). The stripe carries the severity, the text carries the message. Bars are scoped — each projects its own domain's entries (the Server Connection bar reports connection actions; the footer bar reports Apply/Save).
- **Status dot** — the 10px ellipse on the Settings status card. Filled severity color for probed states; hollow (`Transparent` fill, `BrushStatusNotTested` stroke) for not-tested; `BrushAccentBlue` for configured-but-unprobed.
- The Task Pane's own status bar follows the same stripe + severity-icon convention, docked to the bottom.

## Reference material

- `docs/screenshots/` — screenshots of the current UI.
- `docs/sw-addin-layout.pen` — the design source of truth; mocks of every shipped window plus the Style Reference card. Edit it in the Pencil desktop app or VS Code extension; cloud sessions cannot open it. When this doc and the .pen file disagree, the .pen file shows the original intent.
- ADRs with UI decisions: 0009 (icon font + glyph map), 0010 (button spacing), 0015 (window centering), 0018 (mapping status), 0022 superseded by 0023 (Settings credential state and disclosure).

## Known drift

- History: Settings section headers drifted to plain `SectionTitleStyle` lines + `Separator` breaks, which this doc had recorded as convention; #330 restored the .pen file's banded header and moved each section's edit region into bordered groups. The summary card also left white for `BrushCardSummary`.
- Task Pane BOM Comparison section ships without the .pen mock's "Assembly only." hint and "No BOM loaded." status line — maintainer ruled them mock annotation during QA on #390 (the section is already assembly-only, and the status was a constant with no session fact behind it). "Compare BOM" also keeps the accent primary style where the mock draws section-header grey — a maintainer pick like the grey Create-button deviation.
- `PropertyMappingEditorWindow`'s right column header ships as "SolidWorks Custom Property" — the .pen mock's verbatim label (and SolidWorks' own "Custom Properties" name). Maintainer ruling on #377: the mock's shipped-string text wins over GLOSSARY.md's "custom property" avoid-term here; "SolidWorks Document Property" stays canonical for identifiers and prose.
- `PushRevisionConfirmDialog` keeps its 50/50 stretched Push/Cancel pair and the "Push" label with the upload glyph — maintainer ruling on #378 over the mock's right-aligned 70px "Confirm" pair (big click targets preferred; "Push" is the GLOSSARY.md term and matches BOM Compare's "Push Selected to InvenTree" footer). Its banded header title is per-flow ("Push Name" / "Push Description" / "Push Revision" / "Push Notes") via the dialog's `title` constructor parameter — the dialog is shared by all four Task Pane field pushes, which the mock's single revision drawing did not account for.
