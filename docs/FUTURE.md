# Future ideas / backlog

Things discussed but deliberately not built yet. Not committed work —
note them here so they aren't lost.

## Template editing UI (maybe)

The `.forgedotm` template system stores everything in `template.json`
(styles, docDefaults, page setup) but there is **no user-facing editor
for templates**. Today the only way to change a template is:

- Save as Template from a document you formatted by hand, or
- Edit `template.json` inside the `.forgedotm` ZIP by hand.

A future "Templates" menu/dialog could let the user adjust template
settings directly — style definitions, default fonts, page setup —
without round-tripping through a document. Word's equivalent is the
"Modify Style" / template organizer UI. May or may not happen.

Related template gaps already known:

- `preview.png` thumbnails for the New-from-Template picker
- "Update document styles" re-sync for existing docs
  (`TemplatePath` / `UpdateStylesOnOpen` are stored, nothing acts on them)
- DOCX `styles.xml` import/export mapping
- Macros / AutoText carried inside templates (ZIP format has room)

## Tab stops — reflow is marker-based, not layout-time

Tab expansion inserts a 1pt ZWSP marker followed by literal
spaces/leader characters (plus `│` for Bar tabs). A debounced pass
(`RunTabReexpandPass`, ~400ms after edits) re-measures every marked
expansion and rewrites the ones whose geometry changed — text edits,
font/format changes, indent changes and stop moves all reflow, on both
the draft document and the page slices (slice edits merge back through
the normal pipeline). Stops persist per-paragraph in `.wforge`
(`ParaFormats` records) and `\t` chars expand retroactively.

Remaining gaps vs Word:

- The marker is a real (invisible) character — deleting it orphans the
  expansion as plain text; copying marker+expansion into another
  paragraph re-flows against *that* paragraph's stops (usually desired).
- Measurement is heuristic (line-start walk + FormattedText probing),
  not a real layout engine — exotic wraps/inline objects near a tab can
  mis-measure; regions under the caret are skipped until focus moves.
- ZWSP survives RTF (`\u8203`) and `.wforge`, so exports stay intact.
- True layout-time tabs (store `\t`, resolve in the renderer) remain
  parked — WPF's RichTextBox has no tab-stop API.

## Features removed from Options (no backing implementation)

These Options settings were removed because nothing implemented them.
Listed here in case the features are wanted later — each is a real
project, not a checkbox fix.

- **Image processing pipeline** — default DPI, compress-on-save, max
  size, preserve-original, discard-cropped-data. Images are currently
  inline WPF `Image` elements with insert/resize only; the spec
  (`WordProcessor-Spec-v1.0.md` §7) also wants captions, alignment and
  text wrapping — a pipeline would make all of these meaningful.
- **Floating objects / text boxes** — needed before object anchors,
  crop marks, and real text wrapping make sense. Spec §8.
- **Hidden text** — per-run hidden attribute plus a view toggle and
  print suppression. Would also need DOCX `w:vanish` round-trip.
- **Crop marks** — print-only marks at page trim edges; needs a print
  pipeline concept of trim vs bleed.
- **Localization** — display-language and authoring-language settings.
  The UI is English-only today.
- **Writing style** — formal/casual/technical would need LanguageTool
  rule-category filtering or a style guide layer.
- **Compatibility modes** — Word-version/ODF compat would need a real
  compat engine deciding which features degrade per mode.
- **Quick Access Toolbar** — customizable QAT above/below the ribbon.
  Ribbon commands would need stable IDs to make this work.
- **Add-ins / plugin system** — no loader exists; the Add-Ins page was
  a placeholder grid.
- **Cursor width** — WPF exposes no caret-width API; would need a
  custom caret rendered over the selection.
