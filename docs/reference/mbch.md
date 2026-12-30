# mbch field reference

Repeated scalar keys use the **first** value. Numbered fields appear in template order. Block lists show their first index below.

Key | Aliases | Type | Games | Limits | Default | Enum | Conditions | Repetition | Description
---|---|---|---|---|---|---|---|---|---
name | — | string | mb2 | — | — | — | Required True | — | Name that team files use to find the class. The game stops loading with an error if it is missing.
MBClass | — | enum | mb2 | — | — | [classes](../../Templates/enums/classes.json) | — | — | Built-in class that supplies the default rules, specials and resource.
weapons | — | enumFlags | mb2 | — | — | [weapons](../../Templates/enums/weapons.json), [weapons_openjk](../../Templates/enums/weapons_openjk.json) | — | — | Weapons the class starts with.
holdables | — | enumFlags | mb2 | — | — | [holdables](../../Templates/enums/holdables.json) | — | — | Usable items the class carries.
powerups | — | enumFlags | mb2 | — | — | [powerups](../../Templates/enums/powerups.json) | — | — | Powerups that are active from the start.
disableGunBash | — | bool | mb2 | — | — | — | — | — | Turns off gun bashing.
held_freeze_stacks | — | int | mb2 | Min 0, Max 15000 | — | — | — | — | Milliseconds of freeze that each hit with the Freeze weapon flag adds to the target. The attacker's class sets it. Freeze time builds up to 15 seconds at most. The default is 600.
forcepowers | — | enumLevels | mb2 | MaxLevel 3 | — | [force_powers](../../Templates/enums/force_powers.json), [force_powers_mb2](../../Templates/enums/force_powers_mb2.json), [force_powers_swgl](../../Templates/enums/force_powers_swgl.json), StandaloneValues [{"Value":"FP_ALL","Label":"All Force Powers","Description":"Grants all Force powers at level 3."}] | — | — | Powers and their levels. A power without a level gets level 1.
forcepool | — | int | mb2 | — | — | — | — | — | Force points when full. The default is 100.
forceregen | — | float | mb2 | — | — | — | — | — | Speeds up the built-in regeneration of the class resource, and its drains. The default is 1, and 0 counts as 1. It applies twice to Force, so 2 is about four times as fast there.
attributes | — | enumLevels | mb2 | MaxLevel 5, OmittedLevel 3 | — | [attributes](../../Templates/enums/attributes.json) | — | — | Attributes and their ranks.
resource | — | enum | mb2 | — | — | [resources](../../Templates/enums/resources.json) | — | — | What the resource bar shows. Leave it out to take it from the base class or the attributes. An unknown name shows no resource.
classflags | — | enumFlags | mb2 | — | — | [class_flags](../../Templates/enums/class_flags.json) | — | — | Special rules for the class.
spinEnabled | — | bool | mb2 | — | 1 | — | — | — | On by default. 0 blocks the !spin command for this class.
petCamShader | — | shaderRef | mb2 | — | — | — | — | — | Replaces the overlay of the pet camera.
petCamTint | — | string | mb2 | — | — | — | — | — | Red, green, blue and alpha as four numbers with commas. The shader has to support tinting.
description | — | multilineString | mb2 | — | — | — | — | — | Text about the class in the class menu.
WeaponInfo | — | blockList | mb2 | — | — | — | — | WeaponInfo from 0 (continuous) | —
WeaponInfo.WeaponToReplace | — | enum | mb2 | — | — | [weapons](../../Templates/enums/weapons.json), [weapons_openjk](../../Templates/enums/weapons_openjk.json) | Required True | — | Weapon of the class that this block changes.
WeaponInfo.WeaponBasedOff | — | enum | mb2 | — | — | [weapons](../../Templates/enums/weapons.json), [weapons_openjk](../../Templates/enums/weapons_openjk.json) | Required True | — | Weapon that supplies the firing behavior.
WeaponInfo.WeaponName | — | string | mb2 | — | — | — | — | — | Name shown to players.
WeaponInfo.NewWorldModel | — | modelRef | mb2 | — | — | — | Required True, AllowBlank True | — | Model that other players see. The line is mandatory, but "" shows nothing.
WeaponInfo.NewViewModel | — | modelRef | mb2 | — | — | — | Required True, AllowBlank True | — | Model that the player sees. The line is mandatory, but "" shows nothing.
WeaponInfo.Icon | — | shaderRef | mb2 | — | — | — | Required True, AllowBlank True | — | The line is mandatory, but "" keeps the icon of the replaced weapon.
WeaponInfo.NewHandsModel | — | modelRef | mb2 | — | — | — | — | — | Replaces the first-person hands of the base weapon. First-Person Hand Model wins if both are set.
WeaponInfo.NewHandModel | — | modelRef | mb2 | — | — | — | — | — | Another key for the first-person hands model. It wins over First-Person Hands Model if both are set.
WeaponInfo.NewBarrelModel | — | modelRef | mb2 | — | — | — | — | — | —
WeaponInfo.CorrectedWorldModel | — | modelRef | mb2 | — | — | — | — | — | The game stores this value but R22.7 never uses it.
WeaponInfo.primFireEnabled | — | bool | mb2 | — | 1 | — | — | — | On by default. 0 turns primary fire off.
WeaponInfo.altFireEnabled | — | bool | mb2 | — | 1 | — | — | — | On by default. 0 turns secondary fire off.
WeaponInfo.clipSize | — | int | mb2 | — | — | — | — | — | Shots before a reload. 0 keeps the size of the base weapon. With -1 the weapon has no magazine and fires straight from its ammo.
WeaponInfo.customAmmo | — | int | mb2 | — | — | — | — | — | Ammo the player spawns with for this weapon. 0 keeps the normal amount.
WeaponInfo.ReloadTimeModifier | — | float | mb2 | — | — | — | — | — | Multiplier for the reload time. 0.5 halves it and 0 reloads at once. A minus sign is ignored. Leave it out to keep the normal time.
WeaponInfo.damageMod | — | float | mb2 | — | — | — | — | — | Damage multiplier. The default is 1. 0 deals no damage.
WeaponInfo.velocityMod | — | float | mb2 | — | — | — | — | — | Speed multiplier for projectiles. The default is 1.
WeaponInfo.rateMod | — | float | mb2 | — | — | — | — | — | Multiplier for the time between shots. The default is 1.
WeaponInfo.splashDamage | — | int | mb2 | — | — | — | — | — | Damage of the explosion. -1, the default, keeps the normal value.
WeaponInfo.splashRadius | — | int | mb2 | — | — | — | — | — | Size of the explosion. -1, the default, keeps the normal value.
WeaponInfo.isMinigun | — | bool | mb2 | — | — | — | — | — | Treats the weapon as a minigun.
WeaponInfo.primHitscanShot | — | bool | mb2 | — | — | — | — | — | Primary shots hit at once instead of flying.
WeaponInfo.primHitscanTracer | — | int | mb2 | — | — | — | — | — | How often primary hitscan shots draw a tracer. 0, the default, never does and 10 or more always does. From 1 to 9, higher values draw fewer.
WeaponInfo.altHitscanShot | — | bool | mb2 | — | — | — | — | — | Secondary shots hit at once instead of flying.
WeaponInfo.altHitscanTracer | — | int | mb2 | — | — | — | — | — | How often secondary hitscan shots draw a tracer. 0, the default, never does and 10 or more always does. From 1 to 9, higher values draw fewer.
WeaponInfo.FPMult | — | float | mb2 | — | — | — | — | — | Multiplier for the Force points a saber user loses when stopping a shot from this weapon. If set, the game ignores the five fields below. It applies twice to charged shots. 0 means not set.
WeaponInfo.FPChargeMult | — | float | mb2 | — | — | — | — | — | Multiplier for charged shots, on top of the fields below. 0 means not set.
WeaponInfo.FPBlockMinMult | — | float | mb2 | — | — | — | — | — | Multiplier for distant shots, from 600 units, while the saber user holds block. 0 means not set.
WeaponInfo.FPBlockMaxMult | — | float | mb2 | — | — | — | — | — | Multiplier for close shots, up to 200 units, while the saber user holds block. 0 means not set.
WeaponInfo.FPNoBlockMinMult | — | float | mb2 | — | — | — | — | — | Multiplier for distant shots, from 600 units, while the saber user does not hold block. 0 means not set.
WeaponInfo.FPNoBlockMaxMult | — | float | mb2 | — | — | — | — | — | Multiplier for close shots, up to 200 units, while the saber user does not hold block. 0 means not set.
WeaponInfo.primGore | — | bool | mb2 | — | — | — | — | — | Hits leave the wound mark that the victim's model defines in its gore.cfg instead of a burn mark. Models without one keep the burn mark.
WeaponInfo.altGore | — | bool | mb2 | — | — | — | — | — | Same as Primary Gore, for secondary shots.
WeaponInfo.missileModel | — | modelRef | mb2 | — | — | — | — | — | —
WeaponInfo.altMissileModel | — | modelRef | mb2 | — | — | — | — | — | —
WeaponInfo.MuzzleEffect | — | effectRef | mb2 | — | — | — | — | — | —
WeaponInfo.AltMuzzleEffect | — | effectRef | mb2 | — | — | — | — | — | —
WeaponInfo.missileEffect | — | effectRef | mb2 | — | — | — | — | — | —
WeaponInfo.AltmissileEffect | — | effectRef | mb2 | — | — | — | — | — | —
WeaponInfo.missile3Effect | — | effectRef | mb2 | — | — | — | — | — | Replaces the primary projectile effect on strengthened shots, such as a full shot from dual pistols. In R22.7 only pistol projectiles have them.
WeaponInfo.PowerupShotEffect | — | effectRef | mb2 | — | — | — | — | — | Replaces the secondary projectile effect on shots charged for at least one second. In R22.7 only pistol projectiles have them.
WeaponInfo.ChargeEffect | — | effectRef | mb2 | — | — | — | — | — | —
WeaponInfo.missileMissEffect | — | effectRef | mb2 | — | — | — | — | — | —
WeaponInfo.missileMissEffectEnhanced | — | string | mb2 | — | — | — | — | — | Used instead of Primary Wall Hit Effect when the player has cg_enhancedEffects on. Without a normal effect, everyone sees this one.
WeaponInfo.altMissileMissEffect | — | effectRef | mb2 | — | — | — | — | — | —
WeaponInfo.altMissileMissEffectEnhanced | — | string | mb2 | — | — | — | — | — | Used instead of Secondary Wall Hit Effect when the player has cg_enhancedEffects on. Without a normal effect, everyone sees this one.
WeaponInfo.missileHitHumanEffect | — | effectRef | mb2 | — | — | — | — | — | —
WeaponInfo.missileHitDroidEffect | — | effectRef | mb2 | — | — | — | — | — | —
WeaponInfo.altMissileHitHumanEffect | — | effectRef | mb2 | — | — | — | — | — | —
WeaponInfo.altMissileHitDroidEffect | — | effectRef | mb2 | — | — | — | — | — | —
WeaponInfo.disruptorBeam1 | — | string | mb2 | — | — | — | — | — | Shader that the game loads. No use of it was found in R22.7, so its effect is unknown.
WeaponInfo.disruptorBeam2 | — | string | mb2 | — | — | — | — | — | Shader that the game loads. No use of it was found in R22.7, so its effect is unknown.
WeaponInfo.FlashSound0 | — | soundRef | mb2 | — | — | — | — | — | —
WeaponInfo.FlashSound1 | — | soundRef | mb2 | — | — | — | — | — | —
WeaponInfo.FlashSound2 | — | soundRef | mb2 | — | — | — | — | — | —
WeaponInfo.FlashSound3 | — | soundRef | mb2 | — | — | — | — | — | —
WeaponInfo.AltFlashSound0 | — | soundRef | mb2 | — | — | — | — | — | —
WeaponInfo.AltFlashSound1 | — | soundRef | mb2 | — | — | — | — | — | —
WeaponInfo.AltFlashSound2 | — | soundRef | mb2 | — | — | — | — | — | —
WeaponInfo.AltFlashSound3 | — | soundRef | mb2 | — | — | — | — | — | —
WeaponInfo.ChargeSound | — | soundRef | mb2 | — | — | — | — | — | —
WeaponInfo.primChargeSound | — | soundRef | mb2 | — | — | — | — | — | —
WeaponInfo.altChargeSound | — | soundRef | mb2 | — | — | — | — | — | —
WeaponInfo.SelectSound | — | soundRef | mb2 | — | — | — | — | — | —
WeaponInfo.missileSound | — | soundRef | mb2 | — | — | — | — | — | —
WeaponInfo.altMissileSound | — | soundRef | mb2 | — | — | — | — | — | —
WeaponInfo.hasAnimOverrides | — | bool | mb2 | — | — | — | — | — | Turns on the animations below. Without it the game ignores them.
WeaponInfo.animStand | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"hasAnimOverrides","OneOf":["","0","false"]},"Message":"Ignored while Custom Animations is off.","JumpTo":"hasAnimOverrides"}] | — | —
WeaponInfo.animReady | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"hasAnimOverrides","OneOf":["","0","false"]},"Message":"Ignored while Custom Animations is off.","JumpTo":"hasAnimOverrides"}] | — | —
WeaponInfo.animReadyWalk | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"hasAnimOverrides","OneOf":["","0","false"]},"Message":"Ignored while Custom Animations is off.","JumpTo":"hasAnimOverrides"}] | — | —
WeaponInfo.animReadyRun | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"hasAnimOverrides","OneOf":["","0","false"]},"Message":"Ignored while Custom Animations is off.","JumpTo":"hasAnimOverrides"}] | — | —
WeaponInfo.animReadyNoAmmo | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"hasAnimOverrides","OneOf":["","0","false"]},"Message":"Ignored while Custom Animations is off.","JumpTo":"hasAnimOverrides"}] | — | —
WeaponInfo.animReadyZoom | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"hasAnimOverrides","OneOf":["","0","false"]},"Message":"Ignored while Custom Animations is off.","JumpTo":"hasAnimOverrides"}] | — | —
WeaponInfo.animReadyZoomRun | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"hasAnimOverrides","OneOf":["","0","false"]},"Message":"Ignored while Custom Animations is off.","JumpTo":"hasAnimOverrides"}] | — | —
WeaponInfo.animAttack | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"hasAnimOverrides","OneOf":["","0","false"]},"Message":"Ignored while Custom Animations is off.","JumpTo":"hasAnimOverrides"}] | — | —
WeaponInfo.animAttackWalk | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"hasAnimOverrides","OneOf":["","0","false"]},"Message":"Ignored while Custom Animations is off.","JumpTo":"hasAnimOverrides"}] | — | —
WeaponInfo.animAttackRun | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"hasAnimOverrides","OneOf":["","0","false"]},"Message":"Ignored while Custom Animations is off.","JumpTo":"hasAnimOverrides"}] | — | —
WeaponInfo.animAttackZoom | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"hasAnimOverrides","OneOf":["","0","false"]},"Message":"Ignored while Custom Animations is off.","JumpTo":"hasAnimOverrides"}] | — | —
WeaponInfo.animAttackZoomRun | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"hasAnimOverrides","OneOf":["","0","false"]},"Message":"Ignored while Custom Animations is off.","JumpTo":"hasAnimOverrides"}] | — | —
WeaponInfo.animWalkAttackR | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"hasAnimOverrides","OneOf":["","0","false"]},"Message":"Ignored while Custom Animations is off.","JumpTo":"hasAnimOverrides"}] | — | —
WeaponInfo.animWalkAttackL | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"hasAnimOverrides","OneOf":["","0","false"]},"Message":"Ignored while Custom Animations is off.","JumpTo":"hasAnimOverrides"}] | — | —
WeaponInfo.animRunAttackR | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"hasAnimOverrides","OneOf":["","0","false"]},"Message":"Ignored while Custom Animations is off.","JumpTo":"hasAnimOverrides"}] | — | —
WeaponInfo.animRunAttackL | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"hasAnimOverrides","OneOf":["","0","false"]},"Message":"Ignored while Custom Animations is off.","JumpTo":"hasAnimOverrides"}] | — | —
WeaponInfo.animCharge | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"hasAnimOverrides","OneOf":["","0","false"]},"Message":"Ignored while Custom Animations is off.","JumpTo":"hasAnimOverrides"}] | — | —
WeaponInfo.typeCharge | — | int | mb2 | — | — | [weapon_charge_types](../../Templates/enums/weapon_charge_types.json), NumericEnum True | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"hasAnimOverrides","OneOf":["","0","false"]},"Message":"Ignored while Custom Animations is off.","JumpTo":"hasAnimOverrides"},{"When":{"Field":"","Empty":true},"Message":"Inherited from the base weapon."}] | — | How the charge animation plays. 0 plays none, 1 starts it and 2 keeps it running without a restart. Without a value, the base weapon decides. Needs Custom Animations.
WeaponInfo.idleAnim | — | string | mb2 | — | — | — | — | — | No longer read by the game. Set Custom Animations to 1 and use animReady.
WeaponInfo.firingAnim | — | string | mb2 | — | — | — | — | — | No longer read by the game. Set Custom Animations to 1 and use animAttack.
ForceInfo | — | blockList | mb2 | — | — | — | — | ForceInfo from 0 (continuous) | —
ForceInfo.ForceToReplace | — | enum | mb2 | — | — | [force_powers](../../Templates/enums/force_powers.json), [force_powers_mb2](../../Templates/enums/force_powers_mb2.json), [force_powers_swgl](../../Templates/enums/force_powers_swgl.json) | Required True | — | Force power whose look and sound this block changes.
ForceInfo.ForcePowerName | — | string | mb2 | — | — | — | — | — | Name shown to players.
ForceInfo.Icon | — | shaderRef | mb2 | — | — | — | Required True, AllowBlank True | — | The line is mandatory, but "" keeps the normal icon.
ForceInfo.HandShader | — | string | mb2 | — | — | — | — | — | —
ForceInfo.HandShaderRed | — | float | mb2 | WarningMin 0, WarningMax 255 | — | — | — | — | Red part of the glow, from 0 to 255. The default is 255.
ForceInfo.HandShaderGreen | — | float | mb2 | WarningMin 0, WarningMax 255 | — | — | — | — | Green part of the glow, from 0 to 255. The default is 255.
ForceInfo.HandShaderBlue | — | float | mb2 | WarningMin 0, WarningMax 255 | — | — | — | — | Blue part of the glow, from 0 to 255. The default is 255.
ForceInfo.HandShader2 | — | string | mb2 | — | — | — | — | — | —
ForceInfo.HandShader2Red | — | float | mb2 | WarningMin 0, WarningMax 255 | — | — | — | — | Red part of the glow, from 0 to 255. The default is 255.
ForceInfo.HandShader2Green | — | float | mb2 | WarningMin 0, WarningMax 255 | — | — | — | — | Green part of the glow, from 0 to 255. The default is 255.
ForceInfo.HandShader2Blue | — | float | mb2 | WarningMin 0, WarningMax 255 | — | — | — | — | Blue part of the glow, from 0 to 255. The default is 255.
ForceInfo.ConeEffect | — | effectRef | mb2 | — | — | — | — | — | —
ForceInfo.StartSound | — | soundRef | mb2 | — | — | — | — | — | —
ForceInfo.LoopSound | — | soundRef | mb2 | — | — | — | — | — | —
ForceInfo.HitSound | — | soundRef | mb2 | — | — | — | — | — | —
ForceInfo.gripDamage | — | int | mb2 | — | — | — | — | — | Damage for Grip. -1000, the default, keeps the normal damage.
model | — | modelRef | mb2 | — | — | — | — | — | Folder name of the player model, such as kyle.
skin | — | skinRef | mb2 | — | — | — | — | — | Skin of the model above, such as default.
modelscale | — | float | mb2 | — | — | — | — | — | Size of the character. 1 is normal size.
customred | — | float | mb2 | — | — | — | — | — | Red part of the model tint, from 0 to 1. The default is 1.
customgreen | — | float | mb2 | — | — | — | — | — | Green part of the model tint, from 0 to 1. The default is 1.
customblue | — | float | mb2 | — | — | — | — | — | Blue part of the model tint, from 0 to 1. The default is 1.
userRGB | — | bool | mb2 | — | — | — | — | — | Players pick the model color in the class menu. The class color is only their starting color. With 0, everyone gets the class color.
uishader | — | shaderRef | mb2 | — | — | — | — | — | Picture of the class in the menus.
uiglobal | — | shaderRef | mb2 | — | — | — | — | — | Picture shown for the class in the class list instead of Class Icon.
uioverlay | — | shaderRef | mb2 | — | — | — | — | — | Small picture in the bottom right corner of the class icon, for example a role marker. Right Icon Overlay replaces it.
uioverlay_l | — | shaderRef | mb2 | — | — | — | — | — | Small picture at the bottom left of the class icon.
uioverlay_c | — | shaderRef | mb2 | — | — | — | — | — | Small picture at the bottom center of the class icon.
uioverlay_r | — | shaderRef | mb2 | — | — | — | — | — | Small picture at the bottom right of the class icon.
headSwapModel | — | modelRef | mb2 | — | — | — | — | — | Player model that supplies a replacement head.
headSwapSkin | — | skinRef | mb2 | — | — | — | — | — | Skin for the replacement head.
humanoidSkeleton | — | bool | mb2 | — | — | — | — | — | Makes the model use the standard humanoid animation set instead of its own animation.cfg.
model_1 | — | modelRef | mb2 | — | — | — | — | — | Model of appearance 1.
model_2 | — | modelRef | mb2 | — | — | — | — | — | Model of appearance 2.
model_3 | — | modelRef | mb2 | — | — | — | — | — | Model of appearance 3.
model_4 | — | modelRef | mb2 | — | — | — | — | — | Model of appearance 4.
model_5 | — | modelRef | mb2 | — | — | — | — | — | Model of appearance 5.
model_6 | — | modelRef | mb2 | — | — | — | — | — | Model of appearance 6.
model_7 | — | modelRef | mb2 | — | — | — | — | — | Model of appearance 7.
model_8 | — | modelRef | mb2 | — | — | — | — | — | Model of appearance 8.
model_9 | — | modelRef | mb2 | — | — | — | — | — | Model of appearance 9.
model_10 | — | modelRef | mb2 | — | — | — | — | — | Model of appearance 10.
model_11 | — | modelRef | mb2 | — | — | — | — | — | Model of appearance 11.
model_12 | — | modelRef | mb2 | — | — | — | — | — | Model of appearance 12.
model_13 | — | modelRef | mb2 | — | — | — | — | — | Model of appearance 13.
model_14 | — | modelRef | mb2 | — | — | — | — | — | Model of appearance 14.
model_15 | — | modelRef | mb2 | — | — | — | — | — | Model of appearance 15.
model_16 | — | modelRef | mb2 | — | — | — | — | — | Model of appearance 16.
model_17 | — | modelRef | mb2 | — | — | — | — | — | Model of appearance 17.
model_18 | — | modelRef | mb2 | — | — | — | — | — | Model of appearance 18.
model_19 | — | modelRef | mb2 | — | — | — | — | — | Model of appearance 19.
model_20 | — | modelRef | mb2 | — | — | — | — | — | Model of appearance 20.
skin_1 | — | skinRef | mb2 | — | — | — | — | — | Skin of appearance 1.
skin_2 | — | skinRef | mb2 | — | — | — | — | — | Skin of appearance 2.
skin_3 | — | skinRef | mb2 | — | — | — | — | — | Skin of appearance 3.
skin_4 | — | skinRef | mb2 | — | — | — | — | — | Skin of appearance 4.
skin_5 | — | skinRef | mb2 | — | — | — | — | — | Skin of appearance 5.
skin_6 | — | skinRef | mb2 | — | — | — | — | — | Skin of appearance 6.
skin_7 | — | skinRef | mb2 | — | — | — | — | — | Skin of appearance 7.
skin_8 | — | skinRef | mb2 | — | — | — | — | — | Skin of appearance 8.
skin_9 | — | skinRef | mb2 | — | — | — | — | — | Skin of appearance 9.
skin_10 | — | skinRef | mb2 | — | — | — | — | — | Skin of appearance 10.
skin_11 | — | skinRef | mb2 | — | — | — | — | — | Skin of appearance 11.
skin_12 | — | skinRef | mb2 | — | — | — | — | — | Skin of appearance 12.
skin_13 | — | skinRef | mb2 | — | — | — | — | — | Skin of appearance 13.
skin_14 | — | skinRef | mb2 | — | — | — | — | — | Skin of appearance 14.
skin_15 | — | skinRef | mb2 | — | — | — | — | — | Skin of appearance 15.
skin_16 | — | skinRef | mb2 | — | — | — | — | — | Skin of appearance 16.
skin_17 | — | skinRef | mb2 | — | — | — | — | — | Skin of appearance 17.
skin_18 | — | skinRef | mb2 | — | — | — | — | — | Skin of appearance 18.
skin_19 | — | skinRef | mb2 | — | — | — | — | — | Skin of appearance 19.
skin_20 | — | skinRef | mb2 | — | — | — | — | — | Skin of appearance 20.
uishader_1 | — | shaderRef | mb2 | — | — | — | — | — | Menu picture of appearance 1.
uishader_2 | — | shaderRef | mb2 | — | — | — | — | — | Menu picture of appearance 2.
uishader_3 | — | shaderRef | mb2 | — | — | — | — | — | Menu picture of appearance 3.
uishader_4 | — | shaderRef | mb2 | — | — | — | — | — | Menu picture of appearance 4.
uishader_5 | — | shaderRef | mb2 | — | — | — | — | — | Menu picture of appearance 5.
uishader_6 | — | shaderRef | mb2 | — | — | — | — | — | Menu picture of appearance 6.
uishader_7 | — | shaderRef | mb2 | — | — | — | — | — | Menu picture of appearance 7.
uishader_8 | — | shaderRef | mb2 | — | — | — | — | — | Menu picture of appearance 8.
uishader_9 | — | shaderRef | mb2 | — | — | — | — | — | Menu picture of appearance 9.
uishader_10 | — | shaderRef | mb2 | — | — | — | — | — | Menu picture of appearance 10.
uishader_11 | — | shaderRef | mb2 | — | — | — | — | — | Menu picture of appearance 11.
uishader_12 | — | shaderRef | mb2 | — | — | — | — | — | Menu picture of appearance 12.
uishader_13 | — | shaderRef | mb2 | — | — | — | — | — | Menu picture of appearance 13.
uishader_14 | — | shaderRef | mb2 | — | — | — | — | — | Menu picture of appearance 14.
uishader_15 | — | shaderRef | mb2 | — | — | — | — | — | Menu picture of appearance 15.
uishader_16 | — | shaderRef | mb2 | — | — | — | — | — | Menu picture of appearance 16.
uishader_17 | — | shaderRef | mb2 | — | — | — | — | — | Menu picture of appearance 17.
uishader_18 | — | shaderRef | mb2 | — | — | — | — | — | Menu picture of appearance 18.
uishader_19 | — | shaderRef | mb2 | — | — | — | — | — | Menu picture of appearance 19.
uishader_20 | — | shaderRef | mb2 | — | — | — | — | — | Menu picture of appearance 20.
customred_1 | — | float | mb2 | — | — | — | — | — | Red part of the tint for appearance 1, from 0 to 1.
customred_2 | — | float | mb2 | — | — | — | — | — | Red part of the tint for appearance 2, from 0 to 1.
customred_3 | — | float | mb2 | — | — | — | — | — | Red part of the tint for appearance 3, from 0 to 1.
customred_4 | — | float | mb2 | — | — | — | — | — | Red part of the tint for appearance 4, from 0 to 1.
customred_5 | — | float | mb2 | — | — | — | — | — | Red part of the tint for appearance 5, from 0 to 1.
customred_6 | — | float | mb2 | — | — | — | — | — | Red part of the tint for appearance 6, from 0 to 1.
customred_7 | — | float | mb2 | — | — | — | — | — | Red part of the tint for appearance 7, from 0 to 1.
customred_8 | — | float | mb2 | — | — | — | — | — | Red part of the tint for appearance 8, from 0 to 1.
customred_9 | — | float | mb2 | — | — | — | — | — | Red part of the tint for appearance 9, from 0 to 1.
customred_10 | — | float | mb2 | — | — | — | — | — | Red part of the tint for appearance 10, from 0 to 1.
customred_11 | — | float | mb2 | — | — | — | — | — | Red part of the tint for appearance 11, from 0 to 1.
customred_12 | — | float | mb2 | — | — | — | — | — | Red part of the tint for appearance 12, from 0 to 1.
customred_13 | — | float | mb2 | — | — | — | — | — | Red part of the tint for appearance 13, from 0 to 1.
customred_14 | — | float | mb2 | — | — | — | — | — | Red part of the tint for appearance 14, from 0 to 1.
customred_15 | — | float | mb2 | — | — | — | — | — | Red part of the tint for appearance 15, from 0 to 1.
customred_16 | — | float | mb2 | — | — | — | — | — | Red part of the tint for appearance 16, from 0 to 1.
customred_17 | — | float | mb2 | — | — | — | — | — | Red part of the tint for appearance 17, from 0 to 1.
customred_18 | — | float | mb2 | — | — | — | — | — | Red part of the tint for appearance 18, from 0 to 1.
customred_19 | — | float | mb2 | — | — | — | — | — | Red part of the tint for appearance 19, from 0 to 1.
customred_20 | — | float | mb2 | — | — | — | — | — | Red part of the tint for appearance 20, from 0 to 1.
customgreen_1 | — | float | mb2 | — | — | — | — | — | Green part of the tint for appearance 1, from 0 to 1.
customgreen_2 | — | float | mb2 | — | — | — | — | — | Green part of the tint for appearance 2, from 0 to 1.
customgreen_3 | — | float | mb2 | — | — | — | — | — | Green part of the tint for appearance 3, from 0 to 1.
customgreen_4 | — | float | mb2 | — | — | — | — | — | Green part of the tint for appearance 4, from 0 to 1.
customgreen_5 | — | float | mb2 | — | — | — | — | — | Green part of the tint for appearance 5, from 0 to 1.
customgreen_6 | — | float | mb2 | — | — | — | — | — | Green part of the tint for appearance 6, from 0 to 1.
customgreen_7 | — | float | mb2 | — | — | — | — | — | Green part of the tint for appearance 7, from 0 to 1.
customgreen_8 | — | float | mb2 | — | — | — | — | — | Green part of the tint for appearance 8, from 0 to 1.
customgreen_9 | — | float | mb2 | — | — | — | — | — | Green part of the tint for appearance 9, from 0 to 1.
customgreen_10 | — | float | mb2 | — | — | — | — | — | Green part of the tint for appearance 10, from 0 to 1.
customgreen_11 | — | float | mb2 | — | — | — | — | — | Green part of the tint for appearance 11, from 0 to 1.
customgreen_12 | — | float | mb2 | — | — | — | — | — | Green part of the tint for appearance 12, from 0 to 1.
customgreen_13 | — | float | mb2 | — | — | — | — | — | Green part of the tint for appearance 13, from 0 to 1.
customgreen_14 | — | float | mb2 | — | — | — | — | — | Green part of the tint for appearance 14, from 0 to 1.
customgreen_15 | — | float | mb2 | — | — | — | — | — | Green part of the tint for appearance 15, from 0 to 1.
customgreen_16 | — | float | mb2 | — | — | — | — | — | Green part of the tint for appearance 16, from 0 to 1.
customgreen_17 | — | float | mb2 | — | — | — | — | — | Green part of the tint for appearance 17, from 0 to 1.
customgreen_18 | — | float | mb2 | — | — | — | — | — | Green part of the tint for appearance 18, from 0 to 1.
customgreen_19 | — | float | mb2 | — | — | — | — | — | Green part of the tint for appearance 19, from 0 to 1.
customgreen_20 | — | float | mb2 | — | — | — | — | — | Green part of the tint for appearance 20, from 0 to 1.
customblue_1 | — | float | mb2 | — | — | — | — | — | Blue part of the tint for appearance 1, from 0 to 1.
customblue_2 | — | float | mb2 | — | — | — | — | — | Blue part of the tint for appearance 2, from 0 to 1.
customblue_3 | — | float | mb2 | — | — | — | — | — | Blue part of the tint for appearance 3, from 0 to 1.
customblue_4 | — | float | mb2 | — | — | — | — | — | Blue part of the tint for appearance 4, from 0 to 1.
customblue_5 | — | float | mb2 | — | — | — | — | — | Blue part of the tint for appearance 5, from 0 to 1.
customblue_6 | — | float | mb2 | — | — | — | — | — | Blue part of the tint for appearance 6, from 0 to 1.
customblue_7 | — | float | mb2 | — | — | — | — | — | Blue part of the tint for appearance 7, from 0 to 1.
customblue_8 | — | float | mb2 | — | — | — | — | — | Blue part of the tint for appearance 8, from 0 to 1.
customblue_9 | — | float | mb2 | — | — | — | — | — | Blue part of the tint for appearance 9, from 0 to 1.
customblue_10 | — | float | mb2 | — | — | — | — | — | Blue part of the tint for appearance 10, from 0 to 1.
customblue_11 | — | float | mb2 | — | — | — | — | — | Blue part of the tint for appearance 11, from 0 to 1.
customblue_12 | — | float | mb2 | — | — | — | — | — | Blue part of the tint for appearance 12, from 0 to 1.
customblue_13 | — | float | mb2 | — | — | — | — | — | Blue part of the tint for appearance 13, from 0 to 1.
customblue_14 | — | float | mb2 | — | — | — | — | — | Blue part of the tint for appearance 14, from 0 to 1.
customblue_15 | — | float | mb2 | — | — | — | — | — | Blue part of the tint for appearance 15, from 0 to 1.
customblue_16 | — | float | mb2 | — | — | — | — | — | Blue part of the tint for appearance 16, from 0 to 1.
customblue_17 | — | float | mb2 | — | — | — | — | — | Blue part of the tint for appearance 17, from 0 to 1.
customblue_18 | — | float | mb2 | — | — | — | — | — | Blue part of the tint for appearance 18, from 0 to 1.
customblue_19 | — | float | mb2 | — | — | — | — | — | Blue part of the tint for appearance 19, from 0 to 1.
customblue_20 | — | float | mb2 | — | — | — | — | — | Blue part of the tint for appearance 20, from 0 to 1.
userRGB_1 | — | bool | mb2 | — | — | — | — | — | Players pick the model color of appearance 1 in the class menu. With 0, everyone gets the class color.
userRGB_2 | — | bool | mb2 | — | — | — | — | — | Players pick the model color of appearance 2 in the class menu. With 0, everyone gets the class color.
userRGB_3 | — | bool | mb2 | — | — | — | — | — | Players pick the model color of appearance 3 in the class menu. With 0, everyone gets the class color.
userRGB_4 | — | bool | mb2 | — | — | — | — | — | Players pick the model color of appearance 4 in the class menu. With 0, everyone gets the class color.
userRGB_5 | — | bool | mb2 | — | — | — | — | — | Players pick the model color of appearance 5 in the class menu. With 0, everyone gets the class color.
userRGB_6 | — | bool | mb2 | — | — | — | — | — | Players pick the model color of appearance 6 in the class menu. With 0, everyone gets the class color.
userRGB_7 | — | bool | mb2 | — | — | — | — | — | Players pick the model color of appearance 7 in the class menu. With 0, everyone gets the class color.
userRGB_8 | — | bool | mb2 | — | — | — | — | — | Players pick the model color of appearance 8 in the class menu. With 0, everyone gets the class color.
userRGB_9 | — | bool | mb2 | — | — | — | — | — | Players pick the model color of appearance 9 in the class menu. With 0, everyone gets the class color.
userRGB_10 | — | bool | mb2 | — | — | — | — | — | Players pick the model color of appearance 10 in the class menu. With 0, everyone gets the class color.
userRGB_11 | — | bool | mb2 | — | — | — | — | — | Players pick the model color of appearance 11 in the class menu. With 0, everyone gets the class color.
userRGB_12 | — | bool | mb2 | — | — | — | — | — | Players pick the model color of appearance 12 in the class menu. With 0, everyone gets the class color.
userRGB_13 | — | bool | mb2 | — | — | — | — | — | Players pick the model color of appearance 13 in the class menu. With 0, everyone gets the class color.
userRGB_14 | — | bool | mb2 | — | — | — | — | — | Players pick the model color of appearance 14 in the class menu. With 0, everyone gets the class color.
userRGB_15 | — | bool | mb2 | — | — | — | — | — | Players pick the model color of appearance 15 in the class menu. With 0, everyone gets the class color.
userRGB_16 | — | bool | mb2 | — | — | — | — | — | Players pick the model color of appearance 16 in the class menu. With 0, everyone gets the class color.
userRGB_17 | — | bool | mb2 | — | — | — | — | — | Players pick the model color of appearance 17 in the class menu. With 0, everyone gets the class color.
userRGB_18 | — | bool | mb2 | — | — | — | — | — | Players pick the model color of appearance 18 in the class menu. With 0, everyone gets the class color.
userRGB_19 | — | bool | mb2 | — | — | — | — | — | Players pick the model color of appearance 19 in the class menu. With 0, everyone gets the class color.
userRGB_20 | — | bool | mb2 | — | — | — | — | — | Players pick the model color of appearance 20 in the class menu. With 0, everyone gets the class color.
soundset | — | soundRef | mb2 | — | — | — | — | — | The R22.7 class parser does not read this key, so it has no effect.
saber1 | — | fileRef | mb2 | — | — | — | — | — | Saber in the right hand, named as in the .sab files.
saber2 | — | fileRef | mb2 | — | — | — | — | — | Saber in the left hand. Leave it out for a single saber.
sabercolor | — | float | mb2 | BladeColor True | — | — | — | — | A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
saber2color | — | float | mb2 | BladeColor True | — | — | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"saber2","Empty":true},"Message":"No second saber, so this color is not used.","JumpTo":"saber2"}] | — | A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
saberstyle | — | enumFlags | mb2 | — | — | [saber_styles](../../Templates/enums/saber_styles.json) | — | — | Styles the class can switch between.
saberDamage | — | int | mb2 | — | — | — | — | — | Replaces the normal swing damage. 0 keeps the normal damage.
saberDamageStyle | — | string | mb2 | — | — | — | — | — | Swing damage for single styles. Write style,damage pairs separated by &#124;, such as SS_FAST,60&#124;SS_STRONG,150.
saberThrowDamage | — | int | mb2 | — | — | — | — | — | Damage setting for a thrown saber. 0 keeps the normal damage.
saberSpecialDamage | — | float | mb2 | — | — | — | — | — | Damage multiplier for special saber attacks. The default is 1.
saberMaxChain | — | int | mb2 | — | — | — | — | — | Number of swings allowed in a row. 0 keeps the limit of the saber style.
saberStanceAnim | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | Stance while holding an active saber.
SS_FastPerks | — | enumFlags | mb2 | — | — | [saber_style_perks](../../Templates/enums/saber_style_perks.json) | — | — | Perks that apply while SS_FAST is active.
SS_MediumPerks | — | enumFlags | mb2 | — | — | [saber_style_perks](../../Templates/enums/saber_style_perks.json) | — | — | Perks that apply while SS_MEDIUM is active.
SS_StrongPerks | — | enumFlags | mb2 | — | — | [saber_style_perks](../../Templates/enums/saber_style_perks.json) | — | — | Perks that apply while SS_STRONG is active.
SS_DesannPerks | — | enumFlags | mb2 | — | — | [saber_style_perks](../../Templates/enums/saber_style_perks.json) | — | — | Perks that apply while SS_DESANN is active.
SS_TavionPerks | — | enumFlags | mb2 | — | — | [saber_style_perks](../../Templates/enums/saber_style_perks.json) | — | — | Perks that apply while SS_TAVION is active.
SS_DualPerks | — | enumFlags | mb2 | — | — | [saber_style_perks](../../Templates/enums/saber_style_perks.json) | — | — | Perks that apply while SS_DUAL is active.
SS_StaffPerks | — | enumFlags | mb2 | — | — | [saber_style_perks](../../Templates/enums/saber_style_perks.json) | — | — | Perks that apply while SS_STAFF is active.
saber1_1 | — | fileRef | mb2 | — | — | — | — | — | First saber of appearance 1.
saber1_2 | — | fileRef | mb2 | — | — | — | — | — | First saber of appearance 2.
saber1_3 | — | fileRef | mb2 | — | — | — | — | — | First saber of appearance 3.
saber1_4 | — | fileRef | mb2 | — | — | — | — | — | First saber of appearance 4.
saber1_5 | — | fileRef | mb2 | — | — | — | — | — | First saber of appearance 5.
saber1_6 | — | fileRef | mb2 | — | — | — | — | — | First saber of appearance 6.
saber1_7 | — | fileRef | mb2 | — | — | — | — | — | First saber of appearance 7.
saber1_8 | — | fileRef | mb2 | — | — | — | — | — | First saber of appearance 8.
saber1_9 | — | fileRef | mb2 | — | — | — | — | — | First saber of appearance 9.
saber1_10 | — | fileRef | mb2 | — | — | — | — | — | First saber of appearance 10.
saber1_11 | — | fileRef | mb2 | — | — | — | — | — | First saber of appearance 11.
saber1_12 | — | fileRef | mb2 | — | — | — | — | — | First saber of appearance 12.
saber1_13 | — | fileRef | mb2 | — | — | — | — | — | First saber of appearance 13.
saber1_14 | — | fileRef | mb2 | — | — | — | — | — | First saber of appearance 14.
saber1_15 | — | fileRef | mb2 | — | — | — | — | — | First saber of appearance 15.
saber1_16 | — | fileRef | mb2 | — | — | — | — | — | First saber of appearance 16.
saber1_17 | — | fileRef | mb2 | — | — | — | — | — | First saber of appearance 17.
saber1_18 | — | fileRef | mb2 | — | — | — | — | — | First saber of appearance 18.
saber1_19 | — | fileRef | mb2 | — | — | — | — | — | First saber of appearance 19.
saber1_20 | — | fileRef | mb2 | — | — | — | — | — | First saber of appearance 20.
saber2_1 | — | fileRef | mb2 | — | — | — | — | — | Second saber of appearance 1.
saber2_2 | — | fileRef | mb2 | — | — | — | — | — | Second saber of appearance 2.
saber2_3 | — | fileRef | mb2 | — | — | — | — | — | Second saber of appearance 3.
saber2_4 | — | fileRef | mb2 | — | — | — | — | — | Second saber of appearance 4.
saber2_5 | — | fileRef | mb2 | — | — | — | — | — | Second saber of appearance 5.
saber2_6 | — | fileRef | mb2 | — | — | — | — | — | Second saber of appearance 6.
saber2_7 | — | fileRef | mb2 | — | — | — | — | — | Second saber of appearance 7.
saber2_8 | — | fileRef | mb2 | — | — | — | — | — | Second saber of appearance 8.
saber2_9 | — | fileRef | mb2 | — | — | — | — | — | Second saber of appearance 9.
saber2_10 | — | fileRef | mb2 | — | — | — | — | — | Second saber of appearance 10.
saber2_11 | — | fileRef | mb2 | — | — | — | — | — | Second saber of appearance 11.
saber2_12 | — | fileRef | mb2 | — | — | — | — | — | Second saber of appearance 12.
saber2_13 | — | fileRef | mb2 | — | — | — | — | — | Second saber of appearance 13.
saber2_14 | — | fileRef | mb2 | — | — | — | — | — | Second saber of appearance 14.
saber2_15 | — | fileRef | mb2 | — | — | — | — | — | Second saber of appearance 15.
saber2_16 | — | fileRef | mb2 | — | — | — | — | — | Second saber of appearance 16.
saber2_17 | — | fileRef | mb2 | — | — | — | — | — | Second saber of appearance 17.
saber2_18 | — | fileRef | mb2 | — | — | — | — | — | Second saber of appearance 18.
saber2_19 | — | fileRef | mb2 | — | — | — | — | — | Second saber of appearance 19.
saber2_20 | — | fileRef | mb2 | — | — | — | — | — | Second saber of appearance 20.
sabercolor_1 | — | float | mb2 | BladeColor True | — | — | — | — | First blade color of appearance 1. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
sabercolor_2 | — | float | mb2 | BladeColor True | — | — | — | — | First blade color of appearance 2. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
sabercolor_3 | — | float | mb2 | BladeColor True | — | — | — | — | First blade color of appearance 3. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
sabercolor_4 | — | float | mb2 | BladeColor True | — | — | — | — | First blade color of appearance 4. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
sabercolor_5 | — | float | mb2 | BladeColor True | — | — | — | — | First blade color of appearance 5. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
sabercolor_6 | — | float | mb2 | BladeColor True | — | — | — | — | First blade color of appearance 6. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
sabercolor_7 | — | float | mb2 | BladeColor True | — | — | — | — | First blade color of appearance 7. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
sabercolor_8 | — | float | mb2 | BladeColor True | — | — | — | — | First blade color of appearance 8. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
sabercolor_9 | — | float | mb2 | BladeColor True | — | — | — | — | First blade color of appearance 9. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
sabercolor_10 | — | float | mb2 | BladeColor True | — | — | — | — | First blade color of appearance 10. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
sabercolor_11 | — | float | mb2 | BladeColor True | — | — | — | — | First blade color of appearance 11. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
sabercolor_12 | — | float | mb2 | BladeColor True | — | — | — | — | First blade color of appearance 12. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
sabercolor_13 | — | float | mb2 | BladeColor True | — | — | — | — | First blade color of appearance 13. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
sabercolor_14 | — | float | mb2 | BladeColor True | — | — | — | — | First blade color of appearance 14. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
sabercolor_15 | — | float | mb2 | BladeColor True | — | — | — | — | First blade color of appearance 15. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
sabercolor_16 | — | float | mb2 | BladeColor True | — | — | — | — | First blade color of appearance 16. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
sabercolor_17 | — | float | mb2 | BladeColor True | — | — | — | — | First blade color of appearance 17. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
sabercolor_18 | — | float | mb2 | BladeColor True | — | — | — | — | First blade color of appearance 18. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
sabercolor_19 | — | float | mb2 | BladeColor True | — | — | — | — | First blade color of appearance 19. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
sabercolor_20 | — | float | mb2 | BladeColor True | — | — | — | — | First blade color of appearance 20. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
saber2color_1 | — | float | mb2 | BladeColor True | — | — | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"saber2_1","Empty":true},"Message":"No second saber, so this color is not used.","JumpTo":"saber2_1"}] | — | Second blade color of appearance 1. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
saber2color_2 | — | float | mb2 | BladeColor True | — | — | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"saber2_2","Empty":true},"Message":"No second saber, so this color is not used.","JumpTo":"saber2_2"}] | — | Second blade color of appearance 2. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
saber2color_3 | — | float | mb2 | BladeColor True | — | — | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"saber2_3","Empty":true},"Message":"No second saber, so this color is not used.","JumpTo":"saber2_3"}] | — | Second blade color of appearance 3. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
saber2color_4 | — | float | mb2 | BladeColor True | — | — | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"saber2_4","Empty":true},"Message":"No second saber, so this color is not used.","JumpTo":"saber2_4"}] | — | Second blade color of appearance 4. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
saber2color_5 | — | float | mb2 | BladeColor True | — | — | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"saber2_5","Empty":true},"Message":"No second saber, so this color is not used.","JumpTo":"saber2_5"}] | — | Second blade color of appearance 5. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
saber2color_6 | — | float | mb2 | BladeColor True | — | — | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"saber2_6","Empty":true},"Message":"No second saber, so this color is not used.","JumpTo":"saber2_6"}] | — | Second blade color of appearance 6. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
saber2color_7 | — | float | mb2 | BladeColor True | — | — | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"saber2_7","Empty":true},"Message":"No second saber, so this color is not used.","JumpTo":"saber2_7"}] | — | Second blade color of appearance 7. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
saber2color_8 | — | float | mb2 | BladeColor True | — | — | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"saber2_8","Empty":true},"Message":"No second saber, so this color is not used.","JumpTo":"saber2_8"}] | — | Second blade color of appearance 8. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
saber2color_9 | — | float | mb2 | BladeColor True | — | — | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"saber2_9","Empty":true},"Message":"No second saber, so this color is not used.","JumpTo":"saber2_9"}] | — | Second blade color of appearance 9. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
saber2color_10 | — | float | mb2 | BladeColor True | — | — | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"saber2_10","Empty":true},"Message":"No second saber, so this color is not used.","JumpTo":"saber2_10"}] | — | Second blade color of appearance 10. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
saber2color_11 | — | float | mb2 | BladeColor True | — | — | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"saber2_11","Empty":true},"Message":"No second saber, so this color is not used.","JumpTo":"saber2_11"}] | — | Second blade color of appearance 11. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
saber2color_12 | — | float | mb2 | BladeColor True | — | — | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"saber2_12","Empty":true},"Message":"No second saber, so this color is not used.","JumpTo":"saber2_12"}] | — | Second blade color of appearance 12. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
saber2color_13 | — | float | mb2 | BladeColor True | — | — | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"saber2_13","Empty":true},"Message":"No second saber, so this color is not used.","JumpTo":"saber2_13"}] | — | Second blade color of appearance 13. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
saber2color_14 | — | float | mb2 | BladeColor True | — | — | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"saber2_14","Empty":true},"Message":"No second saber, so this color is not used.","JumpTo":"saber2_14"}] | — | Second blade color of appearance 14. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
saber2color_15 | — | float | mb2 | BladeColor True | — | — | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"saber2_15","Empty":true},"Message":"No second saber, so this color is not used.","JumpTo":"saber2_15"}] | — | Second blade color of appearance 15. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
saber2color_16 | — | float | mb2 | BladeColor True | — | — | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"saber2_16","Empty":true},"Message":"No second saber, so this color is not used.","JumpTo":"saber2_16"}] | — | Second blade color of appearance 16. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
saber2color_17 | — | float | mb2 | BladeColor True | — | — | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"saber2_17","Empty":true},"Message":"No second saber, so this color is not used.","JumpTo":"saber2_17"}] | — | Second blade color of appearance 17. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
saber2color_18 | — | float | mb2 | BladeColor True | — | — | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"saber2_18","Empty":true},"Message":"No second saber, so this color is not used.","JumpTo":"saber2_18"}] | — | Second blade color of appearance 18. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
saber2color_19 | — | float | mb2 | BladeColor True | — | — | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"saber2_19","Empty":true},"Message":"No second saber, so this color is not used.","JumpTo":"saber2_19"}] | — | Second blade color of appearance 19. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
saber2color_20 | — | float | mb2 | BladeColor True | — | — | Relations [{"When":{"Field":"","NotEmpty":true},"AndWhen":{"Field":"saber2_20","Empty":true},"Message":"No second saber, so this color is not used.","JumpTo":"saber2_20"}] | — | Second blade color of appearance 20. A whole number selects one of the fixed blade colors. A value with a decimal point, such as 0.6, sets the hue from 0 to 1.
saberstyle_1 | — | enumFlags | mb2 | — | — | [saber_styles](../../Templates/enums/saber_styles.json) | — | — | Styles available with appearance 1.
saberstyle_2 | — | enumFlags | mb2 | — | — | [saber_styles](../../Templates/enums/saber_styles.json) | — | — | Styles available with appearance 2.
saberstyle_3 | — | enumFlags | mb2 | — | — | [saber_styles](../../Templates/enums/saber_styles.json) | — | — | Styles available with appearance 3.
saberstyle_4 | — | enumFlags | mb2 | — | — | [saber_styles](../../Templates/enums/saber_styles.json) | — | — | Styles available with appearance 4.
saberstyle_5 | — | enumFlags | mb2 | — | — | [saber_styles](../../Templates/enums/saber_styles.json) | — | — | Styles available with appearance 5.
saberstyle_6 | — | enumFlags | mb2 | — | — | [saber_styles](../../Templates/enums/saber_styles.json) | — | — | Styles available with appearance 6.
saberstyle_7 | — | enumFlags | mb2 | — | — | [saber_styles](../../Templates/enums/saber_styles.json) | — | — | Styles available with appearance 7.
saberstyle_8 | — | enumFlags | mb2 | — | — | [saber_styles](../../Templates/enums/saber_styles.json) | — | — | Styles available with appearance 8.
saberstyle_9 | — | enumFlags | mb2 | — | — | [saber_styles](../../Templates/enums/saber_styles.json) | — | — | Styles available with appearance 9.
saberstyle_10 | — | enumFlags | mb2 | — | — | [saber_styles](../../Templates/enums/saber_styles.json) | — | — | Styles available with appearance 10.
saberstyle_11 | — | enumFlags | mb2 | — | — | [saber_styles](../../Templates/enums/saber_styles.json) | — | — | Styles available with appearance 11.
saberstyle_12 | — | enumFlags | mb2 | — | — | [saber_styles](../../Templates/enums/saber_styles.json) | — | — | Styles available with appearance 12.
saberstyle_13 | — | enumFlags | mb2 | — | — | [saber_styles](../../Templates/enums/saber_styles.json) | — | — | Styles available with appearance 13.
saberstyle_14 | — | enumFlags | mb2 | — | — | [saber_styles](../../Templates/enums/saber_styles.json) | — | — | Styles available with appearance 14.
saberstyle_15 | — | enumFlags | mb2 | — | — | [saber_styles](../../Templates/enums/saber_styles.json) | — | — | Styles available with appearance 15.
saberstyle_16 | — | enumFlags | mb2 | — | — | [saber_styles](../../Templates/enums/saber_styles.json) | — | — | Styles available with appearance 16.
saberstyle_17 | — | enumFlags | mb2 | — | — | [saber_styles](../../Templates/enums/saber_styles.json) | — | — | Styles available with appearance 17.
saberstyle_18 | — | enumFlags | mb2 | — | — | [saber_styles](../../Templates/enums/saber_styles.json) | — | — | Styles available with appearance 18.
saberstyle_19 | — | enumFlags | mb2 | — | — | [saber_styles](../../Templates/enums/saber_styles.json) | — | — | Styles available with appearance 19.
saberstyle_20 | — | enumFlags | mb2 | — | — | [saber_styles](../../Templates/enums/saber_styles.json) | — | — | Styles available with appearance 20.
WP_StunBatonFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_STUN_BATON.
WP_MeleeFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_MELEE.
WP_SaberFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_SABER.
WP_WelderFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_WELDER.
WP_BlasterPistolFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_BRYAR_PISTOL, also named WP_BLASTER_PISTOL.
WP_ClonePistolFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_CLONE_PISTOL.
WP_MandoPistolFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_MANDO_PISTOL.
WP_HeavyPistolFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_HEAVY_PISTOL.
WP_BryarOldFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_BRYAR_OLD.
WP_BlasterFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_BLASTER.
WP_DCCarbineFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_DC_CARBINE.
WP_CR2Flags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_CR2.
WP_E22Flags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_E_22.
WP_DLT19Flags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_DLT19.
WP_BowcasterFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_BOWCASTER.
WP_RepeaterFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_REPEATER.
WP_CloneRifleFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_CLONE_RIFLE.
WP_T21Flags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_T21.
WP_SBDFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_SBD.
WP_ThrowerFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_THROWER.
WP_MinigunFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_MINIGUN.
WP_DEMP2Flags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_DEMP2.
WP_TradBowcasterFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_TRAD_BOWCASTER.
WP_FA3Flags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_FA3_FLECHETTE.
WP_CR1Flags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_CR1_BLAST.
WP_ConcussionFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_CONCUSSION.
WP_ShotgunFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_SHOTGUN.
WP_FlechetteFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_FLECHETTE.
WP_A280Flags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_A280.
WP_DLT20AFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_DLT20A.
WP_M5Flags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_M5.
WP_EE3Flags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_EE3.
WP_EE4Flags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_EE4.
WP_RocketLauncherFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_ROCKET_LAUNCHER.
WP_PLX1Flags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_PLX1.
WP_EqualizerFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_EQUALIZER.
WP_MIRVFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_MIRV.
WP_MGLFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_MGL.
WP_UGLFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_UGL. Launched grenades use these instead of the flags of the grenade type.
WP_ImpactNadeFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_IMPACT_NADE.
WP_RockNadeFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_ROCK_NADE.
WP_FragNadeFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_FRAG_NADE.
WP_ConcNadeFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_CONC_NADE.
WP_RealTDFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_REAL_TD.
WP_ThermalFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_THERMAL.
WP_FireNadeFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_FIRE_NADE.
WP_PulseNadeFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_PULSE_NADE.
WP_GasNadeFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_GAS_NADE.
WP_SonicNadeFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_SONIC_NADE.
WP_CryoNadeFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_CRYO_NADE.
WP_GlopNadeFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_GLOP_NADE.
WP_FlashNadeFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_FLASH_NADE.
WP_SmokeNadeFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_SMOKE_NADE.
WP_BactaBombFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_BACTA_BOMB.
WP_AdhesiveNadeFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_ADHESIVE_NADE.
WP_ProtonNadeFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_PROTON_NADE.
WP_TripMineFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_TRIP_MINE.
WP_DetPackFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_DET_PACK.
WP_DisruptorFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_DISRUPTOR.
WP_WeldPulseFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_WELD_PULSE.
WP_WeldBeamFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_WELD_BEAM.
WP_AmbanFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_AMBAN.
WP_ProjFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_PROJ.
WP_CyclerFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for WP_CYCLER.
AB_WLaserFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for the wrist laser. Flags that act on the held weapon, such as HELD_SPEED and HELD_ALTRELOAD, have no effect here.
AB_WBirdsFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for whistling birds. Flags that act on the held weapon, such as HELD_SPEED and HELD_ALTRELOAD, have no effect here.
AB_RocketFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for the Mandalorian jetpack rocket. Flags that act on the held weapon, such as HELD_SPEED and HELD_ALTRELOAD, have no effect here.
AB_TDartFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for tracking darts. Flags that act on the held weapon, such as HELD_SPEED and HELD_ALTRELOAD, have no effect here.
AB_PDartFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for poison darts. Flags that act on the held weapon, such as HELD_SPEED and HELD_ALTRELOAD, have no effect here.
AB_FLightningFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for Force Lightning. Flags that act on the held weapon, such as HELD_SPEED and HELD_ALTRELOAD, have no effect here.
AB_GHookFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for the grappling hook. Flags that act on the held weapon, such as HELD_SPEED and HELD_ALTRELOAD, have no effect here.
AB_FRepulseFlags | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | Flags for Force Repulse. Flags that act on the held weapon, such as HELD_SPEED and HELD_ALTRELOAD, have no effect here.
special1 | — | enum | mb2 | — | — | [class_specials](../../Templates/enums/class_specials.json) | — | — | Action on class special 1. Leave it out to use the default of the base class.
special2 | — | enum | mb2 | — | — | [class_specials](../../Templates/enums/class_specials.json) | — | — | Action on class special 2. Leave it out to use the default of the base class.
special3 | — | enum | mb2 | — | — | [class_specials](../../Templates/enums/class_specials.json) | — | — | Action on class special 3. Leave it out to use the default of the base class.
special4 | — | enum | mb2 | — | — | [class_specials](../../Templates/enums/class_specials.json) | — | — | Action on class special 4. Leave it out to use the default of the base class.
meleeSpecial1 | — | enum | mb2 | — | — | [class_specials](../../Templates/enums/class_specials.json) | — | — | Action on class special 1 while fighting bare-handed. Leave it out to use the default of the base class.
meleeSpecial2 | — | enum | mb2 | — | — | [class_specials](../../Templates/enums/class_specials.json) | — | — | Action on class special 2 while fighting bare-handed. Leave it out to use the default of the base class.
meleeSpecial3 | — | enum | mb2 | — | — | [class_specials](../../Templates/enums/class_specials.json) | — | — | Action on class special 3 while fighting bare-handed. Leave it out to use the default of the base class.
meleeSpecial4 | — | enum | mb2 | — | — | [class_specials](../../Templates/enums/class_specials.json) | — | — | Action on class special 4 while fighting bare-handed. Leave it out to use the default of the base class.
special1HUD | — | enum | mb2 | — | — | [special_hud](../../Templates/enums/special_hud.json) | — | — | Built-in HUD icon for class special 1. It takes a name from the list, not an image path.
special2HUD | — | enum | mb2 | — | — | [special_hud](../../Templates/enums/special_hud.json) | — | — | Built-in HUD icon for class special 2. It takes a name from the list, not an image path.
maxhealth | — | int | mb2 | Min 0 | — | — | — | — | The default is 100.
starthealth | — | int | mb2 | Min -1 | — | — | — | — | Health at spawn. -1, the default, starts with full health.
maxarmor | — | int | mb2 | Min 0 | — | — | — | — | The default is 0.
startarmor | — | int | mb2 | Min -1 | — | — | — | — | Armor at spawn. -1, the default, starts with full armor.
speed | — | float | mb2 | — | — | — | — | — | Scales movement speed. The default is 1.
baseSpeed | — | int | mb2 | — | — | — | — | — | Replaces the movement speed before multipliers. 0 keeps the normal value.
damageGiven | — | float | mb2 | — | — | — | — | — | Multiplier for damage the class deals. 0 deals no damage.
damageTaken | — | float | mb2 | — | — | — | — | — | Multiplier for damage the class receives. Lower values make it tougher.
knockbackGiven | — | float | mb2 | — | — | — | — | — | Multiplier for how far targets are pushed.
knockbackTaken | — | float | mb2 | — | — | — | — | — | Multiplier for how far the class is pushed.
rateOfFire | — | float | mb2 | — | — | — | — | — | Multiplier for the time between shots. Lower values shoot faster.
rateOfFire_Melee | — | float | mb2 | — | — | — | — | — | Multiplier for the time between melee attacks. Lower values attack faster.
skillTimerMod | — | float | mb2 | — | — | — | — | — | Multiplier for skill cooldowns. Lower values recharge faster.
hackRate | — | float | mb2 | — | — | — | — | — | Multiplier for hacking time. Lower values finish faster.
APmultiplier | — | float | mb2 | — | — | — | — | — | Multiplier for the block points that saber hits drain.
BPmultiplier | — | float | mb2 | — | — | — | — | — | Multiplier for the strength of saber blocks. 0 removes block points and their recovery.
ASmultiplier | — | float | mb2 | — | — | — | — | — | Multiplier for the speed of saber swings.
CSmultiplier | — | float | mb2 | — | — | — | — | — | Multiplier for how often a swing can hit a block. Set it at least as high as Saber Swing Speed.
FPmultiplier | — | float | mb2 | — | — | — | — | — | The game stores this value but R22.7 never uses it. Set Force Pool instead.
meleeMoves | — | enumFlags | mb2 | — | — | [melee_moves](../../Templates/enums/melee_moves.json) | — | — | Hand-to-hand moves the class can use.
meleeknockback | — | float | mb2 | — | — | — | — | — | Extra multiplier for melee attacks. 0, the default, leaves them unchanged.
meleeknockback_flat | — | float | mb2 | — | — | — | — | — | Knockback used for melee hits instead of the normal amount. 0, the default, keeps the normal amount.
meleeknockback_mult | — | float | mb2 | — | — | — | — | — | Scales melee knockback after the other two settings. The default is 1.
healthRegenAmount | — | int | mb2 | — | — | — | — | — | Amount of health restored each time.
healthRegenRate | — | int | mb2 | — | — | — | — | — | Milliseconds between two steps. 0 turns this regeneration off.
healthRegenCap | — | int | mb2 | — | — | — | — | — | Regeneration starts below this value. 0 uses the maximum.
armourRegenAmount | — | int | mb2 | — | — | — | — | — | Amount of armor restored each time.
armourRegenRate | — | int | mb2 | — | — | — | — | — | Milliseconds between two steps. 0 turns this regeneration off.
armourRegenCap | — | int | mb2 | — | — | — | — | — | Regeneration starts below this value. 0 uses the maximum.
resourceRegenAmount | — | int | mb2 | — | — | — | — | — | Amount of the class resource restored each time.
resourceRegenRate | — | int | mb2 | — | — | — | — | — | Milliseconds between two steps. 0 turns this regeneration off.
resourceRegenCap | — | int | mb2 | — | — | — | — | — | Regeneration starts below this value. 0 uses the maximum.
blockRegenAmount | — | int | mb2 | — | — | — | — | — | Amount of block points restored each time.
blockRegenRate | — | int | mb2 | — | — | — | — | — | Milliseconds between two steps. 0 turns this regeneration off.
blockRegenCap | — | int | mb2 | — | — | — | — | — | Regeneration starts below this value. 0 uses the maximum.
rankHealth | — | string | mb2 | WholeNumbers True, NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"maxhealth","FallsBackTo":"maxhealth"}] | — | Three whole numbers separated by commas, one for each attribute rank. A missing value falls back to Maximum Health.
rankArmor | — | string | mb2 | WholeNumbers True, NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"maxarmor","FallsBackTo":"maxarmor"}] | — | Three whole numbers separated by commas, one for each attribute rank. A missing value falls back to Maximum Armor.
rankForcePool | — | string | mb2 | WholeNumbers True, NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"forcepool","FallsBackTo":"forcepool"}] | — | Three whole numbers separated by commas, one for each attribute rank. A missing value falls back to Force Pool.
rankForceRegen | — | string | mb2 | NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"forceregen","FallsBackTo":"forceregen"}] | — | Three numbers separated by commas, one for each attribute rank. A missing value falls back to Force Regeneration.
rankBaseSpeed | — | string | mb2 | WholeNumbers True, NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"baseSpeed","FallsBackTo":"baseSpeed"}] | — | Three whole numbers separated by commas, one for each attribute rank. A missing value falls back to Base Speed.
rankModelScale | — | string | mb2 | NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"modelscale","FallsBackTo":"modelscale"}] | — | Three numbers separated by commas, one for each attribute rank. A missing value falls back to Model Scale.
rankDmgGiven | — | string | mb2 | NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"damageGiven","FallsBackTo":"damageGiven"}] | — | Three numbers separated by commas, one for each attribute rank. A missing value falls back to Damage Dealt.
rankDmgTaken | — | string | mb2 | NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"damageTaken","FallsBackTo":"damageTaken"}] | — | Three numbers separated by commas, one for each attribute rank. A missing value falls back to Damage Received.
rankKbGiven | — | string | mb2 | NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"knockbackGiven","FallsBackTo":"knockbackGiven"}] | — | Three numbers separated by commas, one for each attribute rank. A missing value falls back to Knockback Dealt.
rankKbTaken | — | string | mb2 | NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"knockbackTaken","FallsBackTo":"knockbackTaken"}] | — | Three numbers separated by commas, one for each attribute rank. A missing value falls back to Knockback Received.
rankROF | — | string | mb2 | NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"rateOfFire","FallsBackTo":"rateOfFire"}] | — | Three numbers separated by commas, one for each attribute rank. A missing value falls back to Ranged Attack Delay.
rankROFMelee | — | string | mb2 | NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"rateOfFire_Melee","FallsBackTo":"rateOfFire_Melee"}] | — | Three numbers separated by commas, one for each attribute rank. A missing value falls back to Melee Attack Delay.
rankSTM | — | string | mb2 | NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"skillTimerMod","FallsBackTo":"skillTimerMod"}] | — | Three numbers separated by commas, one for each attribute rank. A missing value falls back to Skill Cooldown.
rankHack | — | string | mb2 | NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"hackRate","FallsBackTo":"hackRate"}] | — | Three numbers separated by commas, one for each attribute rank. A missing value falls back to Hacking Time.
rankAP | — | string | mb2 | NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"APmultiplier","FallsBackTo":"APmultiplier"}] | — | Three numbers separated by commas, one for each attribute rank. A missing value falls back to Saber Attack Power.
rankBP | — | string | mb2 | NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"BPmultiplier","FallsBackTo":"BPmultiplier"}] | — | Three numbers separated by commas, one for each attribute rank. A missing value falls back to Saber Defense.
rankAS | — | string | mb2 | NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"ASmultiplier","FallsBackTo":"ASmultiplier"}] | — | Three numbers separated by commas, one for each attribute rank. A missing value falls back to Saber Swing Speed.
rankCS | — | string | mb2 | NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"CSmultiplier","FallsBackTo":"CSmultiplier"}] | — | Three numbers separated by commas, one for each attribute rank. A missing value falls back to Saber Chain Speed.
rankFP | — | string | mb2 | NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"FPmultiplier","FallsBackTo":"FPmultiplier"}] | — | Three numbers separated by commas, one for each attribute rank. A missing value falls back to Force Point Multiplier.
rankSaberDamage | — | string | mb2 | WholeNumbers True, NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"saberDamage","FallsBackTo":"saberDamage"}] | — | Three whole numbers separated by commas, one for each attribute rank. A missing value falls back to Swing Damage.
rankSaberThrowDamage | — | string | mb2 | WholeNumbers True, NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"saberThrowDamage","FallsBackTo":"saberThrowDamage"}] | — | Three whole numbers separated by commas, one for each attribute rank. A missing value falls back to Throw Damage.
rankSaberSpecialDamage | — | string | mb2 | NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"saberSpecialDamage","FallsBackTo":"saberSpecialDamage"}] | — | Three numbers separated by commas, one for each attribute rank. A missing value falls back to Special Attack Damage.
rankSaberMaxChain | — | string | mb2 | WholeNumbers True, NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"saberMaxChain","FallsBackTo":"saberMaxChain"}] | — | Three whole numbers separated by commas, one for each attribute rank. A missing value falls back to Longest Swing Chain.
rankHealthRegenAmount | — | string | mb2 | WholeNumbers True, NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"healthRegenAmount","FallsBackTo":"healthRegenAmount"}] | — | Three whole numbers separated by commas, one for each attribute rank. A missing value falls back to Health Regeneration Amount.
rankHealthRegenRate | — | string | mb2 | WholeNumbers True, NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"healthRegenRate","FallsBackTo":"healthRegenRate"}] | — | Three whole numbers separated by commas, one for each attribute rank. A missing value falls back to Health Regeneration Interval.
rankHealthRegenCap | — | string | mb2 | WholeNumbers True, NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"healthRegenCap","FallsBackTo":"healthRegenCap"}] | — | Three whole numbers separated by commas, one for each attribute rank. A missing value falls back to Health Regeneration Threshold.
rankArmourRegenAmount | — | string | mb2 | WholeNumbers True, NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"armourRegenAmount","FallsBackTo":"armourRegenAmount"}] | — | Three whole numbers separated by commas, one for each attribute rank. A missing value falls back to Armor Regeneration Amount.
rankArmourRegenRate | — | string | mb2 | WholeNumbers True, NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"armourRegenRate","FallsBackTo":"armourRegenRate"}] | — | Three whole numbers separated by commas, one for each attribute rank. A missing value falls back to Armor Regeneration Interval.
rankArmourRegenCap | — | string | mb2 | WholeNumbers True, NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"armourRegenCap","FallsBackTo":"armourRegenCap"}] | — | Three whole numbers separated by commas, one for each attribute rank. A missing value falls back to Armor Regeneration Threshold.
rankResourceRegenAmount | — | string | mb2 | WholeNumbers True, NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"resourceRegenAmount","FallsBackTo":"resourceRegenAmount"}] | — | Three whole numbers separated by commas, one for each attribute rank. A missing value falls back to Resource Regeneration Amount.
rankResourceRegenRate | — | string | mb2 | WholeNumbers True, NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"resourceRegenRate","FallsBackTo":"resourceRegenRate"}] | — | Three whole numbers separated by commas, one for each attribute rank. A missing value falls back to Resource Regeneration Interval.
rankResourceRegenCap | — | string | mb2 | WholeNumbers True, NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"resourceRegenCap","FallsBackTo":"resourceRegenCap"}] | — | Three whole numbers separated by commas, one for each attribute rank. A missing value falls back to Resource Regeneration Threshold.
rankBlockRegenAmount | — | string | mb2 | WholeNumbers True, NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"blockRegenAmount","FallsBackTo":"blockRegenAmount"}] | — | Three whole numbers separated by commas, one for each attribute rank. A missing value falls back to Block Point Regeneration Amount.
rankBlockRegenRate | — | string | mb2 | WholeNumbers True, NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"blockRegenRate","FallsBackTo":"blockRegenRate"}] | — | Three whole numbers separated by commas, one for each attribute rank. A missing value falls back to Block Point Regeneration Interval.
rankBlockRegenCap | — | string | mb2 | WholeNumbers True, NumberListCount 3, NumberListSeparator ,, NumberListAllowOmitted True | — | — | Relations [{"When":{"Field":""},"Message":"","JumpTo":"blockRegenCap","FallsBackTo":"blockRegenCap"}] | — | Three whole numbers separated by commas, one for each attribute rank. A missing value falls back to Block Point Regeneration Threshold.
isCustomBuild | — | bool | mb2 | — | — | — | — | — | Lets players spend points on the skills listed below.
mbPoints | — | int | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Points each player gets for this class.
hasCustomSpec | — | int | mb2 | Min 0, Max 3 | — | — | — | — | Number of skill pages, up to 3. Each page holds 15 skill slots. 0 uses one page without a name.
isOnlyOneSpec | — | bool | mb2 | — | — | — | VisibleWhen {"Field":"hasCustomSpec","OneOf":["1","2","3"]} | — | Players can only buy skills of the page that is open. Switching pages clears their choices.
defaultSpec | — | int | mb2 | Min 0, Max 3 | — | — | VisibleWhen {"Field":"hasCustomSpec","OneOf":["1","2","3"]} | — | Page that is open first. 2 and 3 open that page, any other value opens page 1.
customSpecName_1 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"hasCustomSpec","OneOf":["1","2","3"]} | — | Title of page 1.
customSpecName_2 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"hasCustomSpec","OneOf":["1","2","3"]} | — | Title of page 2.
customSpecName_3 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"hasCustomSpec","OneOf":["1","2","3"]} | — | Title of page 3.
customSpecIcon_1 | — | shaderRef | mb2 | — | — | — | VisibleWhen {"Field":"hasCustomSpec","OneOf":["1","2","3"]} | — | Picture of page 1.
customSpecIcon_2 | — | shaderRef | mb2 | — | — | — | VisibleWhen {"Field":"hasCustomSpec","OneOf":["1","2","3"]} | — | Picture of page 2.
customSpecIcon_3 | — | shaderRef | mb2 | — | — | — | VisibleWhen {"Field":"hasCustomSpec","OneOf":["1","2","3"]} | — | Picture of page 3.
customSpecDesc_1 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"hasCustomSpec","OneOf":["1","2","3"]} | — | Text shown for page 1.
customSpecDesc_2 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"hasCustomSpec","OneOf":["1","2","3"]} | — | Text shown for page 2.
customSpecDesc_3 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"hasCustomSpec","OneOf":["1","2","3"]} | — | Text shown for page 3.
c_att_exclusive | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Groups of slot numbers of which a player can pick only one. Put commas inside a group and &#124; between groups, such as 3,4&#124;7,8,9. The game reads 8 groups with up to 8 slots each.
c_att_0 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 0 Costs. This line wins over the four separate fields of slot 0. Title and costs are required.
c_att_1 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 1 Costs. This line wins over the four separate fields of slot 1. Title and costs are required.
c_att_2 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 2 Costs. This line wins over the four separate fields of slot 2. Title and costs are required.
c_att_3 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 3 Costs. This line wins over the four separate fields of slot 3. Title and costs are required.
c_att_4 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 4 Costs. This line wins over the four separate fields of slot 4. Title and costs are required.
c_att_5 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 5 Costs. This line wins over the four separate fields of slot 5. Title and costs are required.
c_att_6 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 6 Costs. This line wins over the four separate fields of slot 6. Title and costs are required.
c_att_7 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 7 Costs. This line wins over the four separate fields of slot 7. Title and costs are required.
c_att_8 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 8 Costs. This line wins over the four separate fields of slot 8. Title and costs are required.
c_att_9 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 9 Costs. This line wins over the four separate fields of slot 9. Title and costs are required.
c_att_10 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 10 Costs. This line wins over the four separate fields of slot 10. Title and costs are required.
c_att_11 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 11 Costs. This line wins over the four separate fields of slot 11. Title and costs are required.
c_att_12 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 12 Costs. This line wins over the four separate fields of slot 12. Title and costs are required.
c_att_13 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 13 Costs. This line wins over the four separate fields of slot 13. Title and costs are required.
c_att_14 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 14 Costs. This line wins over the four separate fields of slot 14. Title and costs are required.
c_att_15 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 15 Costs. This line wins over the four separate fields of slot 15. Title and costs are required.
c_att_16 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 16 Costs. This line wins over the four separate fields of slot 16. Title and costs are required.
c_att_17 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 17 Costs. This line wins over the four separate fields of slot 17. Title and costs are required.
c_att_18 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 18 Costs. This line wins over the four separate fields of slot 18. Title and costs are required.
c_att_19 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 19 Costs. This line wins over the four separate fields of slot 19. Title and costs are required.
c_att_20 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 20 Costs. This line wins over the four separate fields of slot 20. Title and costs are required.
c_att_21 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 21 Costs. This line wins over the four separate fields of slot 21. Title and costs are required.
c_att_22 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 22 Costs. This line wins over the four separate fields of slot 22. Title and costs are required.
c_att_23 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 23 Costs. This line wins over the four separate fields of slot 23. Title and costs are required.
c_att_24 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 24 Costs. This line wins over the four separate fields of slot 24. Title and costs are required.
c_att_25 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 25 Costs. This line wins over the four separate fields of slot 25. Title and costs are required.
c_att_26 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 26 Costs. This line wins over the four separate fields of slot 26. Title and costs are required.
c_att_27 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 27 Costs. This line wins over the four separate fields of slot 27. Title and costs are required.
c_att_28 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 28 Costs. This line wins over the four separate fields of slot 28. Title and costs are required.
c_att_29 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 29 Costs. This line wins over the four separate fields of slot 29. Title and costs are required.
c_att_30 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 30 Costs. This line wins over the four separate fields of slot 30. Title and costs are required.
c_att_31 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 31 Costs. This line wins over the four separate fields of slot 31. Title and costs are required.
c_att_32 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 32 Costs. This line wins over the four separate fields of slot 32. Title and costs are required.
c_att_33 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 33 Costs. This line wins over the four separate fields of slot 33. Title and costs are required.
c_att_34 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 34 Costs. This line wins over the four separate fields of slot 34. Title and costs are required.
c_att_35 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 35 Costs. This line wins over the four separate fields of slot 35. Title and costs are required.
c_att_36 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 36 Costs. This line wins over the four separate fields of slot 36. Title and costs are required.
c_att_37 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 37 Costs. This line wins over the four separate fields of slot 37. Title and costs are required.
c_att_38 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 38 Costs. This line wins over the four separate fields of slot 38. Title and costs are required.
c_att_39 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 39 Costs. This line wins over the four separate fields of slot 39. Title and costs are required.
c_att_40 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 40 Costs. This line wins over the four separate fields of slot 40. Title and costs are required.
c_att_41 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 41 Costs. This line wins over the four separate fields of slot 41. Title and costs are required.
c_att_42 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 42 Costs. This line wins over the four separate fields of slot 42. Title and costs are required.
c_att_43 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 43 Costs. This line wins over the four separate fields of slot 43. Title and costs are required.
c_att_44 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | The whole skill in one line: attribute&#124;title&#124;costs&#124;description. Costs work as in Skill 44 Costs. This line wins over the four separate fields of slot 44. Title and costs are required.
c_att_skill_0 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 0 upgrades. A slot with an attribute also needs costs.
c_att_skill_1 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 1 upgrades. A slot with an attribute also needs costs.
c_att_skill_2 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 2 upgrades. A slot with an attribute also needs costs.
c_att_skill_3 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 3 upgrades. A slot with an attribute also needs costs.
c_att_skill_4 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 4 upgrades. A slot with an attribute also needs costs.
c_att_skill_5 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 5 upgrades. A slot with an attribute also needs costs.
c_att_skill_6 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 6 upgrades. A slot with an attribute also needs costs.
c_att_skill_7 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 7 upgrades. A slot with an attribute also needs costs.
c_att_skill_8 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 8 upgrades. A slot with an attribute also needs costs.
c_att_skill_9 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 9 upgrades. A slot with an attribute also needs costs.
c_att_skill_10 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 10 upgrades. A slot with an attribute also needs costs.
c_att_skill_11 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 11 upgrades. A slot with an attribute also needs costs.
c_att_skill_12 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 12 upgrades. A slot with an attribute also needs costs.
c_att_skill_13 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 13 upgrades. A slot with an attribute also needs costs.
c_att_skill_14 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 14 upgrades. A slot with an attribute also needs costs.
c_att_skill_15 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 15 upgrades. A slot with an attribute also needs costs.
c_att_skill_16 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 16 upgrades. A slot with an attribute also needs costs.
c_att_skill_17 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 17 upgrades. A slot with an attribute also needs costs.
c_att_skill_18 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 18 upgrades. A slot with an attribute also needs costs.
c_att_skill_19 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 19 upgrades. A slot with an attribute also needs costs.
c_att_skill_20 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 20 upgrades. A slot with an attribute also needs costs.
c_att_skill_21 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 21 upgrades. A slot with an attribute also needs costs.
c_att_skill_22 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 22 upgrades. A slot with an attribute also needs costs.
c_att_skill_23 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 23 upgrades. A slot with an attribute also needs costs.
c_att_skill_24 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 24 upgrades. A slot with an attribute also needs costs.
c_att_skill_25 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 25 upgrades. A slot with an attribute also needs costs.
c_att_skill_26 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 26 upgrades. A slot with an attribute also needs costs.
c_att_skill_27 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 27 upgrades. A slot with an attribute also needs costs.
c_att_skill_28 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 28 upgrades. A slot with an attribute also needs costs.
c_att_skill_29 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 29 upgrades. A slot with an attribute also needs costs.
c_att_skill_30 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 30 upgrades. A slot with an attribute also needs costs.
c_att_skill_31 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 31 upgrades. A slot with an attribute also needs costs.
c_att_skill_32 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 32 upgrades. A slot with an attribute also needs costs.
c_att_skill_33 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 33 upgrades. A slot with an attribute also needs costs.
c_att_skill_34 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 34 upgrades. A slot with an attribute also needs costs.
c_att_skill_35 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 35 upgrades. A slot with an attribute also needs costs.
c_att_skill_36 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 36 upgrades. A slot with an attribute also needs costs.
c_att_skill_37 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 37 upgrades. A slot with an attribute also needs costs.
c_att_skill_38 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 38 upgrades. A slot with an attribute also needs costs.
c_att_skill_39 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 39 upgrades. A slot with an attribute also needs costs.
c_att_skill_40 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 40 upgrades. A slot with an attribute also needs costs.
c_att_skill_41 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 41 upgrades. A slot with an attribute also needs costs.
c_att_skill_42 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 42 upgrades. A slot with an attribute also needs costs.
c_att_skill_43 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 43 upgrades. A slot with an attribute also needs costs.
c_att_skill_44 | — | string | mb2 | — | — | [attributes](../../Templates/enums/attributes.json), StandaloneValues [{"Value":"MB_ATT_INVALID","Label":"None"}] | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Attribute that slot 44 upgrades. A slot with an attribute also needs costs.
c_att_names_0 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 0.
c_att_names_1 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 1.
c_att_names_2 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 2.
c_att_names_3 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 3.
c_att_names_4 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 4.
c_att_names_5 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 5.
c_att_names_6 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 6.
c_att_names_7 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 7.
c_att_names_8 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 8.
c_att_names_9 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 9.
c_att_names_10 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 10.
c_att_names_11 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 11.
c_att_names_12 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 12.
c_att_names_13 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 13.
c_att_names_14 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 14.
c_att_names_15 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 15.
c_att_names_16 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 16.
c_att_names_17 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 17.
c_att_names_18 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 18.
c_att_names_19 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 19.
c_att_names_20 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 20.
c_att_names_21 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 21.
c_att_names_22 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 22.
c_att_names_23 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 23.
c_att_names_24 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 24.
c_att_names_25 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 25.
c_att_names_26 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 26.
c_att_names_27 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 27.
c_att_names_28 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 28.
c_att_names_29 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 29.
c_att_names_30 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 30.
c_att_names_31 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 31.
c_att_names_32 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 32.
c_att_names_33 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 33.
c_att_names_34 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 34.
c_att_names_35 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 35.
c_att_names_36 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 36.
c_att_names_37 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 37.
c_att_names_38 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 38.
c_att_names_39 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 39.
c_att_names_40 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 40.
c_att_names_41 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 41.
c_att_names_42 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 42.
c_att_names_43 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 43.
c_att_names_44 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Title that players see for slot 44.
c_att_ranks_0 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_1 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_2 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_3 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_4 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_5 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_6 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_7 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_8 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_9 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_10 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_11 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_12 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_13 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_14 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_15 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_16 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_17 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_18 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_19 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_20 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_21 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_22 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_23 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_24 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_25 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_26 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_27 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_28 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_29 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_30 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_31 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_32 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_33 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_34 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_35 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_36 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_37 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_38 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_39 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_40 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_41 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_42 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_43 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_ranks_44 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Point cost of each rank, up to three whole numbers separated by commas. 0 is free and -1 is a rank the class already owns.
c_att_descs_0 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 0.
c_att_descs_1 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 1.
c_att_descs_2 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 2.
c_att_descs_3 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 3.
c_att_descs_4 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 4.
c_att_descs_5 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 5.
c_att_descs_6 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 6.
c_att_descs_7 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 7.
c_att_descs_8 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 8.
c_att_descs_9 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 9.
c_att_descs_10 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 10.
c_att_descs_11 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 11.
c_att_descs_12 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 12.
c_att_descs_13 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 13.
c_att_descs_14 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 14.
c_att_descs_15 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 15.
c_att_descs_16 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 16.
c_att_descs_17 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 17.
c_att_descs_18 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 18.
c_att_descs_19 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 19.
c_att_descs_20 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 20.
c_att_descs_21 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 21.
c_att_descs_22 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 22.
c_att_descs_23 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 23.
c_att_descs_24 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 24.
c_att_descs_25 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 25.
c_att_descs_26 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 26.
c_att_descs_27 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 27.
c_att_descs_28 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 28.
c_att_descs_29 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 29.
c_att_descs_30 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 30.
c_att_descs_31 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 31.
c_att_descs_32 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 32.
c_att_descs_33 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 33.
c_att_descs_34 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 34.
c_att_descs_35 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 35.
c_att_descs_36 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 36.
c_att_descs_37 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 37.
c_att_descs_38 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 38.
c_att_descs_39 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 39.
c_att_descs_40 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 40.
c_att_descs_41 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 41.
c_att_descs_42 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 42.
c_att_descs_43 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 43.
c_att_descs_44 | — | string | mb2 | — | — | — | VisibleWhen {"Field":"isCustomBuild","Equals":"1"} | — | Text that players see for slot 44.
classNumberLimit | — | int | mb2 | — | — | — | — | — | Number of players on the team who can use this class at once. 0, the default, sets no limit.
extralives | — | int | mb2 | — | — | — | — | — | Lives in addition to the first one.
respawnWait | — | int | mb2 | — | — | — | — | — | Milliseconds before a dead player respawns, shown as a countdown. Only used in Full Authentic and Legends while the player has extra lives and the server's new respawn mode is off. 0 uses the normal delay.
respawnCustomTime | — | int | mb2 | — | — | — | — | — | Milliseconds before a respawn in the server's new respawn mode, on maps with capture or similar objectives. It applies in full with 16 or more players and drops to half at 8 or fewer. -1, the default, uses the built-in time for the number of extra lives.
spawnerNPC | — | fileRef | mb2 | LengthUnit bytes, WarningLength 63 | — | — | — | — | NPC created by the spawner item. The game keeps the first 63 bytes.
roundNPC | — | fileRef | mb2 | LengthUnit bytes, WarningLength 63 | — | — | — | — | NPC created by Summon and at the round spawner. The game keeps the first 63 bytes.
customveh | — | fileRef | mb2 | — | — | — | — | — | Vehicle that belongs to the class, named as in the .veh files.
runForward | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | —
runBackward | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | —
runLeft | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | —
runRight | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | —
walkForward | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | —
walkBackward | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | —
walkLeft | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | —
walkRight | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | —
crouchAnim | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | —
jumpAnim | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | —
landAnim | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | —
painAnim | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | —
deathAnim | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | —
getupAnim | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | —
getupAnimFront | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | —
getupAnimBack | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | —
getupAnimCrouch | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | —
punchAnim | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | —
kickAnim | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | Replaces the animation of every kick.
gunbashAnim | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | —
blockAnim | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | —
altFireAnim | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | —
bargeAnim | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | —
throwAnim | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | —
tauntAnim | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | —
bowAnim | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | —
meditateAnim | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | —
flourishAnim | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | —
gloatAnim | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | —
throwAnimReleaseFrame | — | int | mb2 | — | — | — | — | — | Frame of the throw animation at which the object leaves the hand. The default is 15.
bargeSoundOverride | — | soundRef | mb2 | — | — | — | — | — | —
rageSoundOverride | — | soundRef | mb2 | — | — | — | — | — | —
jetpackThrustEffect | — | effectRef | mb2 | — | — | — | — | — | —
jetpackIdleEffect | — | effectRef | mb2 | — | — | — | — | — | —
jetpackStartSound | — | soundRef | mb2 | — | — | — | — | — | —
jetpackThrustSound | — | soundRef | mb2 | — | — | — | — | — | —
jetpackIdleSound | — | soundRef | mb2 | — | — | — | — | — | —
jetpackFinishSound | — | soundRef | mb2 | — | — | — | — | — | —
jetpackJetTag | — | string | mb2 | — | — | — | — | — | Model tag that the first flame is attached to.
jetpackJetOffset | — | string | mb2 | NumberListCount 3, NumberListSeparator , | — | — | — | — | Position relative to the tag. Write three numbers with commas, such as 0, 0, 21.
jetpackJetAngles | — | string | mb2 | NumberListCount 3, NumberListSeparator , | — | — | — | — | Direction of the flame. Write three angles with commas.
jetpackJet2Tag | — | string | mb2 | — | — | — | — | — | Model tag that the second flame is attached to.
jetpackJet2Offset | — | string | mb2 | NumberListCount 3, NumberListSeparator , | — | — | — | — | Position relative to the tag. Write three numbers with commas.
jetpackJet2Angles | — | string | mb2 | NumberListCount 3, NumberListSeparator , | — | — | — | — | Direction of the flame. Write three angles with commas.
Pattern ^(WP&#124;AB)_[A-Za-z0-9_]+Flags$ | — | enumFlags | mb2 | — | — | [weapon_flags](../../Templates/enums/weapon_flags.json) | — | — | The R22.7 game does not read this key. Check the spelling, or that a newer build added it.
