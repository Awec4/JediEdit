# Template editing

[Plan index](README.md) · [Roadmap](../ROADMAP.md)

[TemplateService](../../Services/TemplateService.cs) and EnumDataService each read a directory. First prove user overrides work on restart with the bundled files unchanged. The visual editor follows separately.

## Overlay loading and editing

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| TPL-01 | Ready | M | AUD-02 | Resolve formats by ID with defined duplicate-ID handling, filename-specific precedence, bundled fallback and overlay revision; lookup currently takes the first matching declaration. Test a valid override, an unrelated bundled format and a malformed override with fallback and diagnostics. Reverse discovery order in a test and require identical results; include a bad pattern and a missing enum. |
| TPL-02 | Proposed | M | TPL-01 | Override enum data and descriptions. Verify invalid overlays preserve defaults. |
| TPL-03 | Proposed | M | TPL-01, TPL-02 | Reload forms and columns after save. Verify dirty values survive and removed overrides restore defaults. |
| TPL-04 | Proposed | L | TPL-03, TPL-05 | Split field and layout editing from import/export. Validate before saving and test reset and reimport. |
| TPL-05 | Proposed | M | TPL-01, TPL-02 | Version format and enum overlays. Preview migrations and resets, confirm replacements, back up original bytes and validate a sibling temp file before atomic publication. Test schema drift, newer versions, interrupted writes, rollback and a concurrent user edit. |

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
- Apply saved templates immediately by rebuilding forms and grid columns.
- Test precedence and malformed overlay fallback. Display validation errors without throwing.
- [AUD-02](platform-maintenance.md#aud-02-dynamic-field-rules) aligned dynamic field validation before TPL-01.
- Stricter and better explained bundled templates are tracked as
  [AUD-10 and AUD-21 to AUD-24](platform-maintenance.md#audit-follow-ups).
