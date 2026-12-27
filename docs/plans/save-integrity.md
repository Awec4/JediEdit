# Save integrity

[Plan index](README.md) · [Roadmap](../ROADMAP.md)

Consistent saving is the first release priority from the
[code and plan review](../research/code-and-plans-audit-2026-12-27.md#save-and-validation-findings).
Ordinary Save, close-time save and mixed asset saves must validate exactly the
bytes and members about to be published. Start with failing regression tests
for SAVE-01 to SAVE-04, following the review's
[recommended order](../research/code-and-plans-audit-2026-12-27.md#recommended-order).
These are preconditions for [ASSET-02 and ASSET-03](asset-authoring.md#editing-every-asset):
no mixed model or text publishing until a staged rename plus a dirty document
can be reviewed, canceled, retried and reopened without touching an unrelated
member. Game rules in the review come from repository evidence; verify them
before tightening enforcement.

## Save validation and member identity

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| SAVE-01 | Done | M | — | Validate the exact pending editor documents included in each output before writing, on the mixed-asset route as ordinary Save does. Distinguish unrelated opaque replacements. Assert refusal with no target, retained staged rename and dirty text; correct the value and verify both changes survive reopening. Test an ordinary error that permits an explicit override. |
| SAVE-02 | Done | M | — | Reject ambiguous edited member names initially, as the asset writer does, so one text edit cannot replace multiple members. Test exact, case-only and slash-normalized collisions with one and two edits, plus a clean duplicate beside an unrelated edit. Verify the untouched member byte for byte. Later carry archive revision and member ordinal through selection and writing. |
| SAVE-03 | In progress | M | SAVE-02 | Use the profile path comparer for physical sources throughout Save All, group loose documents separately and track successful writes by file and captured revision. Keep virtual game-name matching separate. On a case-sensitive filesystem assert two distinct output prompts and contents, and that canceling the second keeps the window open. Implemented with the profile comparer in Save All grouping, the save coordinator and new-pk3 preparation; the two-prompt integration test is guarded to case-sensitive volumes and still needs a Linux run (CI is Windows-only). |
| SAVE-04 | Done | M | — | Copy original bytes for clean documents so malformed BOM text cannot silently change. First audit callers that mutate tokens directly without `MarkEdited`. For edits, verify lossless decoding as the asset inspector does and offer original export when decoding fails. Test an unrelated field edit, a real encoded U+FFFD, BOM variants and legitimate Windows-1252 input. |
| SAVE-05 | Proposed | M | SAVE-04 | Detect same-name external changes before publication: verify a source stamp before and after copying, compare conflicting member bytes against the loaded baseline and offer reload or explicit resolution. Recheck the confirmed baseline at publication to close the overwrite confirmation window, and document residual filesystem races. Cover unrelated and edited-member changes, cancellation and retry; reuse the checks in mixed saves. |
| SAVE-06 | Proposed | S | — | Stop a warning from hiding a harder error in single-result validation: return all issues or select major, then error, then warning. Test `homing` with `0.5f`, `2f` and `2` across live feedback, the grid, Diagnostics and save confirmation together. |
| SAVE-07 | Proposed | S | — | Verify the target loader's encoding and trimming before changing the length check's severity. Specify units per rule so byte limits are checked in encoded bytes, not trimmed UTF-16 length. Test 30, 31 and 32 encoded bytes, quoted spaces and a single-byte encoding. |
| SAVE-08 | Proposed | S | — | Preserve explicit empty archive directories in the writer, or document the package policy if they are intentionally dropped. Check empty and nonempty directories separately from file payload equality. |

Audit evidence per task: B01 (mixed saves skip the load check), B02 (one edit
replaces multiple members) and B04 (malformed BOM) were observed with probes;
B03 (host paths merging on case-sensitive volumes) was inspection. B05
(external changes), B06 (warning hiding an error) and B08 (empty directories)
were observed; B07 (length units) needs loader verification first. See the
[review sections](../research/code-and-plans-audit-2026-12-27.md#save-and-validation-findings)
for reproduction recipes.

**Exit check.** Ordinary, close-time and mixed saves agree on rejected edits.
Untouched members match their original bytes on Windows and on a case-sensitive
host, and a canceled or refused save retains its pending edits.

**Evidence (SAVE-01 to SAVE-04).** `SaveIntegrityTests` covers the B01 mixed-save
refusal and override, destination checks for renamed and duplicated edits, the
eight-file confirmation limit, B02 exact/case/slash duplicate refusal with clean duplicates
preserved byte for byte, B03 comparer grouping (the close test probes its directory
and exercises one or two prompts, with the two-prompt branch pending a Linux run),
and B04 clean-copy plus lossy-edit refusal
for all three malformed BOM inputs, a real U+FFFD, valid UTF-16 and Windows-1252.
The SAVE-04 caller audit found every production token mutation already calls
`MarkEdited` (form commits, stage/block/class-list edits, diagnostic fixes and raw
replacement), so clean documents can return their original bytes.
