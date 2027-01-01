# siege field reference

Repeated scalar keys use the **first** value. Numbered fields appear in template order. Block lists show their first index below.

Key | Aliases | Type | Games | Limits | Default | Enum | Conditions | Repetition | Description
---|---|---|---|---|---|---|---|---|---
missionname | — | string | ja, mb2, swgl | — | — | — | — | — | Mission title shown in the siege interface.
mapgraphic | — | shaderRef | ja, mb2, swgl | — | — | — | — | — | Map preview graphic or shader.
radartopleft | — | string | mb2 | — | — | — | — | — | Top-left radar edge in map coordinates (x, y).
radarbottomright | — | string | mb2 | — | — | — | — | — | Bottom-right radar edge in map coordinates (x, y).
roundbegin_target | — | fileRef | ja, mb2, swgl | — | — | — | — | — | Target fired when a round begins.
preround_state | — | bool | ja, mb2, swgl | — | — | — | — | — | On: players joining before the round starts spawn in game. Off or missing: they start as spectators.
countin_time | — | int | ja, mb2, swgl | Min 0 | — | — | — | — | Countdown time before a round starts, in seconds. Found in MB2 map files, but neither OpenJK nor MB2 reads it.
MBModesAllowed | — | string | mb2 | — | — | — | — | — | Deprecated: MB2 no longer reads this key, so it has no effect. It listed up to four space-separated mode numbers the map could be played on, and the server switched to the first one if its own mode was not listed.
Teams | — | block | ja, mb2, swgl | — | — | — | — | — | team1 and team2 name the two top-level team blocks.
Teams.team1 | — | string | ja, mb2, swgl | — | — | — | — | — | Name of the first team block; also used as the team identifier.
Teams.team2 | — | string | ja, mb2, swgl | — | — | — | — | — | Name of the second team block; also used as the team identifier.
AutoMap | — | block | mb2 | — | — | — | — | — | Radar graphic layers. The game reads AutoMap0, AutoMap1, ... in order.
AutoMap.AutoMapLayers | — | blockList | mb2 | — | — | — | — | AutoMap from 0 (continuous) | Numbered AutoMap layers (AutoMap0..N).
AutoMap.AutoMapLayers.radargraphic | — | shaderRef | mb2 | — | — | — | — | — | Automap radar image or shader.
AutoMap.AutoMapLayers.radargraphicfull | — | shaderRef | mb2 | — | — | — | — | — | Full-size automap radar image or shader.
AutoMap.AutoMapLayers.height | — | float | mb2 | — | — | — | — | — | Height of this automap layer.
HelpIcons | — | block | mb2 | — | — | — | — | — | Objective marker targets. The game reads HelpIcon0, HelpIcon1, ... in order.
HelpIcons.Icons | — | blockList | mb2 | — | — | — | — | HelpIcon from 0 (sparse) | Numbered help icon entries (HelpIcon0 to HelpIcon63).
HelpIcons.Icons.origin | — | vector3 | mb2 | — | — | — | — | — | World-space marker origin (x y z).
HelpIcons.Icons.radius | — | float | mb2 | Min 0 | — | — | — | — | Trigger radius around the marker.
HelpIcons.Icons.start0 | — | string | mb2 | — | — | — | — | — | Target that makes the marker appear when it fires. Without any start target the marker shows from the start.
HelpIcons.Icons.start1 | — | string | mb2 | — | — | — | — | — | Target that makes the marker appear when it fires. Without any start target the marker shows from the start.
HelpIcons.Icons.start2 | — | string | mb2 | — | — | — | — | — | Target that makes the marker appear when it fires. Without any start target the marker shows from the start.
HelpIcons.Icons.start3 | — | string | mb2 | — | — | — | — | — | Target that makes the marker appear when it fires. Without any start target the marker shows from the start.
HelpIcons.Icons.end0 | — | fileRef | mb2 | — | — | — | — | All occurrences | Target(s) fired when the objective completes, pipe-separated when repeated.
HelpIcons.Icons.end1 | — | fileRef | mb2 | — | — | — | — | All occurrences | Second target fired when the objective completes, pipe-separated when repeated.
HelpIcons.Icons.end2 | — | fileRef | mb2 | — | — | — | — | — | Another target that removes the marker when it fires.
HelpIcons.Icons.end3 | — | fileRef | mb2 | — | — | — | — | — | Another target that removes the marker when it fires.
HelpIcons.Icons.redicon | — | enum | mb2 | — | — | [siege_help_icons](../../Templates/enums/siege_help_icons.json) | — | — | Icon shown to the red team.
HelpIcons.Icons.redcustomicon | — | shaderRef | mb2 | — | — | — | — | — | Icon shader used when redicon is HLP_CUSTOM.
HelpIcons.Icons.blueicon | — | enum | mb2 | — | — | [siege_help_icons](../../Templates/enums/siege_help_icons.json) | — | — | Icon shown to the blue team.
HelpIcons.Icons.bluecustomicon | — | shaderRef | mb2 | — | — | — | — | — | Icon shader used when blueicon is HLP_CUSTOM.
HelpIcons.Icons.specicon | — | enum | mb2 | — | — | [siege_help_icons](../../Templates/enums/siege_help_icons.json) | — | — | Icon shown to spectators.
HelpIcons.Icons.speccustomicon | — | shaderRef | mb2 | — | — | — | — | — | Icon shader used when specicon is HLP_CUSTOM.
HelpIcons.Icons.sideobjective | — | bool | mb2 | — | — | — | — | — | Whether this marker represents a side objective (0/1).
HelpIcons.Icons.needvisible | — | bool | mb2 | — | — | — | — | — | Whether the marker only shows while its target is visible (0/1).
HelpIcons.Icons.dynamic | — | bool | mb2 | — | — | — | — | — | The marker follows entities that use its number instead of a fixed origin (0/1). Do not set origin as well.
HelpIcons.Icons.parent | — | int | mb2 | Min -1 | — | — | — | — | Number of the HelpIcon this marker belongs to.
HelpIcons.Icons.childradius | — | float | mb2 | Min 0 | — | — | — | — | Within this distance the parent marker is replaced by its child markers.
HelpIcons.Icons.icontint | — | int | mb2 | Min 0 | — | — | — | — | Color index from the game's color table. 0 leaves the icon untinted.
LevelshotDesc | — | block | mb2 | — | — | — | — | — | Loading-screen map descriptions. The game reads desc1, desc2, ... in order.
LevelshotDesc.Descriptions | — | blockList | mb2 | — | — | — | — | desc from 1 (continuous) | Numbered levelshot description blocks (desc1..N).
LevelshotDesc.Descriptions.text | — | multilineString | mb2 | — | — | — | — | — | Loading-screen description text.
LevelshotDesc.Descriptions.rect | — | string | mb2 | NumberListCount 4, NumberListSeparator | — | — | — | — | Text rectangle in screen coordinates: four space-separated numbers (x y width height).
LevelshotDesc.Descriptions.scale | — | float | mb2 | Min 0 | — | — | — | — | Text scale.
TeamBlocks | — | blockList | ja, mb2, swgl | — | — | — | — | Names from Teams | One block per team named by the Teams block's team1/team2 values.
TeamBlocks.RequiredObjectives | — | int | ja, mb2, swgl | Min 0 | — | — | — | — | Number of objectives the team must complete to win the round.
TeamBlocks.Timed | — | int | ja, mb2, swgl | Min 0 | — | — | — | — | Round time limit in seconds; 0 disables the timer.
TeamBlocks.UseTeam | — | fileRef | ja, mb2, swgl | — | — | — | — | — | Team theme file (.team or .mbtc) that provides this team's classes.
TeamBlocks.TeamIcon | — | shaderRef | ja, mb2, swgl | — | — | — | — | — | Team icon shader.
TeamBlocks.TeamColorOn | — | string | ja, mb2, swgl | — | — | — | — | — | Active team color (r g b a). Present in the stock JA files, but only MB2 reads it.
TeamBlocks.TeamColorOff | — | string | ja, mb2, swgl | — | — | — | — | — | Inactive team color (r g b a). Present in the stock JA files, but neither OpenJK nor MB2 reads it.
TeamBlocks.attackers | — | bool | ja, mb2, swgl | — | — | — | — | — | Whether this team attacks in the round (0/1).
TeamBlocks.briefing | — | string | ja, mb2, swgl | — | — | — | — | — | Team briefing text shown before the round.
TeamBlocks.wonround | — | string | ja, mb2, swgl | — | — | — | — | — | Text announced when the team wins the round.
TeamBlocks.lostround | — | string | ja, mb2, swgl | — | — | — | — | — | Text announced when the team loses the round.
TeamBlocks.roundover_sound_wewon | — | soundRef | ja, mb2, swgl | — | — | — | — | — | Sound played when the team wins the round.
TeamBlocks.roundover_sound_welost | — | soundRef | ja, mb2, swgl | — | — | — | — | — | Sound played when the team loses the round.
TeamBlocks.roundover_target | — | fileRef | ja, mb2, swgl | — | — | — | — | — | Target fired when the round ends.
TeamBlocks.Objectives | — | blockList | ja, mb2, swgl | — | — | — | — | Objective from 1 (fixed) | Numbered objectives (Objective1..N) shown for this team.
TeamBlocks.Objectives.goalname | — | string | ja, mb2, swgl | — | — | — | — | — | Objective title shown in the objective list.
TeamBlocks.Objectives.final | — | int | ja, mb2, swgl | Min -1, Max 1 | — | — | — | — | Final-objective state: -1 unusable, 0 standard, 1 final.
TeamBlocks.Objectives.message_team1 | — | string | ja, mb2, swgl | — | — | — | — | — | Message announced to team 1 when this objective changes.
TeamBlocks.Objectives.message_team2 | — | string | ja, mb2, swgl | — | — | — | — | — | Message announced to team 2 when this objective changes.
TeamBlocks.Objectives.target | — | fileRef | ja, mb2, swgl | — | — | — | — | — | Targetname of a map entity or target relay fired when this objective is completed. Leave empty or omit for no target.
TeamBlocks.Objectives.sound_team1 | — | soundRef | ja, mb2, swgl | — | — | — | — | — | Sound played for team 1.
TeamBlocks.Objectives.sound_team2 | — | soundRef | ja, mb2, swgl | — | — | — | — | — | Sound played for team 2.
TeamBlocks.Objectives.objdesc | — | multilineString | ja, mb2, swgl | — | — | — | — | — | Detailed objective description shown in the briefing.
TeamBlocks.Objectives.objgfx | — | shaderRef | ja, mb2, swgl | — | — | — | — | — | Objective briefing graphic.
TeamBlocks.Objectives.mapicon | — | shaderRef | ja, mb2, swgl | — | — | — | — | — | Icon shown on the map before the objective is active.
TeamBlocks.Objectives.litmapicon | — | shaderRef | ja, mb2, swgl | — | — | — | — | — | Icon shown on the map while the objective is active.
TeamBlocks.Objectives.donemapicon | — | shaderRef | ja, mb2, swgl | — | — | — | — | — | Icon shown on the map after the objective is complete.
TeamBlocks.Objectives.mappos | — | string | ja, mb2, swgl | NumberListCount 4, NumberListSeparator | — | — | — | — | Objective icon position and size on the map: four space-separated numbers (x y width height).
