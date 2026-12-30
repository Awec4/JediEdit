# vwp field reference

Repeated scalar keys use the **last** value. Numbered fields appear in template order. Block lists show their first index below.

Key | Aliases | Type | Games | Limits | Default | Enum | Conditions | Repetition | Description
---|---|---|---|---|---|---|---|---|---
name | — | string | ja, swgl, mb2 | — | — | — | — | — | Unique name of the vehicle weapon; must match the name used by .veh files and should match the filename.
projectile | — | bool | ja, swgl, mb2 | — | — | — | — | — | 0 = traceline weapon, 1 = projectile (missile entity).
hasGravity | — | bool | ja, swgl, mb2 | — | — | — | — | — | If a projectile, drops under gravity.
ionWeapon | — | bool | ja, swgl, mb2 | — | — | — | — | — | Disables ship shields and sends them out of control when hit.
saberBlockable | — | bool | ja, swgl, mb2 | — | — | — | — | — | Lightsabers can deflect this projectile.
MBSpecialWeapon | — | int | mb2 | Min 0 | — | [mb_special_weapons](../../Templates/enums/mb_special_weapons.json), NumericEnum True | — | — | MB2 special code-defined weapon behavior. Known code: 1 is the droideka shield discharge. Other numbers are kept without a warning because the list is not complete.
model | — | modelRef | ja, swgl, mb2 | — | — | — | — | — | Model used for the projectile entity.
muzzleFX | — | effectRef | ja, swgl, mb2 | — | — | — | — | — | Muzzle effect, starting from effects/.
shotFX | — | effectRef | ja, swgl, mb2 | — | — | — | — | — | Shot effect played in flight, starting from effects/.
impactFX | — | effectRef | ja, swgl, mb2 | — | — | — | — | — | Impact effect, starting from effects/.
impactFXEnhanced | — | effectRef | mb2 | — | — | — | — | — | Movie Battles II enhanced impact effect (cgame only).
g2MarkShader | — | shaderRef | ja, swgl, mb2 | — | — | — | — | — | Shader used for the Ghoul2 mark left on models hit by this projectile.
g2MarkSize | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Diameter of the Ghoul2 mark.
loopSound | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Sound looped while the projectile is in flight, starting from base/ (for example sound/vehicles/weapons/proton/loop.wav).
speed | — | float | ja, swgl, mb2 | — | — | — | — | — | Speed of the projectile or range of the traceline; some shipped files use negative values.
homing | — | float | ja, swgl, mb2 | Min 0, Max 1 | — | — | — | — | Homing strength: 0.0 = no homing, 0.5 = half toward target, 1.0 = all velocity toward target.
homingFOV | — | float | ja, swgl, mb2 | Min -1, Max 1 | — | — | — | — | Lock-on loss threshold (-1 to 1): -1 never loses the target, 0 loses it when the target gets behind the missile, 1 loses it almost immediately.
lockOnTime | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Milliseconds needed to lock on; 0 = no lock time needed.
damage | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Damage dealt by the weapon. The loader uses atoi (fractional values in shipped files are truncated), but the editor accepts decimals to preserve authored values.
splashDamage | — | int | ja, swgl, mb2 | Min 0 | — | — | Relations [{"When":{"Field":"","EqualsNumber":0},"AndWhen":{"Field":"splashRadius","GreaterThan":0},"Message":"Splash radius has no damage, so nothing explodes there.","JumpTo":"splashRadius"}] | — | Damage dealt to entities within splashRadius (linear fall-off).
splashRadius | — | float | ja, swgl, mb2 | Min 0 | — | — | Relations [{"When":{"Field":"","EqualsNumber":0},"AndWhen":{"Field":"splashDamage","GreaterThan":0},"Message":"Splash damage has no radius to explode in.","JumpTo":"splashDamage"}] | — | Radius within which splashDamage applies (linear fall-off).
ammoPerShot | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | How much ammo each shot consumes.
health | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | If non-zero, the projectile can be shot down and takes this much damage to destroy.
width | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Width of the traceline or projectile bounding box (non-rotating).
height | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Height of the traceline or projectile bounding box (non-rotating).
lifetime | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Time in milliseconds before the projectile removes itself.
explodeOnExpire | — | bool | ja, swgl, mb2 | — | — | — | — | — | Explode when lifetime expires instead of simply removing itself.
