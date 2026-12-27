# JediEdit code and plan review

Reviewed 27 December 2026 against `ec19841` and the reorganized plans in the working tree.
[Findings](#save-and-validation-findings) · [Measurements](#performance) · [Template review](#templates) · [Recommended order](#recommended-order)

**The first release priority is consistent saving.** An ordinary PK3 save can change
an unselected duplicate. The asset browser protects against that ambiguity but can
publish a text edit that ordinary Save would refuse. One shared validation step
should check exactly the bytes and members about to be published.

## Coverage and evidence

- Inventoried 355 tracked C# and Avalonia files (61,738 lines, including 111 test
  files). Reviewed representative paths from loading to parsing, forms, raw edits,
  diagnostics, references, duplicate resolution, saves, close, asset inspection,
  previews and CI. Reviewed the roadmap and active plans against those paths.
  This is a risk-based review, not a line-by-line certification.
- Inspected template metadata across formats, blocks and sections. The 1,229
  objects with both `Field` and `Type` are raw declarations. Includes, variants,
  shared blocks and game overrides change the counts users see.
- Copied tracked working files into an isolated tree without local game data,
  ignored settings or `ExampleFiles`. On Windows, .NET 10 Debug,
  `dotnet test JediEdit.sln --filter "Category!=Corpus"` passed **1,663 tests**
  with zero failures or skips. Used cached dependencies with NuGet auditing off.
  The first sandboxed build could not write Avalonia's log. A separate sandboxed
  probe host timed out. The isolated runs succeeded with local build permissions.
- Additional temporary xUnit probes used synthetic ZIPs, documents and memory
  streams. These observations are separate from the suite count. The reproduction
  recipes below are proposed regression cases. No production changes or permanent
  test additions were made.
- **Observed** means a probe exercised the path. **Inspection** means the code
  supports the finding but its full user impact was not reproduced. **Risk**
  needs a targeted experiment. No installed games, GPU comparisons, other OS
  runs, live MCP sessions or interactive usability trials were used. Game rules
  below come from repository evidence and should be verified before tightening
  enforcement.

## Save and validation findings

### B01 · High · Observed · Mixed saves skip the load-error check

Create a PK3 containing `x.sab` with a blade block and `numBlades 1`, plus
`other.bin`. Replace the document with the same block using 9 blades. The
[load check](../../Services/LoadErrorCheck.cs#L23) returned one blocking issue.
Rename the binary to `new.bin` in the asset browser and save a fresh PK3.
Reopening the output showed **numBlades 9**.

[Ordinary Save](../../ViewModels/SaveCoordinator.cs#L172) checks edited documents.
The [asset dialog](../../Views/AssetBrowserDialog.axaml.cs#L155) asks for a change
review, then [the browser](../../ViewModels/AssetBrowserViewModel.cs#L477)
passes dirty files to [PrepareAssets](../../Services/SaveService.Assets.cs#L59).
Encoding checks still run through ToBytes. The load check and ordinary diagnostic
confirmation are missing on this route.

**Fix and test.** Validate the exact pending editor documents included in each
output before writing. Distinguish unrelated opaque replacements. Assert refusal,
no target, retained staged rename and dirty text. Correct the blade count and
verify both changes survive reopening. Also test an ordinary error that permits
an explicit override.

### B02 · High · Observed · One text edit replaces multiple members

Put `A.txt = first` and `a.txt = second` in one PK3. Edit only the first
document to `edited` and call SaveToNewPk3. Both output members contained
`edited`. The source stayed intact. [PrepareNewPk3](../../Services/SaveService.cs#L113)
maps normalized paths to bytes. [WriteArchive](../../Services/SaveService.cs#L161)
uses the same replacement on every match. Two dirty inputs can also overwrite
one another in the dictionary before writing.

**Fix and test.** Initially reject ambiguous edited names as the
[asset writer](../../Services/SaveService.Assets.cs#L119) does. Later carry
archive revision and member ordinal through selection and writing. Test exact,
case-only and slash-normalized collisions, one and two edits, and a clean
duplicate beside an unrelated edit. Verify the untouched member byte for byte.

### B03 · High · Inspection · Distinct host paths can merge during Save All

[ProfileSettings](../../Models/Game/ProfileSettings.cs#L19) distinguishes case
on non-Windows systems. [Save All](../../ViewModels/MainViewModel.cs#L769)
lowercases archive paths, and [SaveCoordinator](../../ViewModels/SaveCoordinator.cs#L30)
and PrepareNewPk3 compare them case-insensitively. On a case-sensitive volume,
`Mods/A.pk3` and `Mods/a.pk3` with the same member can become one prompt and
one replacement. The final revision check can accept both files as covered.

**Fix and test.** Use the profile path comparer for physical sources throughout.
Group loose documents separately. Track successful writes by file and captured
revision. On a case-sensitive filesystem assert two distinct output prompts,
distinct edited contents and that canceling the second keeps the window open.
Keep virtual game-name matching separate.

### B04 · High · Observed · Malformed BOM text silently changes bytes

Construct a clean [GameFile](../../Models/Game/GameFile.cs#L183) named `x.txt`
using each input. IsTextContent was true and HasPendingEdits false in all cases.

| Original hex | ToBytes hex |
| --- | --- |
| EF BB BF 41 FF 42 | EF BB BF 41 EF BF BD 42 |
| FF FE 41 00 42 | FF FE 41 00 FD FF |
| FE FF 00 41 00 | FE FF 00 41 FF FD |

[BOM detection](../../Models/Fa/EncodingDetector.cs#L29) chooses a permissive
decoder. The replacement character is itself encodable, so strict output encoding
cannot recover the original. A clean selected member is included in normal Save.

**Fix and test.** Copy original bytes for clean documents. First audit callers
that mutate tokens directly without MarkEdited. For edits, verify lossless decoding
as the [asset inspector](../../Services/AssetInspector.cs#L153) does, and offer
original export when decoding fails. Test an unrelated field edit, a real encoded
U+FFFD, BOM variants and legitimate Windows-1252 input.

### B05 · Medium · Observed · Same-name external changes go undetected

Load `a.txt = first`, edit it in memory, then replace the source archive with
one containing `a.txt = external`. Normal save produced `a.txt = edited` without
a conflict. The missing-name guard passed. The source still contained the external
version. This is a stale merge risk in the new package, distinct from source loss.

Verify a source stamp before and after copying, then compare conflicting member
bytes against the loaded baseline. Offer reload or explicit resolution. Cover an
unrelated external change, an edited-member change, cancellation and retry.
Reuse the checks in [mixed saves](../../Services/SaveService.Assets.cs#L86).

### B06 · Medium · Observed · A warning can hide a harder error

[ValidateValue](../../Services/MbchValidator.cs#L328) returns the first issue.
For a float with Max 1, `2f` returned only the suffix warning with IsError false.
The [suffix branch](../../Services/MbchValidator.cs#L392) appends the range error
second. [Field feedback](../../ViewModels/Form/Fields/FieldViewModel.cs#L274)
and [scope diagnostics](../../Services/FileDiagnosticsService.Scope.cs#L194)
use the single-result method. Full-list callers can still see both.

Return all issues or select major, error, warning in that order. Test
[homing](../../Templates/formats/vwp.json) with `0.5f`, `2f` and `2`.
Check live feedback, the grid, Diagnostics and save confirmation together.

### B07 · Medium · Inspection · The length check uses the wrong unit for byte limits

[LengthIssue](../../Services/MbchValidator.cs#L267) checks trimmed UTF-16
length. [LoadErrorCheck](../../Services/LoadErrorCheck.cs#L134) uses it for
[weaponclass](../../Templates/formats/weapons.json), described as a 32-byte
buffer including the terminator. For example, `weapon_` plus 13 copies of
`é` is 20 UTF-16 units and 33 UTF-8 bytes. Verify the target loader's encoding
and trimming before changing severity. Specify units per rule and test 30, 31
and 32 encoded bytes, quoted spaces and a single-byte encoding.

### B08 · Low · Observed · Empty archive directories disappear

A normal save of `a.txt` plus `empty/` left only the text member.
[The writer](../../Services/SaveService.cs#L161) explicitly skips directory
entries despite promising every entry. Preserve explicit directories or document
the package policy. Check empty and nonempty directories separately from file
payload equality. Recompression alone does not imply changed payloads.

### Concurrency and lifetime risks

- **FIX-01 remains open.** [Selection](../../ViewModels/MainViewModel.Selection.cs#L69)
  checks generation after a worker reads the live document. The check prevents
  stale publication but cannot stop a concurrent read. Pause the worker with a
  barrier, select B, return to A, edit and revert. Assert the active form writes
  into the current document. Compare with the existing
  [snapshot path](../../ViewModels/MainViewModel.RowChecks.cs#L163).
- **Overwrite conflict window.** [CheckOriginal](../../ViewModels/SaveCoordinator.cs#L101)
  runs before confirmation. Change the disk file while the modal is up and
  check whether a second warning appears. Recheck the confirmed baseline at
  publication and document residual filesystem races.
- **Overlay inconsistency.** [Dynamic field creation](../../Services/TemplateService.cs#L710)
  copies selected properties, while [validation](../../Services/MbchValidator.cs#L675)
  returns the prototype. A future dynamic field with Min, Max or Regex could
  behave differently in the form and scan. Test a synthetic bounded field
  before TPL-01. No current shipped violation was established.

## Performance

Single-process Debug observations using Stopwatch and
`GC.GetAllocatedBytesForCurrentThread`. Values are cumulative allocations on
the calling thread, including harness objects. They do not measure retained
memory or end-to-end UI latency. Repeat in Release before setting CI budgets.

| Operation | Scale | Allocated bytes | Elapsed |
| --- | ---: | ---: | ---: |
| ReadBounded | 1,000 reads | 82,480,000 | 25.4 ms |
| ReadBounded | 5,000 reads | 412,400,000 | 52.9 ms |
| OffsetOf sweep | 500 blocks | 47,904,000 | 84.0 ms |
| OffsetOf sweep | 1,000 blocks | 191,808,000 | 328.1 ms |
| OffsetOf sweep | 2,000 blocks | 767,616,000 | 773.5 ms |

1. **Reduce per-member allocation.** Each read used a fresh MemoryStream over
   the same 100-byte array and limit 1,024. [ReadBounded](../../Services/FileService.cs#L251)
   allocates 81,920 scratch bytes, grows a MemoryStream and copies the result.
   Pass validated entry size, read directly into bounded output and check for
   extra bytes. Pool scratch space for unknown lengths. Compare 5,000 tiny
   entries and a near-limit entry, retaining cancellation and overflow tests.
2. **Index serialized block offsets.** Parse N copies of `test\n{\n name a\n}\n`
   and call [OffsetOf](../../Models/Fa/FaDocument.cs#L26) once for every top-level
   block. It rebuilds [RawText](../../Models/Fa/FaToken.cs#L148) for preceding
   tokens. The UI requests one offset per lookup. The sweep models repeated
   navigation. Build a revision-scoped block list and offsets in one pass.
   Invalidate after raw edits, inserts, form commits and revert. Require near-linear
   growth and exact selection after a CRLF edit.
3. **Bound grid measurement.** [EntryGrid](../../Views/EntryGrid.axaml.cs#L249)
   measures rows per column even after reaching the maximum. Its static width
   dictionary retains every distinct measured string. Stop at the cap, skip
   persisted widths, bound cache lifetime by font and view. Measure warm and cold
   rebuilds, then inspect retained strings after ten profile switches.
4. **Coalesce searches.** [Asset filters](../../ViewModels/AssetBrowserViewModel.cs#L146)
   allocate a replacement array per change. [Reference searches](../../Services/ReferenceIndex.cs#L33)
   queue behind a semaphore and the UI discards obsolete results afterward.
   Coalesce rapid input, cancel queued requests and reuse valid per-file scans.
   Test final selection and p95 input latency on 50,000 synthetic members.
5. **Profile backward scrubbing.** [EffectSimulator.Seek](../../Services/Preview/EffectSimulator.cs#L148)
   restarts on reverse motion, potentially replaying 3,000 steps for one seek.
   Coalesce pointer events first. Consider bounded checkpoints only if measured
   frame time still exceeds budget. Compare particles and nested events at fixed
   seeds with full replay.

## UI design

1. **Make diagnostics navigable.** Extend EDIT-02 in the [diagnostics pane](../../Views/DiagnosticsPane.axaml).
   Add a focusable location button, Enter to jump and a return shortcut.
   Target the exact occurrence. Fall back to raw selection when a field is hidden.
   Test duplicate keys, keyboard-only operation and screen-reader announcements.
2. **Give dense forms a section finder.** The [wrapped tab list](../../Views/EntryFormPane.axaml#L788)
   disables both scrollbars. Offer a searchable list with counts for changed,
   invalid and hidden fields. Preserve related-file tabs under EDIT-03.
   Check minimum window size, high scaling and long labels without losing focus.
3. **Explain the output before committing.** In [asset review](../../ViewModels/AssetBrowserViewModel.cs#L425)
   group staged operations and dirty text by source. Show source, output,
   conflicts and the post-save dirty state. Use a scrollable list whose rows
   reveal full paths by keyboard. Test 100 changes with identical basenames.
4. **Expose preview confidence.** Put game target, actual backend and fallback
   reason beside playback controls. Let users copy the information. Simulate
   failed initialization and verify that editing and retry remain available.

## Code structure

Split by ownership and testable behavior. Use characterization tests before
moving code. Keep one FA parser and the existing public binding surface.

| Starting point | First extraction | Boundary and verification |
| --- | --- | --- |
| [MainViewModel](../../ViewModels/MainViewModel.cs), 793 lines, 2,675 across 11 files | Extract a save-session coordinator for prompts, revision tracking and close outcomes. Then isolate selection generations and status timing. | Keep ReactiveUI commands on the host. Test cancel on second source, edits in flight and false transitions. |
| [EntryFormPane](../../Views/EntryFormPane.axaml), 841 lines | Move range/vector, flags/levels and repeatable-block editors into typed controls one family at a time. | Keep VM templates registered at the pane. Verify compiled bindings, focus order, dirty commits and accessible names. |
| [TemplateService](../../Services/TemplateService.cs), 764 lines | Separate schema records, enum metadata, EnumDataService and file dispatch. Create one effective-field resolver for dynamic and named fields. | Snapshot composed output by game before moving loading code. Check duplicate IDs and matching order. |
| [FaParser](../../Models/Fa/FaParser.cs), 741 lines | Extract source cursor and trivia scanning, then list and directive handling behind the same parser. | Preserve token boundaries and all dialect flags. Compare token trees and bytes, including opaque malformed tails. |
| [MbchValidator](../../Services/MbchValidator.cs), 687 lines | Separate scalar results, scope traversal and encoded limits. Retain the load-blocking policy in one place. | Compare all issue severities across live forms, scans and preflight. Include B06 and B07. |
| [AssetBrowserViewModel](../../ViewModels/AssetBrowserViewModel.cs), 505 lines | Extract a pure staged change set for collision checks, revert, winner projection and review. | The UI selects and prompts. The writer consumes one immutable plan. Test rename chains, cancellation and repeated revert. |

## Planned features

1. **ASSET-02 and ASSET-03.** Add B01–B05 as preconditions for mixed model
   and text publishing. Prove one staged rename plus a dirty document can be
   reviewed, canceled, retried and reopened without touching an unrelated member.
   [Current scope](../plans/asset-authoring.md#editing-every-asset)
2. **TPL-01.** [Template lookup](../../Services/TemplateService.cs#L654)
   currently takes the first matching declaration. Define duplicate-ID handling,
   filename-specific precedence, bundled fallback and overlay revision before
   building the editor. Reverse discovery order in a test and require identical
   results. Include a bad pattern and a missing enum.
3. **MENU-01 through MENU-07.** The [menu sequence](../plans/menu-hud-editor.md#delivery-sequence)
   requires undo and redo at the milestone. Add an explicit change-history task
   before keyboard movement. Store a token span, expected revision and prior
   spelling. Test undo after a raw edit and exact restoration of a fractional coordinate.
4. **MAP-02 and AUD-08.** Split [core extraction](../plans/embeemap/02-shared-core.md)
   from the map session. Parser, validation and read-only lookup can be tested
   without MAP-01.02. Keep manifest ownership and overlay precedence dependent on
   the linked fixture. Build a console smoke test with no Avalonia initialization.
5. **MAP-04.** Ship entity template registration, unknown-key handling and
   replacement reference extraction together. Compare NPC, effect and SWGL weapon
   results before and after registration. Keep the [standalone entity work](../plans/embeemap/04-game-data-integration.md#map-entity-and-weather-files)
   independent of embedding. Measure navigation after the offset fix.

## Documentation

1. Add a save behavior matrix to the [guide](../user-guide.md#unsaved-changes-and-saving)
   for loose copy, overwrite, new PK3, mixed assets and model export. Include
   external changes, validation, retained dirty state and source identity. Until
   B01 is fixed, explicitly describe the narrower protection in mixed saves.
2. Generate a field reference from composed templates with game, source fragment,
   aliases, effective occurrence, enum, conditions and units. Cross-link entries
   from HELP-01. Fail CI on stale generated examples and unresolved enum links.
3. Keep [plan status](../plans/README.md) in one place. Add a link and task checker
   for missing dependencies, cycles, repeated IDs and orphan Ready tasks. Distinguish
   archived evidence from release requirements. Run it on clean checkout in CI.
4. Separate synthetic, corpus and manual verification in [testing](../testing.md).
   Document an isolated run for strict corpus exclusion. The [attribute](../../JediEdit.Tests/Support/CorpusFactAttribute.cs)
   checks availability during discovery, so a test filter alone is an incomplete
   isolation mechanism. Add Linux alongside [Windows CI](../../.github/workflows/ci.yml)
   for physical path casing and slash behavior.

## Implemented features

1. **Duplicate review.** Show physical archive, member ordinal, virtual path,
   effective winner and reason in one comparison. Let users navigate from a
   shadowed row to the exact winner. Test equal basenames from two archives
   plus duplicates inside one archive.
2. **References.** Retain occurrence and source span alongside the existing
   [grouped location text](../../ViewModels/MainViewModel.References.cs#L78).
   Offer next/previous occurrence and mark a stale search while refreshing.
   Verify two references within a single block remain independently reachable.
3. **Preview playback.** Save local view presets for camera, frame, seed, target
   and selected material. Restore them on the same asset revision and warn
   when a skin or attachment is missing. Assert that changing presets never
   marks a game document dirty.
4. **Asset inspection.** [Backward reads](../../Services/AssetInspector.cs#L67)
   on compressed streams reopen and skip from the beginning. Cache a small
   window of recent pages per source revision. Test previous/next near EOF,
   cancellation and invalidation after replacing a staged payload.

## File loading and parsing

1. **Align read budgets.** [FileService](../../Services/FileService.cs#L29)
   caps individual archive text members at 16 MiB. Loose text uses ReadAllBytes
   and there is no comparable aggregate archive budget in that loop. Define
   when to stop automatic parsing, retain a browsable member and report why.
   Test many small files, one oversized member and missing files in a batch.
2. **Make partial loading explicit.** One failed text read prevents InstallArchive
   for the entire PK3. [ProfileLoader](../../Services/ProfileLoader.cs#L29)
   isolates archives but cannot explain which members remain usable. Offer a
   clearly labeled read-only partial view with per-member failures. Preserve
   the previous complete profile on failed reload. Prevent repacking from an
   incomplete inventory.
3. **Extend losslessness tests.** A seeded probe with .NET Random(4781) generated
   5,000 strings per extension in order mbch, shader, efx, wpn, ent. Lengths
   were 4–89 using letters a–c, braces, square brackets, slash, CR, LF, tab,
   asterisk, space and double quote. All **25,000** serialized back exactly.
   This checks text identity only. Add edit sequences with generated valid
   nesting, comments, omitted values, byte encodings and undo. Assert the
   changed span, token shape on reparse and dirty state.
4. **Separate detection from editability.** Use one decoding result across file
   loading, raw editing and the inspector, carrying BOM, encoding, lossless
   status and first invalid offset. Avoid repeatedly decoding solely to classify
   text. Include mixed newlines and clean binary payloads with text extensions.

## AI usability and MCP

These are proposed local interfaces. Start with the [existing inspector](../../tools/Inspector/Program.cs)
and [reference index](../../Services/ReferenceIndex.cs), then expose the same
read-only application services to a CLI and an optional stdio MCP host.

1. **Discover and explain.** Provide `list_entries`, `describe_field` and
   `explain_winner`. Return stable source and member IDs, game, revision,
   effective and shadowed values, and whether a value is authored, inferred or
   absent. Use pagination. Check answers against grid and glossary fixtures.
2. **Trace and validate.** Expose `find_references` and `validate_documents`
   with structured severity, rule ID, file ID, span, revision and incomplete
   scan indicators. Ask “Which teams would this rename affect?” and compare
   the returned IDs to a synthetic profile with a shadowed class.
3. **Preview changes.** A `propose_edits` request includes document ID, expected
   revision, block occurrence, field, old token and proposed value. Return a
   patch preview, affected references, validation and byte impact. Keep approval
   in JediEdit. Recheck revisions before applying in memory and preserve normal
   save confirmations. Reject stale proposals and ambiguous repeated keys.
4. **Constrain integration.** Default to explicit profile scope, read-only tools
   and bounded responses. Treat game text as data, including apparent instructions
   in comments. Exclude host paths and binary payloads by default. Test a request
   outside the selected profile, canceled scans and an edit proposal after a
   profile switch. Keep the standalone editor usable without any AI service.

## Templates

The [schema](../../Services/TemplateService.cs#L219) already supports RequiredWhen,
OptionalWhen and uniqueness. Reuse these for genuine requirements. Add separate
advisory relations for ignored, inherited and ineffective combinations. Keep
unknown mod values, explicit zeroes, omitted defaults and original spelling.

### Connected fields

| Evidence | Proposal | Regression case |
| --- | --- | --- |
| [WeaponInfo](../../Templates/blocks/mbch/weaponinfo.json) hasAnimOverrides, animCharge, typeCharge | Explain when custom animation choices are inactive. Link the controlling switch. | Toggle it off and back on. Preserve every authored animation and distinguish absent type from zero. |
| [Vehicle weapon](../../Templates/formats/vwp.json) splashDamage and splashRadius | Show the effective pair and advise on a positive value paired with explicit zero. | Missing inherited radius must not trigger the same warning as explicit zero. |
| [Saber](../../Templates/sections/mbch/saber.json) saber2 and saber2color | Show which secondary blade a color affects. Account for variants and inherited equipment. | Removing the second hilt retains color tokens and restoring it reactivates the preview. |
| [Rank values](../../Templates/sections/mbch/rankvalues.json) rankHealth and rankArmor | Display the fallback to maximum health or armor for missing slots. | A base-value change refreshes inherited slots only. Keep empty comma positions intact. |

### Rules present in descriptions

| Candidate | Explicit representation and acceptance check |
| --- | --- |
| [ForceInfo](../../Templates/blocks/mbch/forceinfo.json) HandShaderRed/Green/Blue and HandShader2 equivalents | All six are floats described as 0–255. Start with advisory bounds. Test −1, 0, fractional values, 255 and 256. Preserve the implicit 255 default. |
| [Siege](../../Templates/formats/siege.json) rect and mappos | Declare four whitespace-separated numeric components with x, y, width and height labels. Test three and five values, irregular spaces, negatives and targeted edits. Confirm integer semantics before restricting fractions. |
| [Rank lists](../../Templates/sections/mbch/rankvalues.json) | Describe three comma-separated integer slots with per-field omission semantics. Test missing middle values, extra positions and nonnumeric text. |
| [NPC references](../../Templates/sections/mbch/limits.json) spawnerNPC and roundNPC | The descriptions mention truncation at 63. Confirm units and warn on overflow using B07's unit-aware rule. Test two names identical through the retained prefix. |
| [Blade colors](../../Templates/sections/mbch/saber.json) | Preserve the lexical distinction between a fixed index and a decimal hue in 0–1. Test 1, 1.0, 0.6 and 1.2 separately before introducing a dual-mode picker. |

### Enum and flag candidates

1. **WeaponInfo.typeCharge** currently accepts an integer. Use a numeric enum
   with 0 None, 1 Start and 2 Continue. Give omitted values an explicit inherited
   display. Keep unknown values editable and warn until game coverage is verified.
2. **[NPC.MBClass](../../Templates/formats/npc.json)** currently checks 0–14.
   Use an MB2-specific numeric class table with the no-class fallback. Verify
   indices independently of the textual MBCH class enum. Round-trip 0, 1, 14
   and an unknown integer.
3. **[Vehicle.MBFdisableshields](../../Templates/formats/veh.json)** describes a
   vehicle-mode bitfield. Offer named flags after confirming the bit assignments.
   Preserve unknown bits on edits and test zero, combined flags and a future bit.
4. **[MBSpecialWeapon](../../Templates/formats/vwp.json)** documents code 1
   for droideka shield discharge. Start with an open numeric lookup containing
   verified labels. One known code does not establish a complete enum.

The earlier audit's suggestions for isCustomBuild and primFireEnabled already
have boolean declarations. meleeMoves uses enumFlags, and spawnerNPC and
roundNPC carry reference metadata. HandShader is a string with RefKind, so
verify picker and resolver behavior before changing its type. Treat these
as regression coverage.

## Additional features outside the active plans

1. **Profile conflict bisector.** Given a known-good profile and a failing
   override, build temporary subsets of optional packages and ask the user to
   classify each preview. Preserve dependency groups and load order. Demonstrate
   isolation of one bad package among eight and handle a two-package interaction
   without claiming a single culprit. Leave installed files untouched.
2. **Portable issue fixture builder.** From a diagnostic, generate a minimal
   synthetic example with the relevant keys, quoting, encoding and expected
   rule ID. Offer a preview with redacted paths and no original assets. Verify
   the example reproduces the same issue before export.
3. **Pinned regression scenes.** Define a small named collection of models,
   materials and effects with expected dependency winners and allowed warnings.
   Rerun after a package change and highlight changed winners, missing references
   or new fallback rendering. Keep machine-specific paths local. This extends a
   single playback preset into a repeatable project check.
4. **Field impact notebook.** Let authors attach a rationale and before/after
   observations to a class balance change in a separate local file. Key notes
   by profile, source, entry and field. Show unresolved notes after a rename
   and verify that adding a note changes no game bytes.

## Recommended order

| Order | Deliverable | Completion evidence |
| --- | --- | --- |
| 1 | Add failing tests for B01–B04, then share preflight, source identity and lossless decoding. | Ordinary, close-time and mixed saves agree on rejected edits. Untouched members match original bytes on Windows and a case-sensitive host. |
| 2 | Resolve B05–B08 and exercise FIX-01 with a controlled worker. | External changes surface before publication. Severity and byte limits agree. Record the concurrency result even if the race cannot be reproduced. |
| 3 | Reduce read allocations, index offsets and bound grid measurements. | Repeat the stated workloads in Release with allocation counts and p95 UI measurements. |
| 4 | Extract validation and template resolution, then deliver diagnostic navigation and pilot template rules. | Same issue IDs and effective values across editor, tests and read-only inspector. |
| 5 | Expose read-only tools, then reviewable patches. Continue independent HUD and linked-map milestones. | Deterministic fixture answers, stale edit rejection and no change to normal save permissions. |

These priorities are recommendations. Existing task IDs, status and commitments
remain in the [active plans](../plans/README.md).
