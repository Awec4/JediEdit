# Template editing

[Plan index](README.md) · [Roadmap](../ROADMAP.md)

[TemplateService](../../Services/TemplateService.cs) and EnumDataService each read a directory. First prove user overrides work on restart with the bundled files unchanged. The visual editor follows separately.

## Overlay loading and editing

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| TPL-01 | Ready | M | AUD-02 | Resolve formats by ID with defined duplicate-ID handling, filename-specific precedence, bundled fallback and overlay revision; lookup currently prefers an exact filename, then takes the first declaration with a matching extension. Test a valid override, an unrelated bundled format and a malformed override with fallback and diagnostics. Reverse discovery order in a test and require identical results; include a bad pattern and a missing enum. |
| TPL-02 | Blocked | M | TPL-01 | Replace an enum and its descriptions as one unit by ID. Reject duplicate IDs, invalid entries or missing references with diagnostics. Verify bundled fallback in both discovery orders. |
| TPL-03 | Blocked | M | TPL-01, TPL-02 | Prepare the new template set, forms and columns before swapping. Preserve edited text. Delay a swap that would orphan pending input. Test removal, type changes, retry and an invalid overlay. |
| TPL-04 | Blocked | M | TPL-03, TPL-05 | Copy a bundled format to a user draft. Add, remove, reorder and validate scalar fields and their settings with JSON preview. Save and reset one field without touching bundled bytes. |
| TPL-05 | Blocked | M | TPL-01, TPL-02 | Version both kinds of overlay. Preview changes, confirm replacement, back up exact bytes, check the revision and validate a sibling temporary file before atomic publication. Test future versions, drift, interrupted writes, rollback and concurrent edits. |
| TPL-06 | Blocked | M | TPL-04 | Edit header, extension and entry rules, sections, grid columns and dynamic patterns. Preview the rebuilt form. Test a moved field, a dangling column and conflicting patterns. |
| TPL-07 | Blocked | S | TPL-05 | Import or export one format or enum via the versioned validation path. Round-trip a user file, cancel a collision and reject a newer schema without overwriting it. |

### TPL-01 Format overrides

Load on restart only. Reject duplicate IDs within a layer with a diagnostic
and fall back to a unique bundled match. Prefer a matching filename over
a generic extension. Exercise both discovery orders in temporary roots.
Never rewrite user JSON during discovery. TPL-05 owns migration and recovery.

- **Template overlays** — load user templates from
  `%AppData%/JediEdit/templates/formats/*.json` after the app templates, with
  overlays winning by format id. Keep `Templates/` read-only and authoritative for
  generator tests.

### Later overlay work

- **Enum overlays** — load user enum data and descriptions from
  `%AppData%/JediEdit/templates/enums/*.json` after the app enums. Fall back
  to app defaults on malformed input.
- **Template editor window** — copy an app template to an overlay and edit format,
  extensions, entry type, header, entry-name field, fields (add/remove/reorder,
  type, enumRef, bounds, quoting, description), sections, grid columns, and dynamic
  field patterns. Include JSON preview, schema validation before save, reset to app
  default, and import/export.
- Publish valid overlays together. Keep the last good forms and columns active until pending edits can be carried over or the user resolves them.
- Test precedence and malformed overlay fallback. Display validation errors without throwing.
- [AUD-02](platform-maintenance.md#aud-02-dynamic-field-rules) aligned dynamic field validation before TPL-01.
- Stricter and better explained bundled templates are tracked as
  [AUD-10 and AUD-21 to AUD-24](platform-maintenance.md#audit-follow-ups).

### Reload and recovery boundaries

Use version 1 for new files. Treat an unversioned file as a legacy input for
explicit preview. Never upgrade on discovery. Keep newer versions untouched
and explain the fallback. A reset removes only the selected override after
backup and confirmation. Refresh descriptions and grid columns from the same
revision. Retain filters and selection by stable field identity where possible.
Exercise failed validation and a canceled reset with a dirty document.
