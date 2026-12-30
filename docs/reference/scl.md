# scl field reference

Repeated scalar keys use the **first** value. Numbered fields appear in template order. Block lists show their first index below.

Key | Aliases | Type | Games | Limits | Default | Enum | Conditions | Repetition | Description
---|---|---|---|---|---|---|---|---|---
name | — | string | ja | — | — | — | Required True | — | Internal class name referenced by .team class slots. Required; the game stops loading with an error without it.
model | — | modelRef | ja | — | — | — | — | — | Optional forced player model.
skin | — | skinRef | ja | — | — | — | — | — | Optional forced player skin.
uishader | — | shaderRef | ja | — | — | — | Required True | — | Portrait shader shown on the class selection screen. Required; the game stops loading with an error without it.
class_shader | — | shaderRef | ja | — | — | — | — | — | Class icon shader. Its suffix (infantry, vanguard, support, jedi_general, demolitionist, heavy_weapons) selects the base class.
maxhealth | — | int | ja | Min 0 | — | — | — | — | Maximum health; defaults to 100 when omitted.
starthealth | — | int | ja | Min 0 | — | — | — | — | Health at spawn; defaults to maxhealth when omitted.
maxarmor | — | int | ja | Min 0 | — | — | — | — | Maximum armor; defaults to 0 when omitted, or to startarmor if maxarmor is 0 and startarmor is set.
startarmor | — | int | ja | Min 0 | — | — | — | — | Armor at spawn; defaults to maxarmor when omitted.
speed | — | float | ja | Min 0 | — | — | — | — | Movement speed multiplier; defaults to 1.0 when omitted.
weapons | — | enumFlags | ja | — | — | [weapons](../../Templates/enums/weapons.json), [weapons_openjk](../../Templates/enums/weapons_openjk.json) | Required True | — | Pipe-separated weapon table flags (WP_*). Required; the game stops loading with an error without it. 0 means none. Classes without WP_SABER are also given WP_MELEE.
holdables | — | enumFlags | ja | — | — | [holdables](../../Templates/enums/holdables.json) | — | — | Pipe-separated holdable item flags (HI_*). 0 means none.
powerups | — | enumFlags | ja | — | — | [powerups](../../Templates/enums/powerups.json) | — | — | Pipe-separated powerup flags (PW_*). 0 means none.
forcepowers | — | enumLevels | ja | MinLevel 0, MaxLevel 5 | — | [force_powers](../../Templates/enums/force_powers.json), [force_powers_mb2](../../Templates/enums/force_powers_mb2.json), [force_powers_swgl](../../Templates/enums/force_powers_swgl.json), StandaloneValues [{"Value":"FP_ALL","Label":"All Force Powers","Description":"Grants every Force power at level 3."},{"Value":"0","Label":"No Force Powers","Description":"Clears all Force powers."}] | — | — | Pipe-separated Force powers (FP_*,level). Bare tokens default to level 3; levels are clamped to 0-5. FP_JUMP is an alias for FP_LEVITATION.
forcealignment | — | string | ja | — | — | — | — | — | Authored light/dark alignment hint present in shipped files; the OpenJK siege class parser does not read it.
saber1 | — | fileRef | ja | — | — | — | — | — | Primary lightsaber hilt name (from a loaded .sab file).
saber2 | — | fileRef | ja | — | — | — | — | — | Secondary lightsaber hilt name for dual wield.
sabercolor | — | int | ja | Min 0 | — | — | — | — | Forced primary saber color index (parsed with atoi).
saber2color | — | int | ja | Min 0 | — | — | — | — | Forced secondary saber color index (parsed with atoi).
saberstyle | — | enumFlags | ja | — | — | [saber_styles](../../Templates/enums/saber_styles.json) | — | — | Pipe-separated saber stance flags (SS_*). The JA parser reads the first saberstyle occurrence.
classflags | — | enumFlags | ja | — | — | [class_flags](../../Templates/enums/class_flags.json) | — | — | Pipe-separated siege class flags (CFL_*).
description | — | multilineString | ja | — | — | — | — | — | Top-level description string (displayed on the class selection screen).
