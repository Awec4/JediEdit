# Planned preview architecture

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

`PreviewWindow` is non-modal and owned by the main window.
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

F2 uses one `Services/Preview/PlaybackClock` per independent timeline. It measures
monotonic elapsed time through `TimeProvider`. The window timer only requests
updates while playback is running. Suspension preserves play intent and
excludes hidden time. Seeking pauses. The prototype samples a turntable
transform independently of the camera and passes both sample time and model
transform through `PreviewFrame`. The Preview tab drives its material and pose
clocks from one timer. Either can run while the other is paused.

R2 stores the game target in the preview session. Changing it requests a
frame and changes the material key while retaining the mesh and camera.
The window reports the backend name from the active device separately from
the target's shading support. The crystal scene has no game shader to verify.

The [renderer plan](plans/renderer-compatibility.md#game-renderer-compatibility) separates
the game target (Classic, Rend2 or Vulkan) from the editor graphics backend.
The target controls material selection, including Rend2 `.mtr` definitions,
and pass compilation. Cache compiled passes by target, settings and source
revision. The backend owns its device resources and presentation surface.
Keep OpenGL-specific handles out of shared scene data. Native Vulkan
presentation is a separate feasibility milestone.

The [implementation record](archive/model-viewer-plan.md) describes one viewport for
models, materials and effects. The following layout includes the resolver
and the additions described there.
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
  shader.json (.shader and .mtr)                efx.json
ViewModels/
  ModelPreviewViewModel.cs  ShaderEditorViewModel.cs  EffectEditorViewModel.cs
Views/
  MainView.axaml (Preview tab)  ShaderEditorView.axaml    EffectEditorView.axaml
  PreviewViewport.cs
```

## Document ownership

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

R3 keeps a second set of winners for Rend2. `.shader` and `.mtr` paths are
ranked separately. A winning `.mtr` with any content then takes the place of
the winning `.shader` at the same path, including its position in the load
order. `Resolve(name, target)` picks the set. `Names`, grid ranks of `.shader`
rows and references follow the default renderer. Ranks of `.mtr` rows describe
the files Rend2 reads. `ShaderResolver.Renderers.cs` compares both sets by
material name. The result is stored on each `GameEntry` on the UI thread,
because it reads two documents, and row checks on workers only read it. Editing
one file refreshes rows for the same names in its counterpart.

R4 lights Rend2 stages. `MaterialCompiler.Lighting.cs` selects them in the order
in which the renderer swaps, folds and converts stages, because that decides
whether it searches for maps by name. `StageLighting` holds the authored inputs.
`Prepare` loads them as linear data within the shared texture budget and searches
for the others. A folded `$lightmap` stage has no pass of its own.

`TangentSpace` finds shared corners once per mesh and updates the tangents for each
pose. `PreviewSession` only computes them for materials with a normal map.
`PreviewFrame` also carries the eye and light. `OpenGlBackend.Lighting.cs` has its
own program and vertex buffer. If that program does not compile, the backend shows
the same passes unlit with a warning. The light split matches the model vertex
colours, so a rough surface without maps looks alike in Classic and Rend2.

`MaterialPreview` captures the selected definition and the one each target
uses. `ModelPreviewViewModel` keeps the loaded scene without its materials, so
changing the target prepares materials again without reading the mesh.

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
changes. For `.efx`, `GameFile.ParseText` enables bracket lists. A lone `[`
below a key opens an `FaListToken` that holds its items, comments and blank
lines. Change an item with `FaListItemToken.SetValue`, which adds quotes only
when needed. `key [ a ]` on one line is a plain value, as in the game.
The `repeatedBlocks` option binds ordered effect primitives, and
`FaDocument.AddListEntry` and `RemoveListEntry` change single list lines.
Templates describe fields and valid repetitions so diagnostics can distinguish
legal repeated primitives from accidental duplicates. Only explicit editor
commands mutate tokens. Existing dirty tracking and SaveService remain in force.

## MD3 geometry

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

`Md3Timeline` converts clock ticks into a pair of frame indices and a blend
fraction. At 1× each raw interval lasts 100 ms. A looping raw timeline has one extra
interval to interpolate back to frame zero. `Md3Animation` uses one fit
across all visible indexed poses, or tag origins for a tag-only file. It
linearly interpolates positions and normals, normalizes the result for
lighting, and uses spherical quaternion interpolation for tag orientations.
The viewport reuses its triangle buffer and updates the session pose without
replacing material batches or resetting the camera. The overlay uses the
same sample for attachment labels and forward axes.

The reader warns above the game maxima of 999 vertices and 1,999 triangles
per surface and separately above the nominal MD3 maxima of 4,096 and 8,192.
Inspection budgets allow 65,536 vertices and 131,072 triangles per surface
within the 64 MiB asset limit. The preview caps expansion at 524,288 triangles
across all surfaces to bound CPU and GPU buffer sizes.

## Vehicle diagnostics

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

## GLM geometry

`GlmReader` reads little-endian MDXM v6. It checks the LOD chain and
materializes LOD 0. The hierarchy and mesh offset tables are relative to
their own starts. A breadth-first walk validates parent and child links
and computes visibility. An off surface can have visible children.
Only the no-descendants flag suppresses a subtree. Bolt geometry stays
available for hand attachments and vehicle markers.

`GlmModel` retains the authored animation name, shader names, surface
flags, local bone palettes and global bone indices. Each vertex has one
to four influences. The last weight uses the remainder of 1,023 units.
With a zero final weight, a total of 1,024 is normalized with a warning.
The reader also warns when a single LOD excludes exactly its offset table
from the byte count and all surface boundaries still agree.

## GLA skeletons and samples

`AssetResolver.ResolveGla` resolves the GLM animation path using normal loose
and PK3 precedence. Each profile caches the immutable `GlaAnimation` by
resolved source and checks file length and modification time on reuse.
Profile settings and asset changes clear the cache. Each mesh must match
the skeleton's bone count, including on a cache hit.

`GlaReader` reads MDXA v6 names, flags, parent indices and both bind matrices.
It checks reciprocal child links and reachability from bone zero. A separate
parent-first traversal preserves GLM indices when parents occur later in the
file. `Sample(frame)` decodes only the requested frame's 24-bit indices into
local rotations and translations. Playback state belongs to the caller.

For interactive playback the loader validates all compressed samples once
per cached animation before enabling the timer. It retains only the compressed
data. `SkeletalPose` composes the local matrices in parent-first order using
row vectors. GLA samples already include the bind correction. To interpolate,
the evaluator transforms the bind origin by each local sample, blends those
positions and subtracts the origin rotated by the interpolated quaternion.
This keeps a stationary joint fixed throughout a turn.

`GlmAnimation.Player` uses the same frame pairs and fractions as MD3.
Each viewport owns its sample, matrix and vertex buffers. It skins positions
and normals once per visible vertex, normalizes the blended normal and expands
indices in material order. The camera fit comes from the first pose and stays
fixed as the skeleton moves.

For non-vehicle GLMs, `AnimationClip` resolves `animation.cfg` beside the
referenced GLA through the profile's asset resolver. The scene carries the
valid clips. `Md3Timeline` translates clip-relative positions into absolute
GLA samples in playback order, reversing both indices for negative rates.
Loop values of −1 and 0 mean play once and repeat the entire clip respectively.
A positive value counts trailing frames to repeat. The clock wraps elapsed
time into that tail and the final interval blends into its first pose.

## Preview tab

`SelectionPreviewViewModel` picks what the tab shows for the selected row. Effects and materials become a
`PreviewContent`, a snapshot of the committed document, which is replaced after each edit. It is only made while the
tab or a `PreviewWindow` displays it. `PreviewPane` hands it to `EffectPlayer` or `MaterialPlayer`. Both
compare `PreviewSource` to tell a new version of the same row from another row. A new version keeps
the settings and the old picture until its materials are loaded. `PlaybackBar` pauses while it is hidden.
Other rows, and **Browse models**, activate the model viewer.

`MaterialPlayer` can also load the first pose of a profile model independently
of its shader passes. A single clockwise mesh batch uses the authored UVs.
The geometry request is cancelled on model or profile changes. A shader edit
refreshes the active model's batches and test effects from the current profile.
The window keeps a pinned effect's definition and reloads its materials on
shader edits and row rebuilds. Profile changes clear the pin.

`ModelPreviewScene.EffectPlacement` converts a sampled tag or bolt into
the model's display coordinates. Held weapons compose their first-pose muzzle
with the animated hand transform. Blade contacts use the same numbered
bindings as the blade mesh. `CombinedFrame` appends the test effects to the
posed model in one depth buffer. The inverse attachment transform keeps
sprites camera-facing. Batch start times account for the difference between
the one-shot effect clock and looping model materials.

The model viewer binds to `MainViewModel.ModelPreview`. On activation it gets
paths from `AssetIndex.GetModelPaths` and follows MD3 and GLM references from
the existing FA tokens. `ModelPreviewViewModel.Fields` reads the selected block
or MBCH ClassInfo and overlays dirty form values. Pending raw text takes
precedence and is parsed separately. Changing an appearance selects a model
and skin together without committing either editor. Pipe-separated skin parts
share a surface map, with the first mapping for each surface taking priority.
A cancellable worker resolves, decodes and prepares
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

Model capture uses the same physical viewport size and `PreviewSession` frame.
While the GL context is current, the backend draws into a temporary RGBA
framebuffer with its own depth buffer. Black and white draws of the same
sample recover coverage without repurposing destination alpha in shaders.
The least transmitted channel sets opacity so additive glow survives over
black. A single PNG cannot reproduce additive blending over every backdrop.
Readback flips rows and converts to straight alpha. Optional marker drawing
runs at the window scale before saving or copying the same PNG pixels.
The screenshot helper uses a standalone EGL context and an exact GLA sample.

For equipment, the scene appends rigid surfaces before material preparation
so both models share the texture and triangle budgets. The character alone
sets the camera fit. MD3 uses the interpolated tag transform. GLM skins the
three bolt vertices with the same matrices as the body. Vertex 2 is the
origin, X points toward vertex 0 and Y follows the edge from 0 to 1 after
removing its X component. Z completes the right-handed basis. Equipment
positions and normals use that basis before the parent root rotation.
An unusable attachment leaves the original scene and adds a warning.

For a selected SAB, the view model snapshots blade settings separately from
the model path so a size or colour edit can reload the same hilt. BladeRig
matches MD3 `tag_bladeN` (+X) or GLM `*bladeN` (−Y), accepting an unnumbered
blade or flash attachment for slot one. The camera fit includes blade extents
across MD3 frames or at the initial GLM pose. Animation rewrites the capped
cylinders between the body and equipment vertices using the current tag or
skinned bolt. A shared glowing vertex-colour batch uses the built-in white
texture and needs no game shader or effect files.

Vehicle pose changes preserve the camera. The scene skins visible vertices
and normals and prepares a second vertex buffer with fighter damage colors.
The overlay projects tag vertex 2 and muzzle directions with the same root
rotation, fit and orbit camera as the mesh. It does not intercept pointer input.

## Vehicle model editing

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

The asset browser hands `VehicleModelEdit` the bytes of one member, read by its index, or the bytes already staged
for it. The result returns as a `ModelReplacement` on the same row and is written by the mixed asset save.

## Preview data flow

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
   `EffectReader` captures an effect's timing and `EffectSimulator` lists the live copies.
   See [Effect timing](#effect-timing).
4. **Render.** The selected surface manages context callbacks and its backend
   owns GPU resources. PreviewRenderer draws meshes and particles through the same
   material passes. Missing assets produce local diagnostics. Graphics failure
   leaves text and form editing available.
5. **Invalidate.** Key caches by profile, resolved source and revision. Cancel
   obsolete loads and discard late results. Stop updates while hidden and
   release GPU resources on context teardown. Never serialize preview state.

## Effect timing

`EffectReader` turns an `.efx` document into an immutable `EffectDefinition`. As in the game,
later lines win, a value that is not a number changes nothing and only the first 24 primitives
count. `EffectSimulator` runs it in steps of 10 ms. `Seek` takes the position of a
`PlaybackClock`. Going forward runs the missing steps. The simulator saves the live copies,
pending queue and counters at seconds 1 through 29. A backward seek restores the last
checkpoint at or before the target and replays the remaining steps. Before the first
second it starts from zero. Each simulator owns its checkpoints, so changing the effect,
seed, repeat mode or ground starts with an empty cache.

- Random values are hashes of the seed, the play, the primitive and the copy. Editing one
  primitive leaves the others alone while the limits are not reached. `EffectParticle.Seed` is for a
  copy's other random values, such as velocity.
- A copy spawns in the first step at or after its delay. `Late` is the time in between. It is
  still alive in the step at its exact end.
- `evenDistribution` spaces copies from 0, not from the shortest delay, as the game does.
- Sounds, camera shakes and runners only raise `SpawnedBy`. They have no life. The same goes for decals without a ground.
- The file only has the repeat delay. Whether an effect repeats is up to the game code, so it
  is an option. The game repeats in the first frame after the delay, the preview in
  the first step at or after it.

At most 1,800 copies are alive, as in the game, and 4,096 wait for their delay. One step
starts at most 4,096 copies. `Dropped` counts the rest. The game replaces an old copy when it is full,
the preview drops the new one. Playback ends after 30 seconds at most.

### Nested effects

`EffectLoader.Load` reads an effect together with every effect it can start, at most 64. It uses the files the game would
use, with unsaved edits, so it runs on the UI thread. `EffectDefinition.Nested` is a flat list and effects refer to each other by
name. `AllPrimitives` holds the primitives of the effect and then those of the nested ones. A copy's `Primitive` is an index into it.
Its `Root` is the primitive of the played effect that it comes from, so hiding that one hides everything it started.

- `playfx` starts when the runner spawns, `emitfx` each time an emitter has moved by its `density`, `deathfx` at the end
  of a life and `impactfx` on a surface. Each copy picks one effect from its list when it spawns and keeps it, as in the game. Death effects point in a random direction.
- Nested copies count toward the same limits. A chain ends after 8 nested effects and `Stopped` counts the rest. The game has no such limit.
- `Problems` lists missing effects and cycles. The preview shows them with its other warnings.

### Ground

`EffectGround` is an optional floor. Without it nothing collides and there are no decals.

- Particles, oriented particles, tails and emitters need both `usePhysics` and `expensivePhysics` to collide, as in the game. `bounce`, `min`, `max`
  and `impactfx` turn the first one on. Only the lower corner of the box matters, because the floor is flat and below.
- `EffectPath` is the motion since the last bounce. The time of an impact is solved exactly, so each crossing gives one impact
  whatever the step. A bounce keeps `bounce` of the speed, and each one halves that value. A slow copy stops.
- `impactKills` removes the copy without its death effect.
- A line, bolt or cylinder with `org2fromTrace` ends at the floor when it points there.
- A decal is cast along its direction, if the floor is within 20 units and not too steep. It stays until there are 100 newer ones.

## Effect preview

`EffectPlayer` plays an `EffectPreview`, which is a copy of the primitives. Its switches, seed,
floor and playback never reach the document. For each frame:

1. `EffectSimulator` finds the live copies.
2. `EffectMotion.Sample` finds position, size, colour, opacity and rotation of a copy, in game units.
   This is a function of the copy and the time. Nothing is added up from frame to frame.
3. `EffectScene.Build` makes triangles for the camera and groups them by material.

Hiding a primitive only skips its triangles, so the others keep their random values. `EffectMaterials`
prepares each material once per renderer. `PreviewMaterial.Library` keeps their textures on the graphics
card while no copy uses them.

- The effect points up. `EffectView.Find` looks at sampled copies from the first camera position and picks the point and distance
  that fill about 80 % of a square window. A few stray copies can be outside. The scene is moved and scaled by it, so `OrbitCamera` starts at the
  same place for every effect. `FitWidth` keeps the sides in view in narrow windows.
- Particles face the camera. Oriented particles face their own direction.
  Their `origin2` is ignored, because the game only uses it on effects attached to a model. Lines and tails are flat strips
  that turn around their length. A tail points against the motion.
- `rgbGen entity` and `alphaGen entity` use the colour of the copy. Without `useAlpha`, opacity darkens
  the colour, as in the game. With `setShaderTime`, the material's time starts with the copy.
- Electricity is a jagged line of flat strips. The seed fixes its shape. Small jags change over time, as in the game.
  It draws nothing below 20 units. `useModel` tapers it and `useBBox` makes it grow, which is how the game reads these flags.
- A cylinder is an open tube with `size2` at its origin and `size` at its far end.
- `EffectModel` holds the first pose of an `.md3` once. All copies are built from it, with one draw call for each material.
- A frame has at most 1,572,864 vertices. `IsIncomplete` says when this or a limit on copies left something out,
  and the player shows it.
- Lights only reach the floor. As in the game, their picture shrinks and darkens with the distance
  from the surface, but its shape is approximate.
- A flash covers the view. It fades with the distance from the camera and when the effect is out of view.
  With `localizedFlash` it is a picture at the effect that keeps its brightness. The game shrinks it from 100
  to 900 units and shows it in full size beyond.

Differences from the game:

- Movement is exact. The game adds it up per frame, so its result depends a little on the frame rate.
- The `random` flag picks a new value every 10 ms instead of every frame.
- Copies are ordered by material and age, not by distance. Depth-writing materials come first.
- The only surface is the flat floor. A traced line that misses it is 256 units long.
- Emitters do not animate their model, and Rend2 ignores its normal maps. A model that lies still slows its turning as if at 60 frames per second.
- Decals do not fade out when there are too many.
- Wind, paper physics and effects attached to a model are missing. Sounds and camera shakes are only listed.
