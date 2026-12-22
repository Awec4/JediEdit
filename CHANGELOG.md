# Changelog

All notable changes to JediEdit are documented here. The project has no tagged
releases yet; changes are grouped under Unreleased.

## Unreleased

### Added

- Documentation: root `README.md`, `AGENTS.md`, user guide, architecture notes,
  testing guide, contribution guide, template schema reference, enum data
  reference, changelog, `.editorconfig`, and CI workflow.
- Template-driven `.mbch` form editing with section tabs, typed field editors,
  conditional/variant fields, block-list instances, validation, and description
  regeneration.
- Raw-text editor tab synchronized with form edits.
- Diagnostics pane with explicit fixes for duplicate keys and blocks, unknown keys,
  invalid values, and `.mbch` size limits.
- Profile management, settings persistence, themes, and tunable power-estimate
  weights.
- Safe save flows: loose copies, confirmed overwrites, and new-pk3 saves.
- Byte-exact round-trip parser and corpus-backed golden tests.

### Changed

- Vendored the mbii-foundry schema and data under `Vendor/mbii-foundry` so the
  repository builds and regenerates templates without a sibling checkout.
- Async loading of files and archives with busy-state handling and corpus-driven
  enum token merging.

### Fixed

- Untouched forms no longer mark files edited or rewrite authored token order,
  casing, spacing, or omitted levels.
- Unsaved-changes dialogs and revert flows behave correctly on close and profile
  switch.
- Unchecking boolean and filter toggles now applies both directions.
