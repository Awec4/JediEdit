Source metadata vendored from the mbii-foundry project (Apache-2.0, see `LICENSE`).

These files are checked in so JediEdit builds, runs, and regenerates its templates
without a sibling mbii-foundry checkout. Only the inputs consumed by the editor's
template/enum generators are kept here:

- `schemas/mbch_schema.json` → `Templates/formats/mbch.json` (`JEDITEDIT_REGEN_MBCH=1`)
- `schemas/enums/*.json` + `data/*.json` → `Templates/enums/*.json` (`JEDITEDIT_REGEN_ENUMS=1`)

To pick up upstream changes, replace the files under `schemas/` and `data/`, then
run the regeneration test steps and commit the regenerated templates.
