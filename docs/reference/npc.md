# npc field reference

Repeated scalar keys use the **last** value. Numbered fields appear in template order. Block lists show their first index below.

Key | Aliases | Type | Games | Limits | Default | Enum | Conditions | Repetition | Description
---|---|---|---|---|---|---|---|---|---
playerModel | — | modelRef | ja, swgl, mb2 | — | — | — | — | — | Player model used for this NPC (vehicle-class NPCs name their vehicles.dat entry).
customSkin | — | skinRef | ja, swgl, mb2 | — | — | — | — | — | Skin folder or pipe-separated head/torso/lower skin preset.
customRGBA | — | string | ja, swgl, mb2 | — | — | — | — | — | Custom skin color preset or RGB tint.
FullName | — | string | ja, swgl, mb2 | — | — | — | — | — | Long display name shown in-game (recognized by OpenJK and Movie Battles II).
headmodel | — | modelRef | ja, swgl, mb2 | — | — | — | — | — | Optional separate head model.
torsomodel | — | modelRef | ja, swgl, mb2 | — | — | — | — | — | Optional separate torso model.
legsmodel | — | modelRef | ja, swgl, mb2 | — | — | — | — | — | Optional separate legs model.
class | — | enum | ja, swgl, mb2 | — | — | [npc_classes](../../Templates/enums/npc_classes.json) | — | — | NPC class identifier (CLASS_*).
attribute | — | enumFlags | swgl | — | — | [swgl_attributes](../../Templates/enums/swgl_attributes.json) | — | All occurrences | SWGL singleplayer. Some attributes only apply outside missions.
rank | — | enum | ja, swgl, mb2 | — | — | [npc_ranks](../../Templates/enums/npc_ranks.json) | — | — | NPC rank.
sex | — | enum | ja, swgl | — | — | [npc_sexes](../../Templates/enums/npc_sexes.json) | — | — | Singleplayer only. Multiplayer skips this line.
MBClass | — | int | mb2 | Min 0, Max 14 | — | — | — | — | Movie Battles II class availability value (1-14 valid; other values become NOCLASS).
helpiconindex | — | int | mb2 | Min 0, Max 63 | — | — | — | — | Movie Battles II siege help icon index (0-63).
playerTeam | — | enum | ja, swgl, mb2 | — | — | [npc_teams](../../Templates/enums/npc_teams.json) | — | — | Team the NPC fights for.
enemyTeam | — | enum | ja, swgl, mb2 | — | — | [npc_teams](../../Templates/enums/npc_teams.json) | — | — | Team the NPC treats as hostile.
weapon | — | enumFlags | ja, swgl, mb2 | — | — | [weapons](../../Templates/enums/weapons.json), [weapons_openjk](../../Templates/enums/weapons_openjk.json) | — | All occurrences | Weapons carried by the NPC; authored as repeated weapon lines. SWGL also takes the weapon class of any loaded weapon, such as weapon_z6.
altFire | — | bool | ja, swgl, mb2 | — | — | — | — | — | Enable alternate fire for the NPC's weapon.
saber | — | fileRef | ja, swgl, mb2 | — | — | — | — | — | Primary lightsaber hilt model or .sab entry.
saber2 | — | fileRef | ja, swgl, mb2 | — | — | — | — | — | Secondary lightsaber hilt for dual sabers.
saberColor | — | enum | ja, swgl, mb2 | — | — | [npc_saber_colors](../../Templates/enums/npc_saber_colors.json) | — | — | Primary blade color.
saber2Color | — | enum | ja, swgl, mb2 | — | — | [npc_saber_colors](../../Templates/enums/npc_saber_colors.json) | — | — | Secondary blade color.
saber2Color2 | — | enum | ja, swgl, mb2 | — | — | [npc_saber_colors](../../Templates/enums/npc_saber_colors.json) | — | — | Second saber blade color slot 2.
saber2Color3 | — | enum | ja, swgl, mb2 | — | — | [npc_saber_colors](../../Templates/enums/npc_saber_colors.json) | — | — | Second saber blade color slot 3.
saber2Color4 | — | enum | ja, swgl, mb2 | — | — | [npc_saber_colors](../../Templates/enums/npc_saber_colors.json) | — | — | Second saber blade color slot 4.
saber2Color5 | — | enum | ja, swgl, mb2 | — | — | [npc_saber_colors](../../Templates/enums/npc_saber_colors.json) | — | — | Second saber blade color slot 5.
saber2Color6 | — | enum | ja, swgl, mb2 | — | — | [npc_saber_colors](../../Templates/enums/npc_saber_colors.json) | — | — | Second saber blade color slot 6.
saber2Color7 | — | enum | ja, swgl, mb2 | — | — | [npc_saber_colors](../../Templates/enums/npc_saber_colors.json) | — | — | Second saber blade color slot 7.
saber2Color8 | — | enum | ja, swgl, mb2 | — | — | [npc_saber_colors](../../Templates/enums/npc_saber_colors.json) | — | — | Second saber blade color slot 8.
saberColor2 | — | enum | ja, swgl, mb2 | — | — | [npc_saber_colors](../../Templates/enums/npc_saber_colors.json) | — | — | Additional saber color slot.
saberColor3 | — | enum | ja, swgl, mb2 | — | — | [npc_saber_colors](../../Templates/enums/npc_saber_colors.json) | — | — | Additional saber color slot.
saberColor4 | — | enum | ja, swgl, mb2 | — | — | [npc_saber_colors](../../Templates/enums/npc_saber_colors.json) | — | — | Additional saber color slot.
saberColor5 | — | enum | ja, swgl, mb2 | — | — | [npc_saber_colors](../../Templates/enums/npc_saber_colors.json) | — | — | Additional saber color slot.
saberColor6 | — | enum | ja, swgl, mb2 | — | — | [npc_saber_colors](../../Templates/enums/npc_saber_colors.json) | — | — | Additional saber color slot.
saberColor7 | — | enum | ja, swgl, mb2 | — | — | [npc_saber_colors](../../Templates/enums/npc_saber_colors.json) | — | — | Additional saber color slot.
saberColor8 | — | enum | ja, swgl, mb2 | — | — | [npc_saber_colors](../../Templates/enums/npc_saber_colors.json) | — | — | Additional saber color slot.
saberStyle | — | enumFlags | ja, swgl, mb2 | — | — | [npc_saber_styles](../../Templates/enums/npc_saber_styles.json) | — | All occurrences | Allowed saber styles; authored as repeated saberStyle lines.
saberLength | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber Length in game units.
saberLength2 | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber Length for slot 2 in game units.
saberLength3 | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber Length for slot 3 in game units.
saberLength4 | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber Length for slot 4 in game units.
saberLength5 | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber Length for slot 5 in game units.
saberLength6 | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber Length for slot 6 in game units.
saberLength7 | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber Length for slot 7 in game units.
saberLength8 | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber Length for slot 8 in game units.
saberRadius | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber Radius in game units.
saberRadius2 | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber Radius for slot 2.
saberRadius3 | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber Radius for slot 3.
saberRadius4 | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber Radius for slot 4.
saberRadius5 | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber Radius for slot 5.
saberRadius6 | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber Radius for slot 6.
saberRadius7 | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber Radius for slot 7.
saberRadius8 | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber Radius for slot 8.
saber2Length | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber 2 Length in game units.
saber2Length2 | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber 2 Length for slot 2 in game units.
saber2Length3 | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber 2 Length for slot 3 in game units.
saber2Length4 | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber 2 Length for slot 4 in game units.
saber2Length5 | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber 2 Length for slot 5 in game units.
saber2Length6 | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber 2 Length for slot 6 in game units.
saber2Length7 | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber 2 Length for slot 7 in game units.
saber2Length8 | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber 2 Length for slot 8 in game units.
saber2Radius | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber 2 Radius in game units.
saber2Radius2 | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber 2 Radius for slot 2.
saber2Radius3 | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber 2 Radius for slot 3.
saber2Radius4 | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber 2 Radius for slot 4.
saber2Radius5 | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber 2 Radius for slot 5.
saber2Radius6 | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber 2 Radius for slot 6.
saber2Radius7 | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber 2 Radius for slot 7.
saber2Radius8 | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Saber 2 Radius for slot 8.
health | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Maximum health.
armor | — | int | mb2 | Min 0 | — | — | — | — | Armor points.
FP_BATTLEMED | — | int | mb2 | Min 0, Max 5 | — | — | — | — | —
FP_BLAST | — | int | swgl | Min 0, Max 5 | — | — | — | — | SWGL singleplayer only.
FP_BLIND | — | int | mb2 | Min 0, Max 5 | — | — | — | — | —
FP_DARKRAGE | — | int | mb2 | Min 0, Max 5 | — | — | — | — | —
FP_DEADLYSIGHT | — | int | mb2 | Min 0, Max 5 | — | — | — | — | —
FP_DESTRUCTION | — | int | swgl, mb2 | Min 0, Max 5 | — | — | — | — | SWGL singleplayer and MB2.
FP_DOMINATION | — | int | mb2 | Min 0, Max 5 | — | — | — | — | —
FP_FEAR | — | int | swgl | Min 0, Max 5 | — | — | — | — | SWGL singleplayer only.
FP_GRASP | — | int | swgl | Min 0, Max 5 | — | — | — | — | SWGL singleplayer only.
FP_LIGHTNING_STRIKE | — | int | swgl | Min 0, Max 5 | — | — | — | — | SWGL singleplayer only.
FP_PROJECTION | — | int | mb2 | Min 0, Max 5 | — | — | — | — | —
FP_STASIS | — | int | swgl, mb2 | Min 0, Max 5 | — | — | — | — | SWGL singleplayer and MB2.
FP_SUMMON | — | int | mb2 | Min 0, Max 5 | — | — | — | — | —
FP_TEAM_FORCE | — | int | ja, swgl, mb2 | Min 0, Max 5 | — | — | — | — | OpenJK and SWGL multiplayer, and MB2.
FP_TEAM_HEAL | — | int | ja, swgl, mb2 | Min 0, Max 5 | — | — | — | — | OpenJK and SWGL multiplayer, and MB2.
forcePowerMax | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Maximum force pool.
forceRegenRate | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Force regeneration rate; the game parses this with atoi (fractional values are truncated).
forceRegenAmount | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Force regenerated per tick.
RESOURCE_FORCE | — | int | mb2 | Min 0 | — | — | — | — | MBII force resource amount.
RESOURCE_BATTERY | — | int | mb2 | Min 0, Max 1 | — | — | — | — | Set to 1 to use Battery as this NPC's Movie Battles II resource.
RESOURCE_DEKASHIELD | — | int | mb2 | Min 0, Max 1 | — | — | — | — | Set to 1 to use Deka Shield as this NPC's Movie Battles II resource.
RESOURCE_ENERGY | — | int | mb2 | Min 0, Max 1 | — | — | — | — | Set to 1 to use Energy as this NPC's Movie Battles II resource.
RESOURCE_FUEL | — | int | mb2 | Min 0, Max 1 | — | — | — | — | Set to 1 to use Fuel as this NPC's Movie Battles II resource.
RESOURCE_RAGE | — | int | mb2 | Min 0, Max 1 | — | — | — | — | Set to 1 to use Rage as this NPC's Movie Battles II resource.
RESOURCE_STAMINA | — | int | mb2 | Min 0, Max 1 | — | — | — | — | Set to 1 to use Stamina as this NPC's Movie Battles II resource.
RESOURCE_SUPPLY | — | int | mb2 | Min 0, Max 1 | — | — | — | — | Set to 1 to use Supply as this NPC's Movie Battles II resource.
lightningColor | — | enum | swgl | — | — | [swgl_lightning_colors](../../Templates/enums/swgl_lightning_colors.json) | — | — | SWGL singleplayer lightning color.
FP_HEAL | — | int | ja, swgl, mb2 | Min 0, Max 5 | — | — | — | — | —
FP_LEVITATION | — | int | ja, swgl, mb2 | Min 0, Max 5 | — | — | — | — | —
FP_SPEED | — | int | ja, swgl, mb2 | Min 0, Max 5 | — | — | — | — | —
FP_PUSH | — | int | ja, swgl, mb2 | Min 0, Max 5 | — | — | — | — | —
FP_PULL | — | int | ja, swgl, mb2 | Min 0, Max 5 | — | — | — | — | —
FP_TELEPATHY | — | int | ja, swgl, mb2 | Min 0, Max 5 | — | — | — | — | —
FP_GRIP | — | int | ja, swgl, mb2 | Min 0, Max 5 | — | — | — | — | —
FP_LIGHTNING | — | int | ja, swgl, mb2 | Min 0, Max 5 | — | — | — | — | —
FP_RAGE | — | int | ja, swgl, mb2 | Min 0, Max 5 | — | — | — | — | —
FP_PROTECT | — | int | ja, swgl, mb2 | Min 0, Max 5 | — | — | — | — | —
FP_ABSORB | — | int | ja, swgl, mb2 | Min 0, Max 5 | — | — | — | — | —
FP_DRAIN | — | int | ja, swgl, mb2 | Min 0, Max 5 | — | — | — | — | —
FP_SEE | — | int | ja, swgl, mb2 | Min 0, Max 5 | — | — | — | — | —
FP_SABERTHROW | — | int | ja, swgl, mb2 | Min 0, Max 5 | — | — | — | — | —
FP_SABER_DEFENSE | — | int | ja, swgl, mb2 | Min 0, Max 5 | — | — | — | — | —
FP_SABER_OFFENSE | — | int | ja, swgl, mb2 | Min 0, Max 5 | — | — | — | — | —
reactions | — | int | ja, swgl, mb2 | Min 0, Max 5 | — | — | — | — | —
aim | — | int | ja, swgl, mb2 | Min 0, Max 5 | — | — | — | — | —
move | — | int | ja, swgl, mb2 | Min 0, Max 5 | — | — | — | — | —
acceleration | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | NPC movement acceleration.
aggression | — | int | ja, swgl, mb2 | Min 0, Max 5 | — | — | — | — | —
shootDistance | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Maximum distance at which the NPC will shoot.
behavior | — | int | ja, swgl, mb2 | Min 0, Max 10 | — | — | — | — | Default behavior state (bState_t: 0 default, 1 advance/fight, ... 10 flee).
evasion | — | int | ja, swgl, mb2 | Min 0, Max 5 | — | — | — | — | —
intelligence | — | int | ja, swgl, mb2 | Min 0, Max 5 | — | — | — | — | —
hfov | — | int | ja, swgl, mb2 | Min 1, Max 360 | — | — | — | — | —
vfov | — | int | ja, swgl, mb2 | Min 1, Max 360 | — | — | — | — | —
yawSpeed | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | —
walkSpeed | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | —
runSpeed | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Run speed; the game parses this with atoi (fractional values are truncated).
EarShot | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Hearing range.
VisRange | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Sight range.
Vigilance | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Alertness multiplier.
moveType | — | enum | ja, swgl, mb2 | — | — | [npc_move_types](../../Templates/enums/npc_move_types.json) | — | — | Multiplayer only acts on flyswim. Singleplayer also applies the other movement modes.
noLocationalDamage | — | bool | mb2 | — | — | — | — | — | Disable head/torso/limb damage zones.
FL_NO_KNOCKBACK | — | bool | mb2 | — | — | — | — | — | Prevent knockback.
FL_SHIELDED | — | bool | mb2 | — | — | — | — | — | Set the FL_SHIELDED entity flag (value must be 1).
Pbchance | — | int | mb2 | Min 0, Max 100 | — | — | — | — | Movie Battles II power-battle behavior chance.
MBchance | — | int | mb2 | Min 0, Max 100 | — | — | — | — | MBII behavior chance.
SBchance | — | int | mb2 | Min 0, Max 100 | — | — | — | — | MBII saber-battle behavior chance.
APmultiplier | — | float | mb2 | Min 0 | — | — | — | — | Movie Battles II AP multiplier (default 1.0).
ASmultiplier | — | float | mb2 | Min 0 | — | — | — | — | Movie Battles II AS multiplier (default 1.0).
BPmultiplier | — | float | mb2 | Min 0 | — | — | — | — | Movie Battles II BP multiplier (default 1.0).
CSmultiplier | — | float | mb2 | Min 0 | — | — | — | — | Movie Battles II CS multiplier (default 1.0).
blockRegenAmount | — | int | mb2 | Min 0 | — | — | — | — | Movie Battles II saber block regeneration amount.
blockRegenCap | — | int | mb2 | Min 0 | — | — | — | — | Movie Battles II saber block regeneration cap.
blockRegenRate | — | int | mb2 | Min 0 | — | — | — | — | Movie Battles II saber block regeneration rate.
forceImmunity | — | int | mb2 | Min 0, Max 2 | — | — | — | — | Movie Battles II force immunity level (0-2).
NPCAI_SHOCK_FIELD | — | bool | mb2 | — | — | — | — | — | Movie Battles II shock-field AI flag.
UnlimitedBP | — | bool | mb2 | — | — | — | — | — | Movie Battles II unlimited block points flag.
VIPhackTime | — | int | mb2 | Min 0 | — | — | — | — | Time required to hack this NPC (0 = not hackable; CLASS_DROID_VIP only).
scale | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Model scale percentage.
scalex | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Horizontal X scale percentage.
scaley | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Horizontal Y scale percentage.
scaleZ | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Vertical Z scale percentage.
height | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Standing height in game units.
crouchheight | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Crouched height in game units.
width | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Collision width in game units.
headYawRangeLeft | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | —
headYawRangeRight | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | —
headPitchRangeUp | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | —
headPitchRangeDown | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | —
torsoYawRangeLeft | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | —
torsoYawRangeRight | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | —
torsoPitchRangeUp | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | —
torsoPitchRangeDown | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | —
snd | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Voice/sound set prefix.
sndcombat | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | —
sndjedi | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | —
sndextra | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | —
surfOn | — | string | ja, swgl, mb2 | — | — | — | — | — | Space-separated surface names forced on.
surfOff | — | string | ja, swgl, mb2 | — | — | — | — | — | Space-separated surface names forced off.
dismemberProbHead | — | int | ja, swgl, mb2 | Min 0, Max 100 | — | — | — | — | —
dismemberProbArms | — | int | ja, swgl, mb2 | Min 0, Max 100 | — | — | — | — | —
dismemberProbLegs | — | int | ja, swgl, mb2 | Min 0, Max 100 | — | — | — | — | —
dismemberProbHands | — | int | ja, swgl, mb2 | Min 0, Max 100 | — | — | — | — | —
dismemberProbWaist | — | int | ja, swgl, mb2 | Min 0, Max 100 | — | — | — | — | —
noDismember | — | bool | mb2 | — | — | — | — | — | Movie Battles II: disallow dismemberment for this NPC.
race | — | string | ja, swgl, mb2 | — | — | — | — | — | Optional race string.
Pattern ^MB_ATT_[A-Za-z0-9_]+$ | — | int | mb2 | Min 0, Max 5 | — | — | — | — | Movie Battles II attribute level (MB_ATT_*) on this NPC.
