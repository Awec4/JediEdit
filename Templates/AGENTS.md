# Templates

Edit formats/*.json and enums/*.json directly. Shared definitions live in sections/,
blocks/ and enum-values/. Check the relevant schema README and inspect composed data
with tools/inspect-template.ps1 or tools/inspect-enum.ps1 before expanding large files.
Verify edits against game code and update corresponding template tests.

Use format schema v1 (Format, Extensions, Fields, Grid, Sections, Computed, DynamicFields).
Enums have Id and Values with Value, Label, Description and optional lengths or rank data.
Add formats through templates and diagnostics/validation hooks. Keep format logic out of UI.
