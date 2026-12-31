# From photos to a playable Jedi Academy character

Use this guide to hand a character between an image agent, a 3D artist or
agent, and a game tester. Each stage should leave files and a check another
person can repeat. The dwarf example reached the reference sheet. The later
stages describe how to build and verify a player.

## Start a run

Keep source images, generated art, editable scenes, export staging and test
captures in separate folders. Keep local game assets out of git. Record the
following in a run note and update it after each stage.

```yaml
character: mountain_ranger
target_build: unknown
integration: unknown  # standalone player, local replacement or FA class
reference_player: unknown
variants: [helmet_cape, hair_cape, helmet_only, hair_only]
inputs:
  - file: reference.png
    source: original drawing
    allowed_use: adapt for testing
    visible_details: helmet and cape
assumptions: [back seam under cape]
tool_versions: [unknown]
checks: []
last_verified_stage: none
next_action: collect references
```

Resolve the game build, intended selection method and a working comparison
player before rigging. A local replacement can change how an existing slot
looks. A selectable Full Authentic (FA) class also needs the matching class
and team setup. Record each target separately if supporting multiple modes.

Run `dotnet JediEdit.dll --player-notes standalone.yaml class.yaml` for a
read-only version 1 JSON report. Each file represents one build and integration
mode. Use JSON or the simple YAML subset above with one scalar per field,
plain scalar lists and flat records. Only `inputs` and `checks` use records.
A list item such as `- note: boots are optional` under `assumptions` stays
one string. Use string values for fields, including build numbers.
In YAML, quote values such as `"team #1"` to keep the hash
and the text after it. Duplicate keys are rejected. Save in UTF-8 or BOM-marked
UTF-16. Each file can contain up to 1 MiB, 64 items per list and 4096 checks.
A command can check up to 32 files and produce up to 4 MiB of JSON.
Replace the empty checks list with entries like this one.

```yaml
checks:
  - build: example_build
    integration: standalone
    variant: helmet_cape
    pose: spawn
    expected: helmet and cape visible
    observed: helmet and cape visible
    evidence: spawn.png
    status: passed
```

Use `spawn`, `respawn`, `movement`, `weapon use`, `damage`, `death`,
`distance` and `team changes` for every variant. Use `passed`, `failed` or
`skipped`. Omit the status field to infer a pass from equal expected and
observed values with evidence. An empty, non-string or unrecognized status
requires review. The last matching check for the build, mode, variant
and pose applies. An omitted check mode inherits the run's mode.
Unknown builds and modes stay incomplete. The validator checks recorded
fields, not the contents of evidence files. Exit codes are 0 for complete
passing runs, 1 for incomplete or failed checks and 2 for invalid input.

## 1. Turn photos into a design brief

1. Inventory the originals. Mark each useful crop by view, visible part,
   lens distortion, lighting and occlusion. Prefer a distant level shot for
   proportions and close-ups for trim. Keep different costumes separate.
2. Record what the photos establish and what needs interpretation. In the
   dwarf example both photos showed a helmet. The ponytail and the back
   seam under the cape were design choices. Keep them editable.
3. List features that must stay fixed, switches that change independently,
   and the intended rendering style. Use only source material cleared for
   its intended use. Track redistribution rights separately for the package.
4. Generate a small full-body comparison first. Change one design variable
   per revision where practical. Save the chosen image, prompt and changes.
   Use that image as the visual source for later passes.

## 2. Make a turnaround that can be checked

Adapt this prompt to the chosen design and attach the approved image.

> Show the same character in orthographic front, left-facing profile and
> rear views. Use one scale, a shared floor line, a level camera and a
> neutral background. Straight T-pose, arms horizontal, palms down, feet
> parallel. In profile the near arm points at the camera. Leave clear space
> around fingers, head and soles. Keep the face, proportions, belt, boots
> and materials fixed. Use angular silhouettes and painted diffuse textures
> in the style of early Jedi Academy player models. Repeat the triplet in
> four rows, in order, with helmet and muted blue-gray cape, hair and cape,
> helmet alone, then hair alone. Reveal the fitted armor under the cape.

Use the combined sheet to review combinations. For modeling, save the
highest-resolution individual views available. If detail is lost, generate
one row at a time against the same approved base. Request a supplementary
arm-hidden profile if the glove hides the shoulder or chest.

**Check alignment before tracing.** Mark soles, knees, belt, shoulders,
eyes and wrists. Align soles and scale uniformly using sole-to-eye height
so the helmet does not shrink the body. Compare landmark heights across
views and overlay the rows to find changes to fixed parts. For example,
flag a belt shift over 2% of sole-to-eye height for review. This is a
suggested art tolerance. Record discrepancies and choose which view governs
each dimension. Never stretch individual limbs to force a match.

## 3. Prove the export path before detailing

Use a compatible 3D tool and record its exact version. One option is the
[Blender Jedi Academy Tools GLM importer and exporter](https://github.com/mrwonko/Blender-Jedi-Academy-Tools/blob/master/JAG2Operators.py).
Check compatibility with the installed Blender version on a disposable scene.

1. Inspect a working player from the target build. Record its GLM mesh,
   referenced GLA skeleton and animations, surface hierarchy, attachment
   tags (bolts), skin mappings, units, axes and bind pose.
2. Bind a simple original test mesh to that rig. Export a scratch GLM
   referencing the existing GLA. Reopen it in a fresh scene or independent
   viewer. Check scale, handedness, texture orientation and an elbow bend.
3. Resolve any mismatch here. If export is unavailable, hand off the scene,
   rig reference and failed check. A GLB alone does not establish GLM support.

## 4. Build the body once

Place the aligned views on orthographic reference planes. Block out the
uncaped body first. Fit the target rig in its actual bind pose. For a short
character, test shoulder, grip, hip and foot positions early. A short-looking
mesh does not establish a different gameplay height or collision volume.

| Part | Construction and check |
| --- | --- |
| Body and armor | Complete the hidden back and shoulders. Compare uncaped front, side and rear silhouettes. |
| Hair and helmet | Separate the hair that intersects the helmet. Retain visible side hair. Check both profiles. |
| Cape | Use a separate surface with a finished inner edge. Test shoulder bends and leg clearance. |
| Beard and coat | Add enough loops for bending. Check head turns, crouches and long strides. |
| Hands and gear | Preserve required bolt names, orientation and hierarchy. Check a held weapon in motion. |

Unwrap the actual mesh. Paint from a UV layout with padding around islands.
Use a checker pass to find distorted mail and inspect boot edges for background
colors. Keep lighting subtle enough for game shading. Bake or paint missing
areas explicitly. A turnaround contains shadows and occlusions that make it
unsuitable as a direct texture atlas.

Normalize weights, check unweighted vertices and verify exporter limits.
Test one detail level first. Preserve surface names and attachments across
additional levels. Use skin-controlled surfaces where the target supports
them. Otherwise export the required combinations from the same master scene.

## 5. Stage and inspect the player

Start with a unique game-relative path such as
`models/players/mountain_ranger/model.glm`. Map actual exported surfaces
in `model_default.skin` and the named variants. Match any required team
skins, icons, shaders and sounds to the working target. For a replacement,
inventory the exact paths and skin names requested by that slot before
overriding anything. For FA, check the [class](reference/mbch.md) and
[team](reference/mbtc.md) references in a separate test setup.

Build a fresh PK3 from a clean staging directory with `models/` at archive
root. Include only required distributable files. List external dependencies
such as the game's GLA. Reopen the archive, compare its entries to the
manifest and verify the winning paths in an isolated profile. Keep original
archives unchanged.

For a profile containing the test package, adapt this
[JediEdit capture command](../tools/README.md#textured-glm-screenshots).

```powershell
./tools/screenshot.ps1 -Profile "Test profile" -Model models/players/mountain_ranger/model.glm `
    -Skin models/players/mountain_ranger/model_default.skin -Frame 0 -Yaw 0 -Pitch 0 `
    -Width 800 -Height 1000 -Output obj/agent/screenshots/ranger-default-f0.png
```

Frame 0 is a smoke test. Resolve actual clip ranges from the target animation
configuration. Record the skin, frame and camera per capture. Check the
[player model plan](plans/player-model-workflow.md) for proposed automation
before assuming any import, export or batch operation exists in JediEdit.

## 6. Verify playability and hand off

Run the following checks for each combination in the intended game build.
Use a clean local test environment and verify that removing the new package
restores the baseline. Capture the result and any console errors.

| Test | Look for |
| --- | --- |
| Select, spawn and respawn | Correct slot, skin, portrait and visible equipment. No fallback player or missing texture. |
| Idle, turn, run, strafe, jump, crouch and roll | Foot contact, beard penetration, coat and cape clipping, collapsing shoulders. |
| Equip and use supported weapons | Grip and muzzle alignment, two-handed poses and visible attachments. |
| Damage, knockdown, death and distance changes | Detached parts, exposed holes, disappearing surfaces and detail-level changes. |
| Change variant or team and reload | Correct hair, helmet, cape and team appearance after switching. |

For each failure, save the smallest reproducing pose, fix the source scene
or mapping, rebuild and retest that case plus the other affected variants.
Deliver the editable source, reference sheet, export settings, package,
manifest, test log and known issues. Report the highest verified stage
separately for each target. Reserve **playable** for a build that passes
in-game checks. If only previewed, name the untested build and next check.
