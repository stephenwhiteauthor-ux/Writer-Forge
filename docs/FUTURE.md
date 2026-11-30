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

## Tab stops — remaining limitation

Tab expansion is insertion-time: pressing Tab measures the line and
inserts literal spaces/leader characters (plus `│` for Bar tabs).
Stops themselves persist per-paragraph in `.wforge` (`ParaFormats`
records) and re-expand existing `\t` chars when applied or loaded.

What still doesn't match Word: already-expanded text is literal — if
the user later moves a stop, previous expansions don't reflow, and
expanded runs can't be distinguished from typed spaces. True parity
needs render-time expansion (keep `\t` in the document, expand during
page slicing / draft layout) which WPF's RichTextBox can't do natively
— it would require a custom text view or post-layout inline
replacement. Parked unless the editor is ever rebuilt on a different
text stack.
