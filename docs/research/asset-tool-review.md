# Jedi Academy asset tool review

Decision record for the [asset authoring plan](../plans/asset-authoring.md#additional-authoring-work).
Scope is public repository source, build definitions and notices. Links in
the four primary reviews pin the inspected revisions. No binaries were run
and no dependencies have been added.

**Start with an optional JK Studio `bhed` adapter for ICARUS and a G2C
adapter for Ghoul2 builds.** None of the four requested applications is a
drop-in library for Avalonia. For native animation work, first evaluate
the explicitly GPL-2.0-or-later Python modules below.

## How to interpret reuse

[JediEdit is GPL-3.0-or-later](../../README.md#license). A C# translation of
protected implementation code still needs permission. Public GitHub access
[alone does not grant reuse rights](https://choosealicense.com/no-permission/).
Where no grant was found, request one from the relevant rights holders or
implement the behavior independently from format documentation and original
tests. A dependency's license does not license its host.

[GPLv2-only and GPLv3 cannot govern the same combined program](https://www.gnu.org/doc/Press-use/fsfs3-hardcover.pdf#page=216).
A v2-or-later grant allows choosing v3. Check individual files, included
data and upstream derivations before porting. Record revision and provenance
in [third-party notices](../../THIRD-PARTY-NOTICES.md), retain notices, identify
changes and dates, and provide license text and corresponding source when
distributing under [GPLv3](../../LICENSE). A v3-only component also restricts
the combined distribution to v3. Preserve JediEdit's later-version option
by preferring compatible or-later grants.

An external option below means a separately obtained, independently usable
program exchanging ordinary files. Verify the user's installation permits
the intended use. This is neither permission to redistribute it nor a claim
that any process boundary suffices. Keep game data, SDK resources and
third-party converters out of the distribution unless separately cleared.

## Requested projects

### [SWGL Character Creator](https://github.com/BE-Arbiter/SWGL-Character-Creator/tree/69c8d32388344c27125fad4ca966f42284965dbd)

- The [project](https://github.com/BE-Arbiter/SWGL-Character-Creator/blob/69c8d32388344c27125fad4ca966f42284965dbd/SWGLCharacterCreator.csproj)
  builds a .NET 9 executable using MonoGame DesktopGL and ImGui.NET.
  Referencing the executable would couple two UI and rendering stacks.
- [Definition rules](https://github.com/BE-Arbiter/SWGL-Character-Creator/blob/69c8d32388344c27125fad4ca966f42284965dbd/DefRules.cs)
  and the game catalog are good candidates for a headless C# library if
  licensed. Reuse JediEdit's own document, asset lookup, preview and save
  services for `_def.cfg`, including equipment and saber validation.
- **No project license found.** No bundling, linking or source port on
  present evidence. Seek a grant for the data layer or build the form from
  SWGL behavior. Exchange files manually with an authorized installation.

### [BE-Arbiter BehavEd-Remake](https://github.com/BE-Arbiter/BehavEd-Remake/tree/e7dc0d2d313c803614947c073100546685ee8df7)

- This fork preserves an earlier version of the project now called JK Studio.
  Its [C++20 build](https://github.com/BE-Arbiter/BehavEd-Remake/blob/e7dc0d2d313c803614947c073100546685ee8df7/CMakeLists.txt)
  separates a native core, GUI and `bhed` CLI. Useful workflows include script
  validation, IBI compilation, actor simulation and a camera timeline.
- The [README](https://github.com/BE-Arbiter/BehavEd-Remake/blob/e7dc0d2d313c803614947c073100546685ee8df7/README.md)
  explicitly says no license was chosen and identifies proprietary SDK and
  editor resources. **Do not port, link or bundle this snapshot.** Do not
  assume the parent's later license covers fork-specific changes. Target
  the maintained project's CLI below.

### [DennisHerrm JK Studio](https://github.com/DennisHerrm/JK-Studio/tree/e893e9d429fabdc5ccae3888fd74cb6488edc685)

- The [README](https://github.com/DennisHerrm/JK-Studio/blob/e893e9d429fabdc5ccae3888fd74cb6488edc685/README.md)
  documents the rename after rc605, Windows C++ editor, ICARUS simulation,
  BSP preview and Radiant-derived map editor.
- A separate [Menu Editor](https://github.com/DennisHerrm/JK-Studio/blob/e893e9d429fabdc5ccae3888fd74cb6488edc685/gui/app_menue.cpp)
  workspace, not listed among the README's main parts, authors the game's
  `.menu` files. It pairs a 640 × 480 canvas with a code editor, previews
  HUDs and [checks engine limits](https://github.com/DennisHerrm/JK-Studio/blob/e893e9d429fabdc5ccae3888fd74cb6488edc685/include/bhed/menue/pruefung.h)
  for Jedi Academy, Jedi Outcast and Movie Duels. No MBII or SWGL support
  was found. Use it as a behavior reference for the
  [menu editing plan](../plans/menu-hud-editor.md), subject to the license limits below.
- The project specifies GPL version 2 without an overall later-version grant.
  [Third-party terms](https://github.com/DennisHerrm/JK-Studio/blob/e893e9d429fabdc5ccae3888fd74cb6488edc685/THIRD-PARTY.md)
  and excluded game data need separate treatment. **Treat the combined core
  as GPLv2-only.** Avoid linking, embedding and translating it into JediEdit.
- Use [bhed](https://github.com/DennisHerrm/JK-Studio/blob/e893e9d429fabdc5ccae3888fd74cb6488edc685/tools/bhed_cli.cpp)
  if available separately. Probe for `check`, `compile` and `decompile`.
  Treat recovered source as a new document since comments and original
  spelling may be lost. Verify required command definitions and supported
  platform per installation. Do not assume the GUI download includes the CLI.

### [SWGL Animation Extractor](https://github.com/BE-Arbiter/SWGL-Animation-Extractor/tree/d7eb58450be0f3b8bbd74a4c7c8c98b6ead96602)

- Another [.NET 9 MonoGame/ImGui executable](https://github.com/BE-Arbiter/SWGL-Animation-Extractor/blob/d7eb58450be0f3b8bbd74a4c7c8c98b6ead96602/SWGLAnimationExtractor.csproj).
  The comparison, animation table, XSI interchange and
  [GLA builder](https://github.com/BE-Arbiter/SWGL-Animation-Extractor/blob/d7eb58450be0f3b8bbd74a4c7c8c98b6ead96602/Export/GlaBuilder.cs)
  are more relevant than its skeleton viewer. A licensed extraction could
  expose clip operations behind a headless API and reuse JediEdit playback.
- **No project license found.** No bundling, linking or port. Request a
  compatible grant or implement clip selection and comparison independently
  and delegate builds to G2C. Validate frame counts, skeletons and loop ranges
  on reimport.

## Other repositories

Screened both owners' public lists, including forks. These are the strongest
matches for JediEdit. Release mirrors are downloads of the same tools.

### [BE-Arbiter](https://github.com/BE-Arbiter?tab=repositories)

- [MAUI_JKA_Studio](https://github.com/BE-Arbiter/MAUI_JKA_Studio) is a
  Python/web character, equipment, effect and package editor. Its
  [notices](https://github.com/BE-Arbiter/MAUI_JKA_Studio/blob/fe951725f5b39abdb9ffdbdfa9a52a7679d6d2cf/THIRD_PARTY.txt)
  identify both its own code and `studio/jka` as GPL-2.0-or-later. **Port
  candidate** for isolated Ghoul2 math under v3 after checking provenance,
  particularly any engine-derived portions. Avoid shipping its runtime.
- [Blender Jedi Academy Tools](https://github.com/BE-Arbiter/Blender-Jedi-Academy-Tools)
  handles GLM/GLA, MD3 and ROFF. The [GLA module](https://github.com/BE-Arbiter/Blender-Jedi-Academy-Tools/blob/2316d7615ebadf6e09c6479433f74b3a555698f0/JAG2GLA.py)
  carries GPL-2.0-or-later. Evaluate individual functions for a C# port.
  Keep Blender-dependent operations and [XSI](https://github.com/BE-Arbiter/Blender-JA-XSI-Tools),
  [Mixamo](https://github.com/BE-Arbiter/Blender-JA-Mixamo-Importer) and
  [SWTOR](https://github.com/BE-Arbiter/Blender-JA-SWTOR-Tools) add-ons
  external pending separate file reviews.
- [Kotor2JaMap](https://github.com/BE-Arbiter/Kotor2JaMap) converts maps
  and [SWTOR Character Maker](https://github.com/BE-Arbiter/SWTOR-Character-maker)
  exports GLM. No general reuse grant identified. Consider imported outputs
  only where asset rights permit. [npc-handler](https://github.com/BE-Arbiter/npc-handler)
  was empty.
- [OpenJK-SWGL](https://github.com/BE-Arbiter/OpenJK-SWGL) and
  [OpenJK](https://github.com/BE-Arbiter/OpenJK) are target behavior references.
  [SWGL Launcher](https://github.com/BE-Arbiter/SWGL-Launcher) is relevant
  to playtesting. [GtkRadiant](https://github.com/BE-Arbiter/GtkRadiant)
  and [NetRadiant Custom](https://github.com/BE-Arbiter/netradiant-custom)
  overlap the existing external map workflow. No source reuse proposed.

### [DennisHerrm](https://github.com/DennisHerrm?tab=repositories)

- [G2C toolkit](https://github.com/DennisHerrm/G2C-toolkit) documents a
  standalone CLI for XSI to GLM/GLA builds and animation extraction. Its
  README specifies GPLv2. Keep it external and detect installed versions.
- [JKA Export for 3ds Max](https://github.com/DennisHerrm/JKA-Export-3dsMax)
  exports meshes, skeletons, clips and companion configs. GPLv3 with an
  [Autodesk SDK exception](https://github.com/DennisHerrm/JKA-Export-3dsMax/blob/73853306730916deb6410382677eaa9be11492e2/LICENSE-EXCEPTION.md).
  Isolated exporter logic may be portable under v3 after checking headers
  and dependencies. Prefer file interchange given the host SDK and v3-only
  distribution implications. The exception does not license the SDK itself.
- [EffectsEd Remake](https://github.com/DennisHerrm/EffectsEd-Remake)
  includes [efxtool](https://github.com/DennisHerrm/EffectsEd-Remake/blob/32aa1848b9ba4326fb1e0d295e1f637c7d302057/tools/efxtool.cpp)
  for checking and inspecting effects. No project-wide grant found. Consider
  external diagnostics only. The EffectsEd and BehavEd release repositories
  supply no separate authorization to port either editor.
- [Movie Duels SP](https://github.com/DennisHerrm/MovieDuels-SJE-SP-Rend2),
  [MP](https://github.com/DennisHerrm/MovieDuels-SJE-MP-Rend2-master),
  [combined sources](https://github.com/DennisHerrm/MovieDuels-SJE-SP-MP-master)
  and [launcher variants](https://github.com/DennisHerrm/MovieDuels-Launcher)
  are useful for compatibility tests and launch profiles.

## First integration test

Configure a user-selected executable per profile. Run an explicit build in
a temporary working directory with argument lists, cancellation and captured
diagnostics. Test with a fake CLI first. A failed check must leave the source
and staged changes intact. On success verify the output path, format and
size before offering the new member for review. Keep editing available when
the tool is missing. Verify a real tool separately before advertising support.
