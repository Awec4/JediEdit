# wpn field reference

Repeated scalar keys use the **last** value. Numbered fields appear in template order. Block lists show their first index below.

Key | Aliases | Type | Games | Limits | Default | Enum | Conditions | Repetition | Description
---|---|---|---|---|---|---|---|---|---
weaponclass | — | string | swgl | MaxLength 31, LengthUnit bytes, WarningLength 31, WarningPrefix weapon_ | — | — | RequiredWhen {"Field":"ammo","Empty":true}, Unique True, Leading True | — | Classname that items, NPCs and other weapons use (up to 31 bytes in the file's encoding). A stock classname changes that weapon; any other name adds a new one. It must come before the other values. The game loads names without weapon_ at the start, but items.dat cannot use them, and weapons based on the thermal detonator, trip mine or det pack get a wrong ammo name.
baseweapon | — | string | swgl | WarningLength 31 | — | [swgl_weapon_classes](../../Templates/enums/swgl_weapon_classes.json) | — | — | Weapon Class of the weapon that supplies the values left out here: a stock weapon or one from any loaded .wpn file. WP_* names do not work. If that weapon has a base weapon of its own, its inherited values are only passed on when the game loaded it before this one.
playerUsable | — | bool | swgl | — | — | — | — | — | Players can use the weapon. Taken from the base weapon when omitted.
weaponCategory | — | enum | swgl | — | — | [swgl_weapon_categories](../../Templates/enums/swgl_weapon_categories.json) | — | — | How characters hold and use the weapon (WC_*). Taken from the base weapon when omitted.
weaponBucket | — | enum | swgl | — | — | [swgl_weapon_buckets](../../Templates/enums/swgl_weapon_buckets.json) | — | — | Group in the weapon selection (WB_*). Taken from the base weapon when omitted.
weaponmodel | — | modelRef | swgl | WarningLength 63 | — | — | — | — | Weapon model. Taken from the base weapon when omitted.
weaponmodel2 | — | modelRef | swgl | WarningLength 63 | — | — | — | — | Second weapon model. The game shows it instead of the first when it is set. Taken from the base weapon when omitted.
weaponicon | — | shaderRef | swgl | WarningLength 63 | — | — | — | — | Icon in the HUD. Taken from the base weapon when omitted.
barrelcount | — | int | swgl | Min 0, Max 4 | — | — | — | — | Number of barrels on the model (0-4). 0 or no value uses the base weapon's.
scopeType | — | enum | swgl | — | — | [swgl_scope_types](../../Templates/enums/swgl_scope_types.json) | — | — | Scope of the weapon (ST_*). The scoped attacks apply while it is in use. Taken from the base weapon when omitted.
scopeMask | — | shaderRef | swgl | WarningLength 63 | — | — | — | — | Image around the scope view. Not taken from the base weapon.
scopeFullMask | — | bool | swgl | — | — | — | — | — | The mask covers the whole screen. Taken from the base weapon when omitted.
scopeInsert | — | shaderRef | swgl | WarningLength 63 | — | — | — | — | Image inside the scope view. Not taken from the base weapon.
scopeFov | — | float | swgl | — | — | — | — | — | Field of view while zoomed. 0 keeps the scope's own. Not taken from the base weapon.
ammotype | — | enum | swgl | — | — | [ammo_types](../../Templates/enums/ammo_types.json), StoreEnumIndex True | — | — | Ammo the weapon uses. The file stores its number. 0 or no value uses the base weapon's. Weapons based on the thermal detonator, trip mine or det pack get their own ammo instead.
ammolowcount | — | int | swgl | Min 0, Max 200 | — | — | — | — | Ammo left when the low ammo warning appears (0-200). 0 or no value uses the base weapon's.
selectsound | — | soundRef | swgl | WarningLength 63 | — | — | — | — | Sound of selecting the weapon. Taken from the base weapon when omitted.
readySound | — | soundRef | swgl | WarningLength 63 | — | — | — | — | Sound of the idle weapon. Not taken from the base weapon.
stopsound | — | soundRef | swgl | WarningLength 63 | — | — | — | — | Sound played when firing stops. Taken from the base weapon when omitted.
ammo | — | enum | swgl | — | — | [ammo_types](../../Templates/enums/ammo_types.json) | Leading True | — | Ammo pool that the next two values change, for every weapon that uses it.
ammoicon | — | shaderRef | swgl | WarningLength 63 | — | — | — | — | HUD icon of the ammo pool.
ammomax | — | int | swgl | Min 0, Max 1000 | — | — | — | — | Most ammo a player can carry in the pool (0-1000).
weapontype | — | string | swgl | — | — | — | Leading True | — | Old key that the game skips.
firingforce | — | string | swgl | — | — | — | — | — | Old key that the game skips.
chargeforce | — | string | swgl | — | — | — | — | — | Old key that the game skips.
altchargeforce | — | string | swgl | — | — | — | — | — | Old key that the game skips.
selectforce | — | string | swgl | — | — | — | — | — | Old key that the game skips.
main | — | block | swgl | — | — | — | — | — | Primary fire.
main.attackType | — | enum | swgl | — | — | [swgl_attack_types](../../Templates/enums/swgl_attack_types.json) | — | — | How the attack fires (FL_*). Taken from the base weapon when omitted.
main.damage | — | int | swgl | — | — | — | — | — | Damage per shot. 0 or no value uses the base weapon's.
main.npcDamage | — | vector3 | swgl | Min 0, WholeNumbers True | — | — | — | — | Damage per shot for most NPCs, by difficulty. Taken from the base weapon when omitted, otherwise 30%, 60% and 90% of Damage.
main.fireTime | — | int | swgl | Min 0, Max 10000 | — | — | — | — | Milliseconds between shots (0-10000). 0 or no value uses the base weapon's.
main.fireOptions | — | directive | swgl | Regex FT_(?:AUTOMATIC&#124;SEMI&#124;BURST&#124;HIGH_POWERED)(?:\s+(?:10000&#124;\d{1,4})){0,2} | — | — | — | — | Firing type, then optional shots per burst and burst delay (0-10000 each), for example FT_BURST 3 100. Types: FT_AUTOMATIC, FT_SEMI, FT_BURST, FT_HIGH_POWERED. Taken from the base weapon when omitted.
main.energypershot | — | int | swgl | Min 0, Max 1000 | — | — | — | — | Ammo used per shot (0-1000). 0 or no value uses the base weapon's.
main.range | — | int | swgl | Min 0, Max 16777216 | — | — | — | — | Reach of the attack (0-16777216). 0 or no value uses the base weapon's.
main.spread | — | float | swgl | — | — | — | — | — | Inaccuracy of the shots. 0 or no value uses the base weapon's.
main.npcSpread | — | vector3 | swgl | Min 0, WholeNumbers True | — | — | — | — | Inaccuracy for most NPCs, by difficulty. The game reads whole numbers, so 0.5 becomes 0.
main.velocity | — | float | swgl | — | — | — | — | — | Projectile speed. 0 or no value uses the base weapon's.
main.npcVelocity | — | vector3 | swgl | Min 0, WholeNumbers True | — | — | — | — | Projectile speed for most NPCs, by difficulty. Taken from the base weapon when omitted.
main.splashDamage | — | int | swgl | — | — | — | — | — | Damage of the explosion. 0 or no value uses the base weapon's.
main.splashRadius | — | float | swgl | — | — | — | — | — | Radius of the explosion. 0 or no value uses the base weapon's.
main.methodOfDeath | — | enum | swgl | — | — | [swgl_means_of_death](../../Templates/enums/swgl_means_of_death.json) | — | — | Damage type of a direct hit (MOD_*). Taken from the base weapon when omitted.
main.splashMethodOfDeath | — | enum | swgl | — | — | [swgl_means_of_death](../../Templates/enums/swgl_means_of_death.json) | — | — | Damage type of the explosion (MOD_*). Taken from the base weapon when omitted.
main.blockability | — | directive | swgl | Regex B_(?:BLOCKABLE&#124;PASSTHROUGH&#124;DEFLECTABLE)(?:\s+B_(?:BLOCKABLE&#124;PASSTHROUGH&#124;DEFLECTABLE)){0,2} | — | — | — | — | How lightsabers meet the shot on easy, medium and hard. Values: B_BLOCKABLE, B_DEFLECTABLE, B_PASSTHROUGH. For example B_DEFLECTABLE B_DEFLECTABLE B_BLOCKABLE. Without a value here or in the base weapon, shots are deflectable.
main.effectDuration | — | int | swgl | Min 0, Max 2147483647 | — | — | — | — | How long the attack's effect lasts, for flamethrowers. Not taken from the base weapon.
main.chargeUnitTime | — | float | swgl | — | — | — | — | — | Milliseconds needed for one unit of charge. 0 or no value uses the base weapon's.
main.maxChargeUnits | — | int | swgl | — | — | — | — | — | Highest number of charge units. 0 or no value uses the base weapon's.
main.chargesound | — | soundRef | swgl | WarningLength 63 | — | — | — | — | Sound played while charging. Taken from the base weapon when omitted.
main.chargeMuzzleShader | — | shaderRef | swgl | WarningLength 63 | — | — | — | — | Shader shown at the muzzle while charging. Taken from the base weapon when omitted.
main.chargeMuzzleScale | — | float | swgl | — | — | — | — | — | Size of the charge effect at the muzzle. Taken from the base weapon when omitted.
main.startsound | — | soundRef | swgl | WarningLength 63 | — | — | — | — | Sound played when firing starts. Not taken from the base weapon.
main.firingsound | — | soundRef | swgl | WarningLength 63 | — | — | — | — | Sound played while firing. Taken from the base weapon when omitted.
main.muzzleEffect | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Effect at the muzzle. Taken from the base weapon when omitted.
main.projectileEffect | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Effect that replaces the base projectile. Taken from the base weapon when omitted.
main.missileFuncName | — | enum | swgl | — | — | [weapon_missile_funcs](../../Templates/enums/weapon_missile_funcs.json) | — | — | Function that draws the projectile in flight. Taken from the base weapon when omitted.
main.missileModel | — | modelRef | swgl | WarningLength 63 | — | — | — | — | Projectile model. Taken from the base weapon when omitted.
main.missileSize | — | int | swgl | — | — | — | — | — | Collision size of the projectile. Taken from the base weapon when omitted.
main.missileMass | — | int | swgl | — | — | — | — | — | Mass of the projectile. Not taken from the base weapon.
main.missileSound | — | soundRef | swgl | WarningLength 63 | — | — | — | — | Sound of the projectile in flight. Taken from the base weapon when omitted.
main.missileHitSound | — | soundRef | swgl | WarningLength 63 | — | — | — | — | Sound of the projectile's impact. Taken from the base weapon when omitted.
main.missileLight | — | float | swgl | Min 0, Max 255 | — | — | — | — | Light given off by the projectile (0-255). 0 or no value uses the base weapon's.
main.missileLightColor | — | vector3 | swgl | Min 0, Max 1 | — | — | — | — | Color of the projectile's light. Red, green and blue from 0 to 1. Taken from the base weapon when omitted.
main.missileDFlags | — | directive | swgl | Regex (?:(?:DAMAGE_RADIUS&#124;DAMAGE_NO_ARMOR&#124;DAMAGE_NO_KNOCKBACK&#124;DAMAGE_NO_HIT_LOC&#124;DAMAGE_NO_PROTECTION&#124;DAMAGE_EXTRA_KNOCKBACK&#124;DAMAGE_DEATH_KNOCKBACK&#124;DAMAGE_IGNORE_TEAM&#124;DAMAGE_NO_DAMAGE&#124;DAMAGE_DISMEMBER&#124;DAMAGE_NO_KILL&#124;DAMAGE_HEAVY_WEAP_CLASS)\s+)*; | — | — | — | — | DAMAGE_* flags separated by spaces and ended by a separate semicolon, for example DAMAGE_EXTRA_KNOCKBACK ; Without the semicolon the game reads past the line and can hang. Flags: DAMAGE_RADIUS, DAMAGE_NO_ARMOR, DAMAGE_NO_KNOCKBACK, DAMAGE_NO_HIT_LOC, DAMAGE_NO_PROTECTION, DAMAGE_EXTRA_KNOCKBACK, DAMAGE_DEATH_KNOCKBACK, DAMAGE_IGNORE_TEAM, DAMAGE_NO_DAMAGE, DAMAGE_DISMEMBER, DAMAGE_NO_KILL, DAMAGE_HEAVY_WEAP_CLASS. Taken from the base weapon when omitted.
main.bounceWall | — | bool | swgl | — | — | — | — | — | Shots bounce off walls. Taken from the base weapon when omitted.
main.bounceCount | — | int | swgl | — | — | — | — | — | Number of bounces. Taken from the base weapon when omitted.
main.hitWallEffect | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Effect of hitting a wall. Taken from the base weapon when omitted.
main.hitWallEffect2 | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Second wall hit effect. Taken from the base weapon when omitted.
main.hitWallEffect3 | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Third wall hit effect. Taken from the base weapon when omitted.
main.hitFleshEffect | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Effect of hitting a living target. Taken from the base weapon when omitted.
main.hitDroidEffect | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Effect of hitting a droid. Taken from the base weapon when omitted.
main.explosionEffect | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Explosion of a grenade or other explosive. Not taken from the base weapon.
main.shockwaveEffect | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Shockwave of a grenade or other explosive. Not taken from the base weapon.
main.beamShader | — | shaderRef | swgl | WarningLength 63 | — | — | — | — | Shader of a beam attack. Taken from the base weapon when omitted.
main.beamColor | — | vector3 | swgl | Min 0, Max 1 | — | — | — | — | Color of the beam. Red, green and blue from 0 to 1. Taken from the base weapon when omitted.
main.fullBeamShader | — | shaderRef | swgl | WarningLength 63 | — | — | — | — | Shader of a full beam attack. Taken from the base weapon when omitted.
main.fullBeamColor | — | vector3 | swgl | Min 0, Max 1 | — | — | — | — | Color of the full beam. Red, green and blue from 0 to 1. Taken from the base weapon when omitted.
main.dempDetonateShader | — | shaderRef | swgl | WarningLength 63 | — | — | — | — | Shader of the DEMP2 detonation. Taken from the base weapon when omitted.
main.dempDetonateModel | — | modelRef | swgl | WarningLength 63 | — | — | — | — | Model of the DEMP2 detonation. Taken from the base weapon when omitted.
alt | — | block | swgl | — | — | — | — | — | Alternate fire.
alt.attackType | — | enum | swgl | — | — | [swgl_attack_types](../../Templates/enums/swgl_attack_types.json) | — | — | How the attack fires (FL_*). Taken from the base weapon when omitted.
alt.damage | — | int | swgl | — | — | — | — | — | Damage per shot. 0 or no value uses the base weapon's.
alt.npcDamage | — | vector3 | swgl | Min 0, WholeNumbers True | — | — | — | — | Damage per shot for most NPCs, by difficulty. Taken from the base weapon when omitted, otherwise 30%, 60% and 90% of Damage.
alt.fireTime | — | int | swgl | Min 0, Max 10000 | — | — | — | — | Milliseconds between shots (0-10000). 0 or no value uses the base weapon's.
alt.fireOptions | — | directive | swgl | Regex FT_(?:AUTOMATIC&#124;SEMI&#124;BURST&#124;HIGH_POWERED)(?:\s+(?:10000&#124;\d{1,4})){0,2} | — | — | — | — | Firing type, then optional shots per burst and burst delay (0-10000 each), for example FT_BURST 3 100. Types: FT_AUTOMATIC, FT_SEMI, FT_BURST, FT_HIGH_POWERED. Taken from the base weapon when omitted.
alt.energypershot | — | int | swgl | Min 0, Max 1000 | — | — | — | — | Ammo used per shot (0-1000). 0 or no value uses the base weapon's.
alt.range | — | int | swgl | Min 0, Max 16777216 | — | — | — | — | Reach of the attack (0-16777216). 0 or no value uses the base weapon's.
alt.spread | — | float | swgl | — | — | — | — | — | Inaccuracy of the shots. 0 or no value uses the base weapon's.
alt.npcSpread | — | vector3 | swgl | Min 0, WholeNumbers True | — | — | — | — | Inaccuracy for most NPCs, by difficulty. The game reads whole numbers, so 0.5 becomes 0.
alt.velocity | — | float | swgl | — | — | — | — | — | Projectile speed. 0 or no value uses the base weapon's.
alt.npcVelocity | — | vector3 | swgl | Min 0, WholeNumbers True | — | — | — | — | Projectile speed for most NPCs, by difficulty. Taken from the base weapon when omitted.
alt.splashDamage | — | int | swgl | — | — | — | — | — | Damage of the explosion. 0 or no value uses the base weapon's.
alt.splashRadius | — | float | swgl | — | — | — | — | — | Radius of the explosion. 0 or no value uses the base weapon's.
alt.methodOfDeath | — | enum | swgl | — | — | [swgl_means_of_death](../../Templates/enums/swgl_means_of_death.json) | — | — | Damage type of a direct hit (MOD_*). Taken from the base weapon when omitted.
alt.splashMethodOfDeath | — | enum | swgl | — | — | [swgl_means_of_death](../../Templates/enums/swgl_means_of_death.json) | — | — | Damage type of the explosion (MOD_*). Taken from the base weapon when omitted.
alt.blockability | — | directive | swgl | Regex B_(?:BLOCKABLE&#124;PASSTHROUGH&#124;DEFLECTABLE)(?:\s+B_(?:BLOCKABLE&#124;PASSTHROUGH&#124;DEFLECTABLE)){0,2} | — | — | — | — | How lightsabers meet the shot on easy, medium and hard. Values: B_BLOCKABLE, B_DEFLECTABLE, B_PASSTHROUGH. For example B_DEFLECTABLE B_DEFLECTABLE B_BLOCKABLE. Without a value here or in the base weapon, shots are deflectable.
alt.effectDuration | — | int | swgl | Min 0, Max 2147483647 | — | — | — | — | How long the attack's effect lasts, for flamethrowers. Not taken from the base weapon.
alt.chargeUnitTime | — | float | swgl | — | — | — | — | — | Milliseconds needed for one unit of charge. 0 or no value uses the base weapon's.
alt.maxChargeUnits | — | int | swgl | — | — | — | — | — | Highest number of charge units. 0 or no value uses the base weapon's.
alt.chargesound | — | soundRef | swgl | WarningLength 63 | — | — | — | — | Sound played while charging. Taken from the base weapon when omitted.
alt.chargeMuzzleShader | — | shaderRef | swgl | WarningLength 63 | — | — | — | — | Shader shown at the muzzle while charging. Taken from the base weapon when omitted.
alt.chargeMuzzleScale | — | float | swgl | — | — | — | — | — | Size of the charge effect at the muzzle. Taken from the base weapon when omitted.
alt.startsound | — | soundRef | swgl | WarningLength 63 | — | — | — | — | Sound played when firing starts. Not taken from the base weapon.
alt.firingsound | — | soundRef | swgl | WarningLength 63 | — | — | — | — | Sound played while firing. Taken from the base weapon when omitted.
alt.muzzleEffect | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Effect at the muzzle. Taken from the base weapon when omitted.
alt.projectileEffect | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Effect that replaces the base projectile. Taken from the base weapon when omitted.
alt.missileFuncName | — | enum | swgl | — | — | [weapon_missile_funcs](../../Templates/enums/weapon_missile_funcs.json) | — | — | Function that draws the projectile in flight. Taken from the base weapon when omitted.
alt.missileModel | — | modelRef | swgl | WarningLength 63 | — | — | — | — | Projectile model. Taken from the base weapon when omitted.
alt.missileSize | — | int | swgl | — | — | — | — | — | Collision size of the projectile. Taken from the base weapon when omitted.
alt.missileMass | — | int | swgl | — | — | — | — | — | Mass of the projectile. Not taken from the base weapon.
alt.missileSound | — | soundRef | swgl | WarningLength 63 | — | — | — | — | Sound of the projectile in flight. Taken from the base weapon when omitted.
alt.missileHitSound | — | soundRef | swgl | WarningLength 63 | — | — | — | — | Sound of the projectile's impact. Taken from the base weapon when omitted.
alt.missileLight | — | float | swgl | Min 0, Max 255 | — | — | — | — | Light given off by the projectile (0-255). 0 or no value uses the base weapon's.
alt.missileLightColor | — | vector3 | swgl | Min 0, Max 1 | — | — | — | — | Color of the projectile's light. Red, green and blue from 0 to 1. Taken from the base weapon when omitted.
alt.missileDFlags | — | directive | swgl | Regex (?:(?:DAMAGE_RADIUS&#124;DAMAGE_NO_ARMOR&#124;DAMAGE_NO_KNOCKBACK&#124;DAMAGE_NO_HIT_LOC&#124;DAMAGE_NO_PROTECTION&#124;DAMAGE_EXTRA_KNOCKBACK&#124;DAMAGE_DEATH_KNOCKBACK&#124;DAMAGE_IGNORE_TEAM&#124;DAMAGE_NO_DAMAGE&#124;DAMAGE_DISMEMBER&#124;DAMAGE_NO_KILL&#124;DAMAGE_HEAVY_WEAP_CLASS)\s+)*; | — | — | — | — | DAMAGE_* flags separated by spaces and ended by a separate semicolon, for example DAMAGE_EXTRA_KNOCKBACK ; Without the semicolon the game reads past the line and can hang. Flags: DAMAGE_RADIUS, DAMAGE_NO_ARMOR, DAMAGE_NO_KNOCKBACK, DAMAGE_NO_HIT_LOC, DAMAGE_NO_PROTECTION, DAMAGE_EXTRA_KNOCKBACK, DAMAGE_DEATH_KNOCKBACK, DAMAGE_IGNORE_TEAM, DAMAGE_NO_DAMAGE, DAMAGE_DISMEMBER, DAMAGE_NO_KILL, DAMAGE_HEAVY_WEAP_CLASS. Taken from the base weapon when omitted.
alt.bounceWall | — | bool | swgl | — | — | — | — | — | Shots bounce off walls. Taken from the base weapon when omitted.
alt.bounceCount | — | int | swgl | — | — | — | — | — | Number of bounces. Taken from the base weapon when omitted.
alt.hitWallEffect | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Effect of hitting a wall. Taken from the base weapon when omitted.
alt.hitWallEffect2 | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Second wall hit effect. Taken from the base weapon when omitted.
alt.hitWallEffect3 | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Third wall hit effect. Taken from the base weapon when omitted.
alt.hitFleshEffect | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Effect of hitting a living target. Taken from the base weapon when omitted.
alt.hitDroidEffect | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Effect of hitting a droid. Taken from the base weapon when omitted.
alt.explosionEffect | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Explosion of a grenade or other explosive. Not taken from the base weapon.
alt.shockwaveEffect | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Shockwave of a grenade or other explosive. Not taken from the base weapon.
alt.beamShader | — | shaderRef | swgl | WarningLength 63 | — | — | — | — | Shader of a beam attack. Taken from the base weapon when omitted.
alt.beamColor | — | vector3 | swgl | Min 0, Max 1 | — | — | — | — | Color of the beam. Red, green and blue from 0 to 1. Taken from the base weapon when omitted.
alt.fullBeamShader | — | shaderRef | swgl | WarningLength 63 | — | — | — | — | Shader of a full beam attack. Taken from the base weapon when omitted.
alt.fullBeamColor | — | vector3 | swgl | Min 0, Max 1 | — | — | — | — | Color of the full beam. Red, green and blue from 0 to 1. Taken from the base weapon when omitted.
alt.dempDetonateShader | — | shaderRef | swgl | WarningLength 63 | — | — | — | — | Shader of the DEMP2 detonation. Taken from the base weapon when omitted.
alt.dempDetonateModel | — | modelRef | swgl | WarningLength 63 | — | — | — | — | Model of the DEMP2 detonation. Taken from the base weapon when omitted.
scoped_main | — | block | swgl | — | — | — | — | — | Primary fire while using the scope.
scoped_main.attackType | — | enum | swgl | — | — | [swgl_attack_types](../../Templates/enums/swgl_attack_types.json) | — | — | How the attack fires (FL_*). Taken from the base weapon when omitted.
scoped_main.damage | — | int | swgl | — | — | — | — | — | Damage per shot. 0 or no value uses the base weapon's.
scoped_main.npcDamage | — | vector3 | swgl | Min 0, WholeNumbers True | — | — | — | — | Damage per shot for most NPCs, by difficulty. Taken from the base weapon when omitted, otherwise 30%, 60% and 90% of Damage.
scoped_main.fireTime | — | int | swgl | Min 0, Max 10000 | — | — | — | — | Milliseconds between shots (0-10000). 0 or no value uses the base weapon's.
scoped_main.fireOptions | — | directive | swgl | Regex FT_(?:AUTOMATIC&#124;SEMI&#124;BURST&#124;HIGH_POWERED)(?:\s+(?:10000&#124;\d{1,4})){0,2} | — | — | — | — | Firing type, then optional shots per burst and burst delay (0-10000 each), for example FT_BURST 3 100. Types: FT_AUTOMATIC, FT_SEMI, FT_BURST, FT_HIGH_POWERED. Taken from the base weapon when omitted.
scoped_main.energypershot | — | int | swgl | Min 0, Max 1000 | — | — | — | — | Ammo used per shot (0-1000). 0 or no value uses the base weapon's.
scoped_main.range | — | int | swgl | Min 0, Max 16777216 | — | — | — | — | Reach of the attack (0-16777216). 0 or no value uses the base weapon's.
scoped_main.spread | — | float | swgl | — | — | — | — | — | Inaccuracy of the shots. 0 or no value uses the base weapon's.
scoped_main.npcSpread | — | vector3 | swgl | Min 0, WholeNumbers True | — | — | — | — | Inaccuracy for most NPCs, by difficulty. The game reads whole numbers, so 0.5 becomes 0.
scoped_main.velocity | — | float | swgl | — | — | — | — | — | Projectile speed. 0 or no value uses the base weapon's.
scoped_main.npcVelocity | — | vector3 | swgl | Min 0, WholeNumbers True | — | — | — | — | Projectile speed for most NPCs, by difficulty. Taken from the base weapon when omitted.
scoped_main.splashDamage | — | int | swgl | — | — | — | — | — | Damage of the explosion. 0 or no value uses the base weapon's.
scoped_main.splashRadius | — | float | swgl | — | — | — | — | — | Radius of the explosion. 0 or no value uses the base weapon's.
scoped_main.methodOfDeath | — | enum | swgl | — | — | [swgl_means_of_death](../../Templates/enums/swgl_means_of_death.json) | — | — | Damage type of a direct hit (MOD_*). Taken from the base weapon when omitted.
scoped_main.splashMethodOfDeath | — | enum | swgl | — | — | [swgl_means_of_death](../../Templates/enums/swgl_means_of_death.json) | — | — | Damage type of the explosion (MOD_*). Taken from the base weapon when omitted.
scoped_main.blockability | — | directive | swgl | Regex B_(?:BLOCKABLE&#124;PASSTHROUGH&#124;DEFLECTABLE)(?:\s+B_(?:BLOCKABLE&#124;PASSTHROUGH&#124;DEFLECTABLE)){0,2} | — | — | — | — | How lightsabers meet the shot on easy, medium and hard. Values: B_BLOCKABLE, B_DEFLECTABLE, B_PASSTHROUGH. For example B_DEFLECTABLE B_DEFLECTABLE B_BLOCKABLE. Without a value here or in the base weapon, shots are deflectable.
scoped_main.effectDuration | — | int | swgl | Min 0, Max 2147483647 | — | — | — | — | How long the attack's effect lasts, for flamethrowers. Not taken from the base weapon.
scoped_main.chargeUnitTime | — | float | swgl | — | — | — | — | — | Milliseconds needed for one unit of charge. 0 or no value uses the base weapon's.
scoped_main.maxChargeUnits | — | int | swgl | — | — | — | — | — | Highest number of charge units. 0 or no value uses the base weapon's.
scoped_main.chargesound | — | soundRef | swgl | WarningLength 63 | — | — | — | — | Sound played while charging. Taken from the base weapon when omitted.
scoped_main.chargeMuzzleShader | — | shaderRef | swgl | WarningLength 63 | — | — | — | — | Shader shown at the muzzle while charging. Taken from the base weapon when omitted.
scoped_main.chargeMuzzleScale | — | float | swgl | — | — | — | — | — | Size of the charge effect at the muzzle. Taken from the base weapon when omitted.
scoped_main.startsound | — | soundRef | swgl | WarningLength 63 | — | — | — | — | Sound played when firing starts. Not taken from the base weapon.
scoped_main.firingsound | — | soundRef | swgl | WarningLength 63 | — | — | — | — | Sound played while firing. Taken from the base weapon when omitted.
scoped_main.muzzleEffect | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Effect at the muzzle. Taken from the base weapon when omitted.
scoped_main.projectileEffect | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Effect that replaces the base projectile. Taken from the base weapon when omitted.
scoped_main.missileFuncName | — | enum | swgl | — | — | [weapon_missile_funcs](../../Templates/enums/weapon_missile_funcs.json) | — | — | Function that draws the projectile in flight. Taken from the base weapon when omitted.
scoped_main.missileModel | — | modelRef | swgl | WarningLength 63 | — | — | — | — | Projectile model. Taken from the base weapon when omitted.
scoped_main.missileSize | — | int | swgl | — | — | — | — | — | Collision size of the projectile. Taken from the base weapon when omitted.
scoped_main.missileMass | — | int | swgl | — | — | — | — | — | Mass of the projectile. Not taken from the base weapon.
scoped_main.missileSound | — | soundRef | swgl | WarningLength 63 | — | — | — | — | Sound of the projectile in flight. Taken from the base weapon when omitted.
scoped_main.missileHitSound | — | soundRef | swgl | WarningLength 63 | — | — | — | — | Sound of the projectile's impact. Taken from the base weapon when omitted.
scoped_main.missileLight | — | float | swgl | Min 0, Max 255 | — | — | — | — | Light given off by the projectile (0-255). 0 or no value uses the base weapon's.
scoped_main.missileLightColor | — | vector3 | swgl | Min 0, Max 1 | — | — | — | — | Color of the projectile's light. Red, green and blue from 0 to 1. Taken from the base weapon when omitted.
scoped_main.missileDFlags | — | directive | swgl | Regex (?:(?:DAMAGE_RADIUS&#124;DAMAGE_NO_ARMOR&#124;DAMAGE_NO_KNOCKBACK&#124;DAMAGE_NO_HIT_LOC&#124;DAMAGE_NO_PROTECTION&#124;DAMAGE_EXTRA_KNOCKBACK&#124;DAMAGE_DEATH_KNOCKBACK&#124;DAMAGE_IGNORE_TEAM&#124;DAMAGE_NO_DAMAGE&#124;DAMAGE_DISMEMBER&#124;DAMAGE_NO_KILL&#124;DAMAGE_HEAVY_WEAP_CLASS)\s+)*; | — | — | — | — | DAMAGE_* flags separated by spaces and ended by a separate semicolon, for example DAMAGE_EXTRA_KNOCKBACK ; Without the semicolon the game reads past the line and can hang. Flags: DAMAGE_RADIUS, DAMAGE_NO_ARMOR, DAMAGE_NO_KNOCKBACK, DAMAGE_NO_HIT_LOC, DAMAGE_NO_PROTECTION, DAMAGE_EXTRA_KNOCKBACK, DAMAGE_DEATH_KNOCKBACK, DAMAGE_IGNORE_TEAM, DAMAGE_NO_DAMAGE, DAMAGE_DISMEMBER, DAMAGE_NO_KILL, DAMAGE_HEAVY_WEAP_CLASS. Taken from the base weapon when omitted.
scoped_main.bounceWall | — | bool | swgl | — | — | — | — | — | Shots bounce off walls. Taken from the base weapon when omitted.
scoped_main.bounceCount | — | int | swgl | — | — | — | — | — | Number of bounces. Taken from the base weapon when omitted.
scoped_main.hitWallEffect | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Effect of hitting a wall. Taken from the base weapon when omitted.
scoped_main.hitWallEffect2 | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Second wall hit effect. Taken from the base weapon when omitted.
scoped_main.hitWallEffect3 | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Third wall hit effect. Taken from the base weapon when omitted.
scoped_main.hitFleshEffect | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Effect of hitting a living target. Taken from the base weapon when omitted.
scoped_main.hitDroidEffect | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Effect of hitting a droid. Taken from the base weapon when omitted.
scoped_main.explosionEffect | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Explosion of a grenade or other explosive. Not taken from the base weapon.
scoped_main.shockwaveEffect | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Shockwave of a grenade or other explosive. Not taken from the base weapon.
scoped_main.beamShader | — | shaderRef | swgl | WarningLength 63 | — | — | — | — | Shader of a beam attack. Taken from the base weapon when omitted.
scoped_main.beamColor | — | vector3 | swgl | Min 0, Max 1 | — | — | — | — | Color of the beam. Red, green and blue from 0 to 1. Taken from the base weapon when omitted.
scoped_main.fullBeamShader | — | shaderRef | swgl | WarningLength 63 | — | — | — | — | Shader of a full beam attack. Taken from the base weapon when omitted.
scoped_main.fullBeamColor | — | vector3 | swgl | Min 0, Max 1 | — | — | — | — | Color of the full beam. Red, green and blue from 0 to 1. Taken from the base weapon when omitted.
scoped_main.dempDetonateShader | — | shaderRef | swgl | WarningLength 63 | — | — | — | — | Shader of the DEMP2 detonation. Taken from the base weapon when omitted.
scoped_main.dempDetonateModel | — | modelRef | swgl | WarningLength 63 | — | — | — | — | Model of the DEMP2 detonation. Taken from the base weapon when omitted.
scoped_alt | — | block | swgl | — | — | — | — | — | Alternate fire while using the scope.
scoped_alt.attackType | — | enum | swgl | — | — | [swgl_attack_types](../../Templates/enums/swgl_attack_types.json) | — | — | How the attack fires (FL_*). Taken from the base weapon when omitted.
scoped_alt.damage | — | int | swgl | — | — | — | — | — | Damage per shot. 0 or no value uses the base weapon's.
scoped_alt.npcDamage | — | vector3 | swgl | Min 0, WholeNumbers True | — | — | — | — | Damage per shot for most NPCs, by difficulty. Taken from the base weapon when omitted, otherwise 30%, 60% and 90% of Damage.
scoped_alt.fireTime | — | int | swgl | Min 0, Max 10000 | — | — | — | — | Milliseconds between shots (0-10000). 0 or no value uses the base weapon's.
scoped_alt.fireOptions | — | directive | swgl | Regex FT_(?:AUTOMATIC&#124;SEMI&#124;BURST&#124;HIGH_POWERED)(?:\s+(?:10000&#124;\d{1,4})){0,2} | — | — | — | — | Firing type, then optional shots per burst and burst delay (0-10000 each), for example FT_BURST 3 100. Types: FT_AUTOMATIC, FT_SEMI, FT_BURST, FT_HIGH_POWERED. Taken from the base weapon when omitted.
scoped_alt.energypershot | — | int | swgl | Min 0, Max 1000 | — | — | — | — | Ammo used per shot (0-1000). 0 or no value uses the base weapon's.
scoped_alt.range | — | int | swgl | Min 0, Max 16777216 | — | — | — | — | Reach of the attack (0-16777216). 0 or no value uses the base weapon's.
scoped_alt.spread | — | float | swgl | — | — | — | — | — | Inaccuracy of the shots. 0 or no value uses the base weapon's.
scoped_alt.npcSpread | — | vector3 | swgl | Min 0, WholeNumbers True | — | — | — | — | Inaccuracy for most NPCs, by difficulty. The game reads whole numbers, so 0.5 becomes 0.
scoped_alt.velocity | — | float | swgl | — | — | — | — | — | Projectile speed. 0 or no value uses the base weapon's.
scoped_alt.npcVelocity | — | vector3 | swgl | Min 0, WholeNumbers True | — | — | — | — | Projectile speed for most NPCs, by difficulty. Taken from the base weapon when omitted.
scoped_alt.splashDamage | — | int | swgl | — | — | — | — | — | Damage of the explosion. 0 or no value uses the base weapon's.
scoped_alt.splashRadius | — | float | swgl | — | — | — | — | — | Radius of the explosion. 0 or no value uses the base weapon's.
scoped_alt.methodOfDeath | — | enum | swgl | — | — | [swgl_means_of_death](../../Templates/enums/swgl_means_of_death.json) | — | — | Damage type of a direct hit (MOD_*). Taken from the base weapon when omitted.
scoped_alt.splashMethodOfDeath | — | enum | swgl | — | — | [swgl_means_of_death](../../Templates/enums/swgl_means_of_death.json) | — | — | Damage type of the explosion (MOD_*). Taken from the base weapon when omitted.
scoped_alt.blockability | — | directive | swgl | Regex B_(?:BLOCKABLE&#124;PASSTHROUGH&#124;DEFLECTABLE)(?:\s+B_(?:BLOCKABLE&#124;PASSTHROUGH&#124;DEFLECTABLE)){0,2} | — | — | — | — | How lightsabers meet the shot on easy, medium and hard. Values: B_BLOCKABLE, B_DEFLECTABLE, B_PASSTHROUGH. For example B_DEFLECTABLE B_DEFLECTABLE B_BLOCKABLE. Without a value here or in the base weapon, shots are deflectable.
scoped_alt.effectDuration | — | int | swgl | Min 0, Max 2147483647 | — | — | — | — | How long the attack's effect lasts, for flamethrowers. Not taken from the base weapon.
scoped_alt.chargeUnitTime | — | float | swgl | — | — | — | — | — | Milliseconds needed for one unit of charge. 0 or no value uses the base weapon's.
scoped_alt.maxChargeUnits | — | int | swgl | — | — | — | — | — | Highest number of charge units. 0 or no value uses the base weapon's.
scoped_alt.chargesound | — | soundRef | swgl | WarningLength 63 | — | — | — | — | Sound played while charging. Taken from the base weapon when omitted.
scoped_alt.chargeMuzzleShader | — | shaderRef | swgl | WarningLength 63 | — | — | — | — | Shader shown at the muzzle while charging. Taken from the base weapon when omitted.
scoped_alt.chargeMuzzleScale | — | float | swgl | — | — | — | — | — | Size of the charge effect at the muzzle. Taken from the base weapon when omitted.
scoped_alt.startsound | — | soundRef | swgl | WarningLength 63 | — | — | — | — | Sound played when firing starts. Not taken from the base weapon.
scoped_alt.firingsound | — | soundRef | swgl | WarningLength 63 | — | — | — | — | Sound played while firing. Taken from the base weapon when omitted.
scoped_alt.muzzleEffect | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Effect at the muzzle. Taken from the base weapon when omitted.
scoped_alt.projectileEffect | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Effect that replaces the base projectile. Taken from the base weapon when omitted.
scoped_alt.missileFuncName | — | enum | swgl | — | — | [weapon_missile_funcs](../../Templates/enums/weapon_missile_funcs.json) | — | — | Function that draws the projectile in flight. Taken from the base weapon when omitted.
scoped_alt.missileModel | — | modelRef | swgl | WarningLength 63 | — | — | — | — | Projectile model. Taken from the base weapon when omitted.
scoped_alt.missileSize | — | int | swgl | — | — | — | — | — | Collision size of the projectile. Taken from the base weapon when omitted.
scoped_alt.missileMass | — | int | swgl | — | — | — | — | — | Mass of the projectile. Not taken from the base weapon.
scoped_alt.missileSound | — | soundRef | swgl | WarningLength 63 | — | — | — | — | Sound of the projectile in flight. Taken from the base weapon when omitted.
scoped_alt.missileHitSound | — | soundRef | swgl | WarningLength 63 | — | — | — | — | Sound of the projectile's impact. Taken from the base weapon when omitted.
scoped_alt.missileLight | — | float | swgl | Min 0, Max 255 | — | — | — | — | Light given off by the projectile (0-255). 0 or no value uses the base weapon's.
scoped_alt.missileLightColor | — | vector3 | swgl | Min 0, Max 1 | — | — | — | — | Color of the projectile's light. Red, green and blue from 0 to 1. Taken from the base weapon when omitted.
scoped_alt.missileDFlags | — | directive | swgl | Regex (?:(?:DAMAGE_RADIUS&#124;DAMAGE_NO_ARMOR&#124;DAMAGE_NO_KNOCKBACK&#124;DAMAGE_NO_HIT_LOC&#124;DAMAGE_NO_PROTECTION&#124;DAMAGE_EXTRA_KNOCKBACK&#124;DAMAGE_DEATH_KNOCKBACK&#124;DAMAGE_IGNORE_TEAM&#124;DAMAGE_NO_DAMAGE&#124;DAMAGE_DISMEMBER&#124;DAMAGE_NO_KILL&#124;DAMAGE_HEAVY_WEAP_CLASS)\s+)*; | — | — | — | — | DAMAGE_* flags separated by spaces and ended by a separate semicolon, for example DAMAGE_EXTRA_KNOCKBACK ; Without the semicolon the game reads past the line and can hang. Flags: DAMAGE_RADIUS, DAMAGE_NO_ARMOR, DAMAGE_NO_KNOCKBACK, DAMAGE_NO_HIT_LOC, DAMAGE_NO_PROTECTION, DAMAGE_EXTRA_KNOCKBACK, DAMAGE_DEATH_KNOCKBACK, DAMAGE_IGNORE_TEAM, DAMAGE_NO_DAMAGE, DAMAGE_DISMEMBER, DAMAGE_NO_KILL, DAMAGE_HEAVY_WEAP_CLASS. Taken from the base weapon when omitted.
scoped_alt.bounceWall | — | bool | swgl | — | — | — | — | — | Shots bounce off walls. Taken from the base weapon when omitted.
scoped_alt.bounceCount | — | int | swgl | — | — | — | — | — | Number of bounces. Taken from the base weapon when omitted.
scoped_alt.hitWallEffect | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Effect of hitting a wall. Taken from the base weapon when omitted.
scoped_alt.hitWallEffect2 | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Second wall hit effect. Taken from the base weapon when omitted.
scoped_alt.hitWallEffect3 | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Third wall hit effect. Taken from the base weapon when omitted.
scoped_alt.hitFleshEffect | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Effect of hitting a living target. Taken from the base weapon when omitted.
scoped_alt.hitDroidEffect | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Effect of hitting a droid. Taken from the base weapon when omitted.
scoped_alt.explosionEffect | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Explosion of a grenade or other explosive. Not taken from the base weapon.
scoped_alt.shockwaveEffect | — | effectRef | swgl | WarningLength 63 | — | — | — | — | Shockwave of a grenade or other explosive. Not taken from the base weapon.
scoped_alt.beamShader | — | shaderRef | swgl | WarningLength 63 | — | — | — | — | Shader of a beam attack. Taken from the base weapon when omitted.
scoped_alt.beamColor | — | vector3 | swgl | Min 0, Max 1 | — | — | — | — | Color of the beam. Red, green and blue from 0 to 1. Taken from the base weapon when omitted.
scoped_alt.fullBeamShader | — | shaderRef | swgl | WarningLength 63 | — | — | — | — | Shader of a full beam attack. Taken from the base weapon when omitted.
scoped_alt.fullBeamColor | — | vector3 | swgl | Min 0, Max 1 | — | — | — | — | Color of the full beam. Red, green and blue from 0 to 1. Taken from the base weapon when omitted.
scoped_alt.dempDetonateShader | — | shaderRef | swgl | WarningLength 63 | — | — | — | — | Shader of the DEMP2 detonation. Taken from the base weapon when omitted.
scoped_alt.dempDetonateModel | — | modelRef | swgl | WarningLength 63 | — | — | — | — | Model of the DEMP2 detonation. Taken from the base weapon when omitted.
