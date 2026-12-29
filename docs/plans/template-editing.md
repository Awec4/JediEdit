# Template editing

[Plan index](README.md) · [Roadmap](../ROADMAP.md)

[TemplateService](../../Services/TemplateService.cs) and EnumDataService each read a directory. First prove user overrides work on restart with the bundled files unchanged. The visual editor follows separately.

## Overlay loading and editing

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| TPL-01 | Ready | M | — | Resolve formats by ID with defined duplicate-ID handling, filename-specific precedence, bundled fallback and overlay revision; lookup currently takes the first matching declaration. Test a valid override, an unrelated bundled format and a malformed override with fallback and diagnostics. Reverse discovery order in a test and require identical results; include a bad pattern and a missing enum. |
| TPL-02 | Proposed | M | — | Override enum data and descriptions. Verify invalid overlays preserve defaults. |
| TPL-03 | Proposed | M | TPL-01, TPL-02 | Reload forms and columns after save. Verify dirty values survive and removed overrides restore defaults. |
| TPL-04 | Proposed | L | TPL-03 | Split field and layout editing from import/export. Validate before saving and test reset and reimport. |

- **Template overlays** — load user templates from
  `%AppData%/JediEdit/templates/formats/*.json` after the app templates, with
  overlays winning by format id. Keep `Templates/` read-only and authoritative for
  generator tests.
- **Enum overlays** — load user enum data and descriptions from
  `%AppData%/JediEdit/templates/enums/*.json` after the app enums, so acceptable
  values can be edited without changing bundled files. Malformed overlays fall
  back to app defaults.
- **Template editor window** — copy an app template to an overlay and edit format,
  extensions, entry type, header, entry-name field, fields (add/remove/reorder,
  type, enumRef, bounds, quoting, description), sections, grid columns, and dynamic
  field patterns. Include JSON preview, schema validation before save, reset to app
  default, and import/export.
- Apply saved templates immediately by rebuilding forms and grid columns.
- Test precedence and malformed overlay fallback. Display validation errors without throwing.
- Do [AUD-02](platform-maintenance.md#aud-02-dynamic-field-rules) before TPL-01. Dynamic fields
  lose `Min`, `Max` and `Regex` in the form but not in the scan, which an overlay could expose.
- Stricter and better explained bundled templates are tracked as
  [AUD-10 and AUD-21 to AUD-24](platform-maintenance.md#audit-follow-ups).
