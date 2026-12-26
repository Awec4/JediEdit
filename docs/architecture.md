# Architecture

JediEdit is a single-process Avalonia desktop application using MVVM with
ReactiveUI. This document describes the main layers, data flow, and the rules that
keep edits byte-stable.

## Layers

- **`Models/Fa/` — generic text grammar.**
  - `FaParser` tokenizes block/key-value text into `FaToken` instances.
  - Token types (`FaBlockToken`, `FaKeyValueToken`, `FaUnknownToken`, raw tokens)
    keep exact raw segments: leading whitespace, quoting, separators, and line
    endings.
  - `FaSerializer` writes tokens back verbatim. Untouched files are therefore
    byte-identical after a parse/serialize cycle.
  - `FaDocument` provides structural helpers (`FindBlock`, `FindBlocksByPrefix`,
    `SetValue`, `AddBlock`, `RemoveBlock`, rename/remove operations used by
    diagnostics).
  - `EncodingDetector` detects BOM and encoding (UTF-8, UTF-16, Windows-1252). Plain
    ASCII counts as Windows-1252, because the game shows one character per byte.
- **`Models/Game/` — profile and file model.**
  - `GameProfile` owns loaded `GameFile`s, the `AssetIndex`, and `MapLink`s.
  - `MapLink` tracks `.siege` `UseTeam` → `.mbtc`/`.team` → `.mbch`/`.scl`
    references and resolves the maps that use a selected entry.
  - `GameFile` holds original bytes, encoding/BOM, a lazily parsed `FaDocument`,
    and the dirty flag. `RevertToOriginal()` drops the document so the next access
    reparses the original bytes.
  - `AssetIndex` indexes model, skin, shader, sound, effect, saber, class, map, team,
    and other asset names from archives and loaded files for autocomplete.
  - `DuplicateResolver` and `Pk3Ordering` implement the game's load-priority rules.
  - `KnownFormats` lists editable text extensions, the structured `.dat` file names
    that opt into forms/raw editing (`items.dat`, `weapons.dat`), and `GameKind`.
- **`Services/` — stateless or file-backed logic.**
  - `TemplateService` loads `Templates/formats/*.json` and resolves fields, enums,
    and dynamic-field patterns.
  - `EnumDataService` loads `Templates/enums/*.json`. `ForGame` returns a cached view for
    the profile so background row builds and forms share the same choices without
    changing another profile's lookups.
  - `GridValueResolver` computes grid cell values and entry display names.
  - `MbchValidator` validates field values and the 16384-byte `.mbch` and JA
    `.siege`, 32768-byte MB2 `.siege`, 4096-byte `.scl`, and 2048-byte `.team` parser limits.
  - `FileDiagnosticsService` scans a document for structural and value issues and
    applies explicit fixes.
  - `PowerEstimate` computes the point-buy budget and heuristic score; `PowerProfile`
    holds the tunable component definitions and defaults.
  - `ResourceRegeneration` calculates a class's resource regeneration per movement state.
  - `DescriptionGenerator` builds `.mbch` descriptions.
  - `FileService` loads pk3 entries and loose files into a profile.
  - `SaveService` writes loose copies/overwrites atomically and builds new pk3s. It throws
    when an edited file has no entry in the source pk3 or has text its encoding cannot store.
  - `JsonStore` reads and writes `settings.json` and `profiles.json` atomically, and copies
    an unreadable file to `.bad` before anything replaces it.
  - `AppSettings` / `SettingsStore`, `ThemeManager`, and `Pk3Ordering` cover
    persistence and presentation.
- **`ViewModels/` — presentation state.**
  - `MainViewModel` owns profiles, rows, filters, selection, editor tabs, status
    messages, diagnostics, and save/close flows.
  - `EntryFormViewModel` builds and commits typed field editors, block lists,
    conditional visibility, validation summaries, and description regeneration.
  - Dialog view models drive profile and settings dialogs.
- **`Views/` — Avalonia XAML.** Views use compiled bindings and keep code-behind
  limited to view concerns (dialog wiring, focus/lost-focus hooks, window closing).

## Data flow

1. **Load.** `FileService` reads bytes from a pk3 entry or loose file and creates a
   `GameFile`. The open commands commit pending editor changes and confirm
   replacement of dirty sources before loading. Profiles identify sources by
   full path. `FileService` stages archive reads before installation, and
   `GameProfile` retains archive entry names to rebuild indexes on refresh
   without rereading unrelated files. Load several sources inside
   `GameProfile.InstallTogether`, which rebuilds the indexes once at the end.
2. **Build rows.** `GameProfile.BuildEntries()` resolves duplicates. For each row,
   `EntryRowViewModel` resolves template grid columns through `GridValueResolver`.
   After loading, the grid shows these rows at once. `MainViewModel.RowChecks.cs`
   then scans diagnostics for the row badges on worker threads:
   - Workers parse their own copy of each file, because the user can already edit.
     Results are applied on the UI thread, and only if `GameFile.Revision` has not
     changed. Otherwise the file is checked again.
   - Await `StopRowChecksAsync` before changing the profile's files or settings.
   - Rebuilds after an edit reuse the rows of unchanged files. Loading more sources
     rechecks shader and vehicle rows, whose issues depend on other files.
   - Tests can await `MainViewModel.RowChecks`.
3. **Select.** Selecting a row loads `GameFile.Document` (parsing on first access),
   fills the raw editor from `CurrentText`, builds the form, and refreshes
   diagnostics.
4. **Edit.**
   - Form fields compare against their initial value and document value; a commit
     only calls `FaDocument.SetValue` when the field was changed by the user and
     differs ordinally from the stored value.
   - Raw edits replace the `FaDocument` with a newly parsed one.
   - Form commits push the serialized text back to the raw editor; raw edits
     rebuild the form and refresh grid columns.
5. **Save.** `GameFile.ToBytes()` serializes the document with its original
   encoding and BOM. `SaveService` writes copies, overwrites loose files, or
   rebuilds a new pk3 with all edited files from the source archive.

## Planned preview architecture

Step 01 is implemented in `Services/Preview/AssetResolver.cs`. Resolve paths
relative to the game using either slash and case-insensitive matching. PK3
priority follows Pk3Ordering. A loose file in the mod folder beats a `base` pk3,
and any loose file beats a `dl_` pk3. Loaded loose files match
by the end of their path. Other files are searched below each loaded file's game
folder and directory, and below the profile game directory. Loose copies rank by
folder tier, then loaded files first, then load order, with the profile directory
last. A missing loose file falls through to the next copy. Class icons use the
same `LooseCopies` search. Skip links below these roots.
ReadBytes opens the winning source per request with a 64 MiB maximum and
an optional lower caller limit. It reads disk bytes only. Use GameFile for
unsaved editable text.

F1 exposes a shared `TextureLoader` through `GameProfile.Textures`. Call
`Load` on a worker. It tries an explicit supported extension first, then
TGA, JPG, JPEG and PNG. A missing or invalid image returns a diagnostic
and a checkerboard. Unsafe paths are rejected. Failures are never cached.

`GameImageDecoder` decodes TGA directly and uses SkiaSharp for PNG and JPEG.
Textures are limited to 64 MiB of input and 4096 pixels per axis. Output is
top-left, straight-alpha RGBA8. Colour and linear data share the original
samples. Use `TextureUsage` when creating GPU views to avoid sRGB conversion
for normal maps and masks. GPU handles stay with the viewport backend.

The profile cache serializes loads and evicts least recently used images
above 128 MiB of pixel data or 1024 entries. A hit requires the same resolved
source, file length and UTC modification time (of the archive for PK3s).
Updating profile settings clears it. Call `Textures.Clear()` after external
replacements that preserve both file size and timestamp.

Steps 02 and R1 add a non-modal `ViewportWindow` owned by the main window.
`PreviewViewport` handles input and requests frames on demand. Its child
`OpenGlPreviewSurface` owns the Avalonia callbacks, physical pixel sizing
and framebuffer selection. A different graphics API can supply its own surface.

`Rendering/PreviewSession.cs` owns the orbit camera and read-only mesh.
It sends each `IGraphicsBackend` a `PreviewFrame` with physical dimensions,
view-projection matrix, triangle vertices, background and material state.
`OpenGlBackend` projects the prototype on the CPU, converts clip depth to
OpenGL conventions and submits triangles. Close and failed initialization
dispose resources while the context is current. Context loss drops handles
without calling the destroyed device. Reopening preserves scene and camera.
The recording backend in `PreviewSessionTests` exercises this contract without a GPU.

`MaterialCompiler.Compile` snapshots the selected FA block into ordered
`MaterialPass` records containing texture inputs, blend factors, alpha and depth
tests, depth writes and colour generators. Visible faces apply to the material.
The window prepares all supported passes on a worker using the profile texture
cache. Refresh and close cancel older requests. Prepared images share a 128 MiB
budget per material. Images beyond it use a checkerboard and report their paths.
`PreparedMaterial.Solo` returns a one-pass preview without changing the original.

Animated frames are prepared on the same worker and count against the same
budget. A missing frame retains its index and uses the fallback image.
`PreparedPass.Sample` takes the frame timestamp and returns the selected
image, combined tint and ordered UV operations. Sampling performs no file
I/O. Each draw applies the operations to the original UVs and local positions.
This keeps seeks deterministic and prevents transforms leaking between passes.
The OpenGL texture cache retains uploaded frames while their pass is visible.

`PreviewGeometry` generates triangle lists with top-left UVs and synthetic
vertex RGBA for a plane, sphere or cube. `PreviewMaterial` carries the ordered
passes and CPU pixels. `OpenGlBackend` submits the mesh once per pass, sharing
the depth buffer and destination colour. It keeps destination alpha for blending
and restores opaque alpha for Avalonia presentation. It reuses uploads when the same
image changes addressing or shape. On GLES 2, non-power-of-two images use
clamped sampling with fractional UVs to approximate repeat.

`MaterialCompiler.Limitations.cs` reports skipped directives and omits surface
sprite passes while retaining source stage numbers. Deformation and scene
inputs never change the preview mesh. The stage's authored `Glow` flag and
the preview's temporary `GlowEnabled` setting remain separate.

For visible glow passes, `OpenGlBackend.Glow.cs` replays the same timestamp,
depth and alpha tests into a reduced-resolution emission mask. Non-emitting
layers still occlude the mask. Two Gaussian blur passes spread the light
before additive composition. The backend owns both textures, a depth
renderbuffer and the framebuffer. It reuses them until resize or disposal.
An incomplete glow framebuffer leaves the base preview visible with a warning.

F2 uses one `Services/Preview/PlaybackClock` per viewport. It measures
monotonic elapsed time through `TimeProvider`. The window timer only requests
updates while playback is running. Suspension preserves play intent and
excludes hidden time. Seeking pauses. The prototype samples a turntable
transform independently of the camera and passes both sample time and model
transform through `PreviewFrame`. Future animations, materials and effects
should sample that same timestamp.

R2 stores the game target in the preview session. Changing it requests a
frame and changes the material key while retaining the mesh and camera.
The window reports the backend name from the active device separately from
the target's shading support. The crystal scene has no game shader to verify.

The [renderer plan](model-viewer-plan.md#game-renderer-compatibility) separates
the game target (Classic, Rend2 or Vulkan) from the editor graphics backend.
The target controls material selection, including Rend2 `.mtr` definitions,
and pass compilation. Cache compiled passes by target, settings and source
revision. The backend owns its device resources and presentation surface.
Keep OpenGL-specific handles out of shared scene data. Native Vulkan
presentation is a separate feasibility milestone.

The [implementation plan](model-viewer-plan.md) introduces one viewport for
models, materials and effects. The following layout includes the resolver
and proposed additions.
See the [screen layouts](ui-design.md#planned-preview-workspace).

```text
Models/Preview/
  Models/       Meshes, tags, skeletons, poses and clips
  Materials/    Ordered shader stages, texture references and modifiers
  Effects/      Primitives, ranges, transitions and spawn events
Services/Preview/
  AssetResolver.cs       TextureLoader.cs       ModelCache.cs
  ModelLoader.cs         Md3Reader.cs           GlmReader.cs
  GlaReader.cs           SkinResolver.cs        AnimationPlayer.cs
  ShaderResolver.cs      ShaderDiagnostics.cs   MaterialCompiler.cs
  PlaybackClock.cs
  EffectResolver.cs      EffectSimulator.cs
Rendering/
  ModelPreviewScene.cs   PreviewSession.cs      OpenGlBackend.cs
  PreviewRenderer.cs     OrbitCamera.cs         TextureCache.cs
  ModelRenderer.cs       MaterialRenderer.cs    ParticleRenderer.cs
  Shaders/               GPU programs maintained by JediEdit
Templates/formats/
  shader.json            mtr.json               efx.json
ViewModels/
  ModelPreviewViewModel.cs  ShaderEditorViewModel.cs  EffectEditorViewModel.cs
Views/
  MainView.axaml (Model tab)  ShaderEditorView.axaml    EffectEditorView.axaml
  PreviewViewport.cs
```

### Document ownership

The shader template maps each named material to a grid row. Its General
section binds to the material and each stage tab binds to an anonymous child.
`EntryFormViewModel.Stages.cs` commits pending edits before changing the child
list, then rebuilds tabs and selects the affected stage. Moves swap only the
two stage tokens. Duplication reparses the selected token's raw text through
`FaParser` so the copy owns independent tokens. Form and raw edits refresh
all rows backed by the same file.

`GameProfile.Shaders` exposes the profile's `AssetIndex.Shaders` resolver.
It builds a lazy index from loaded shader documents. `DuplicateResolver`
first ranks file paths, including empty replacements. Only surviving
definitions compete by case-insensitive material name with normalized slashes.
Each result is a `GameEntry` with the owning file and exact named block index.
Loading a shader, replacing its document or reverting it invalidates the index.
Stage edits stay visible through `GameEntry.ResolveBlock()`.

`ShaderDiagnostics` uses `TextureLoader.Resolve` to probe image sources with
the same extension fallback as preview loading. The grid badge and diagnostics
pane share this scan. It never requests image bytes or allocates GPU resources.
Scans of many rows use `TextureLoader.CreateScanProbe`, which lists each loose
folder only once. Create a new probe for every scan so new files are noticed.

S1 uses `GameFile.ParseText` for initial loading and raw edits. For
`.shader` and `.mtr` it enables anonymous nested blocks in the shared
`FaParser`. Only root lines introduce named blocks in this mode. Thus
`cull disable` followed by a stage remains a separate property. Other
formats retain the default grammar for nested named and valued headers.
The `anonymousBlocks` and `PerOccurrence` template options bind the exact
block and directive tokens. Rebuild bindings after raw edits or structural
changes. Typed bracket lists are planned in E1.
Templates describe fields and valid repetitions so diagnostics can distinguish
legal repeated primitives from accidental duplicates. Only explicit editor
commands mutate tokens. Existing dirty tracking and SaveService remain in force.

### MD3 geometry

Pass the bytes returned by `AssetResolver.ReadBytes` to
`Services/Preview/Md3Reader.Read`. The reader validates little-endian IDP3
version 15 data, including section boundaries, surface-relative offsets,
frame counts, finite coordinates and every triangle index before allocating
mesh arrays. It observes cancellation between surfaces and poses.

`Models/Preview/Models/Md3Model.cs` keeps immutable data in game coordinates.
Surface indices, shader references and UVs are shared across poses. The same
frame index selects the surface vertices and the model's bounds, local origin,
radius and tags. Tag transforms place the local axes in matrix rows for
`System.Numerics`. Tag-only weapon files can have inverted empty bounds.
No viewer controls or GPU resources are involved in decoding.

The reader warns above the game maxima of 999 vertices and 1,999 triangles
per surface and separately above the nominal MD3 maxima of 4,096 and 8,192.
Inspection budgets allow 65,536 vertices and 131,072 triangles per surface
within the 64 MiB asset limit. The preview caps expansion at 524,288 triangles
across all surfaces to bound CPU and GPU buffer sizes.

### Vehicle diagnostics

Each profile caches vehicle tag directions and hit-surface information through
`VehicleDiagnostics`. Archive, loose asset and profile changes invalidate this
cache. Grid rows and the form resolve the same GLM through `AssetResolver`.
The form checks tag requirements again before commit. Analysis uses the first
three bolt vertices in file order as in `G2_ProcessSurfaceBolt`, then takes
the negative Y bolt axis used by `WP_CalcVehMuzzle`. For fighters, `FaParser`
reads animation.cfg alongside the referenced GLA. `GlaReader` decodes one
version 6 frame with 24-bit pool indices, compressed quaternions and parent
transforms. The analyzer skins bolt and wing vertices using GLM weights before
measuring directions and lateral bounds. Ghoul2 freezes reversed clips at
the low endpoint plus one. The preview shares the sequence selection, skinning,
bolt axes and hit-region mapping in `VehiclePose`.

### GLM geometry

`GlmReader` reads little-endian MDXM v6. It checks the LOD chain and
materializes LOD 0. The hierarchy and mesh offset tables are relative to
their own starts. A breadth-first walk validates parent and child links
and computes visibility. An off surface can have visible children.
Only the no-descendants flag suppresses a subtree. Bolt geometry stays
available to future attachment code.

`GlmModel` retains the authored animation name, shader names, surface
flags, local bone palettes and global bone indices. Each vertex has one
to four influences. The last weight uses the remainder of 1,023 units.
With a zero final weight, a total of 1,024 is normalized with a warning.
The reader also warns when a single LOD excludes exactly its offset table
from the byte count and all surface boundaries still agree.

### Model tab

The Model tab binds to `MainViewModel.ModelPreview`. On activation it gets
paths from `AssetIndex.GetModelPaths` and follows MD3 and GLM references from
the existing FA tokens. A cancellable worker resolves, decodes and prepares
the mesh. Only the current request can publish its result. `ModelPreviewScene`
centres visible geometry on referenced vertices, applies the Ghoul2 root
rotation to GLM positions and normals, converts Z-up to Y-up and
uses normals for diffuse lighting. `PreviewSession.SetModel` resets the
camera for new models and submits triangle ranges with prepared materials.

`SkinResolver` reads up to 1 MiB of skin text through the profile asset
resolver and the generic FA document. Surface keys match case-insensitively.
An MD3 split surface can also match its name without the numeric suffix.
GLM bolt and visibility defaults still apply. Skin overrides and `*off`
filtering happen before fitting the camera and building vertex ranges.

`ModelMaterialResolver` snapshots each distinct winning shader from
`ShaderResolver` on the UI thread. It tries the exact name, then the
extensionless name, and falls back to a direct image pass. A worker prepares
all passes with one 128 MiB texture budget for the model. A repeated material
shares prepared passes across ranges. Depth-writing surfaces draw first.
The OpenGL backend uses clockwise model winding and replays all ranges into
the glow mask so occluders and cutouts still apply. The viewport clock drives
material animation independently of pose selection. Damage colours bypass
material passes.

Vehicle pose changes preserve the camera. The scene skins visible vertices
and normals and prepares a second vertex buffer with fighter damage colors.
The overlay projects tag vertex 2 and muzzle directions with the same root
rotation, fit and orbit camera as the mesh. It does not intercept pointer input.

### Vehicle model editing

`VehicleModelEdit` keeps an isolated byte copy and an undo stack of the
original bytes at edited offsets. `GlmReader` supplies validated hierarchy
and vertex offsets for each LOD. Tag transforms use model-space coordinates
in the sampled pose. The inverse weighted bone matrix maps each edited vertex
back into the GLM. Orientations pivot on vertex 2. Damage assignments change
the fixed-width surface name shared by all LODs. The editor rejects duplicate
names and names that exceed 63 encoded bytes.

`SaveService` checks that the source archive still contains a single matching
model with its original bytes. It streams the archive into a temporary file
with the replacement model, then moves it without overwriting. Loose models
use the same export path with a single game-relative entry.

### Preview data flow

1. **Resolve.** AssetIndex tracks loose and PK3 sources. ShaderResolver indexes
   named definitions within each file. Resolve against the active profile and
   current unsaved documents, including skin overrides and nested effects.
   Record dependencies so a shader edit refreshes every affected preview.
2. **Prepare.** Capture immutable inputs before background work. Binary readers
   decode MD3, GLM and GLA. TextureLoader reuses GameImageDecoder. MaterialCompiler
   translates supported directives into ordered render passes using built-in
   programs. Retain unknown text and report unsupported operations.
3. **Sample.** PlaybackClock supplies time to animation, material evaluation and
   fixed-step effect simulation. Use seeded replay for seeking. Bound archive
   reads, decoded image sizes, live instances, recursion and work per tick.
4. **Render.** The selected surface manages context callbacks and its backend
   owns GPU resources. PreviewRenderer draws meshes and particles through the same
   material passes. Missing assets produce local diagnostics. Graphics failure
   leaves text and form editing available.
5. **Invalidate.** Key caches by profile, resolved source and revision. Cancel
   obsolete loads and discard late results. Stop updates while hidden and
   release GPU resources on context teardown. Never serialize preview state.

## Invariants

1. **Byte-exact round-trip.** Untouched files serialize to identical bytes,
   including encoding, BOM, whitespace, and unknown tokens. Loading, browsing,
   focus changes, and tab switches must never normalize anything.
2. **Clean forms do not write.** Field commits are no-ops unless the field is dirty
   and the new value differs from the document value. Flags and levels editors
   preserve authored order, casing, spacing, and omitted level suffixes until the
   user edits that field.
3. **Raw text and form stay synchronized** to prevent stale edits from overwriting
   newer ones.
4. **Side effects are never gated on `RaiseAndSetIfChanged` return values.** Run
   them unconditionally or compare old/new explicitly; the false direction would
   otherwise be skipped.
5. **One generic parser.** Per-format behavior belongs in templates and validation
   hooks, not separate parsers.
6. **Save policy.** Loose files default to "Save as copy"; overwrite needs explicit
   confirmation, also when the copy's target is the original file. pk3 files
   always save into a new pk3; writing into an existing pk3 is refused. All
   writes are atomic (temp file + move).
7. **Duplicate policy.** Files group by length, then cached hash and exact
   bytes regardless of name, using original bytes until edited and serialized
   bytes thereafter. Model files retain the virtual path under `models/`.
   Rows share a representative file for each exact match and references to
   their path and material override groups. Filters use these references
   without rereading files. An edit updates the old and new byte-length
   groups and any overrides affected by those changes.
   The Duplicates tab builds details only while selected. The comparison
   dialog runs `FileComparison` on demand on a worker thread. It trims matching
   prefixes and suffixes, uses longest common subsequences for small spans,
   and switches to forward matching to bound memory for large rewrites.
   `CompareOriginal` uses `RawBytes` (as loaded or last overwritten) as the baseline for the entire
   file, independently of duplicate resolution and pending-save status.
   `TemplateComparison` matches fields in private FA parses by scope, key
   and occurrence. Raw reverts splice the comparison's source strings using
   line offsets so display markers never enter the document. The view model
   rejects stale comparisons, refreshes affected rows and rebuilds the form.
   Block-entry templates rebuild rows to account for structural changes.
   Priority applies only within each lowercase normalized path and is
   mod folder > `base`, then pk3 > loose file, then last-sorted pk3 or later-loaded
   loose file. `dl_` pk3s rank last. `Pk3Ordering` holds these rules.

## Diagnostics and validation

- `MbchValidator.ValidateValue` checks quotes, numeric parse/range, enum tokens,
  `StoreEnumIndex` numeric indexes, flag tokens, level bounds, `bool`/numeric qboolean
  values, `vector3` components, `WarningLength` / `MaxLength` string limits, and
  field-specific `StandaloneValues` such as `FP_ALL`.
- `ClassSpecialBindings` warns when an `.mbch` class has an ability that only a
  class special can trigger but no slot binds it. Omitted slots use the defaults
  of the `MBClass`. The rules come from `SpecialBinding` and `DefaultSpecials`
  in the enum data (see `Templates/enums/README.md`).
- `FileDiagnosticsService.Scan` adds structural checks: duplicate keys, duplicate
  block instances, unknown keys with closest-match suggestions, unrecognized
  top-level text, blank keys, gaps in numbered blocks, and the `.mbch` byte limit.
  `FormatTemplate.LastValueWins` decides which duplicate key counts; use
  `FaDocument.FindEffective` for reads and writes. Each issue carries a fix kind; fixes
  are explicit user actions and go through `FaDocument` so untouched bytes stay
  stable.
- `LoadErrorCheck` finds values that make the game stop loading or crash: fields
  marked `Required` in the templates, blank class slots, incomplete custom skills,
  a trailing key without a value, a missing closing brace, illegal blade counts,
  and block-entry rules: required/conditional names, duplicate `Unique` names
  within one file, and fixed-allocation `MaxLength` overflow. Only these set
  `IsMajor`, which drives the **MAJOR** tag and **Major issues** filter, and
  `MainViewModel` refuses to save or overwrite any file that has one.
- Save warns when other errors remain.

## Templates and enum data

  - `Templates/formats/*.json` implement schema v1 (see
    `Templates/formats/README.md`). Templates are block-scoped by default
    (`Header.Block`), or `Header.TopLevel` for root-key files such as `.mbtc` and
    anonymous top-level block files such as `items.dat`/`weapons.dat`.
    Filename-scoped templates (`FileNames`) resolve through `TemplateService.FindForFile`
    so formats can share an extension. `block` fields bind one named block,
    `blockList` fields bind numbered
    families, and `classList` fields own a nested class/subclass list plus its
    icon `Preview` tab (using `ClassIconResolver` and `GameImageDecoder`).
- `TemplateComposer` resolves block and section fragments and expands numbered
  fields during format loading. It substitutes section parameters before
  expanding repeated fields. Each instance of the VEH turret section owns its
  field definitions. SAB blade visibility ranges expand into ordinary `OneOf`
  lists for the existing visibility evaluator. Section group declaration order
  determines the order of controls within each tab, while `SectionPart` placement
  preserves the global field order. The resulting `FormatTemplate` contains ordinary
  ordered field definitions and tab names. Consumers treat it as immutable.
  `EntryFormViewModel` reuses its lazy, case-insensitive scalar index for section
  binding. Block children remain scoped to their parent. Composition has no
  access to FA documents or game files.
- `EnumComposer` expands `Templates/enums/*.json` using ordered fragments in
  `Templates/enum-values/`, label rules and level documentation shortcuts
  (see `Templates/enums/README.md`). Its fragment cache lasts for one service
  load. `EnumDataService` applies list replacements and token restrictions
  after composition. Profiles reuse read-only value lists when no token has
  game restrictions or mode hints. The mixed-game union is built separately
  so it cannot change a profile's choices.
- The JSON files under `Templates/` are maintained directly and checked against game code.

## UI patterns and pitfalls

- Modal dialogs during window close: cancel the close event first, await the
  dialog, then re-close with a force flag (`Views/MainWindow.axaml.cs`).
- DataTemplates for view-model content live in `UserControl.DataTemplates`.
- DataGrid sorting is tracked manually because Avalonia does not expose per-column
  sort direction on the event args. Header clicks and the Sort menu share
  `EntryGrid.SortBy`.
- Field view models expose `AccessibleName` and `AccessibleHelp`, which every editor
  template binds. The file list keeps focus on the grid, so `RowAnnouncer` in
  `EntryGrid.axaml` is a live region that tells screen readers the selected row.
  `StatusAnnouncer` in `MainView.axaml` does the same for `ShowTransientStatus` messages.
- `Views/Shortcuts.cs` defines every app-wide key. `MainWindow`, button tooltips and
  the F1 list read it. Add new keys there and to `docs/accessibility.md`; a test
  compares the two. Save commands commit pending edits themselves, because a
  shortcut does not move focus.
- Register `CodePagesEncodingProvider` before using Windows-1252 encodings.

## Testing

The test suite covers the parser, golden round-trips over the corpus, form/edit
dirty tracking, diagnostics, save flows, templates, enum data, and settings.
See `docs/testing.md`.
