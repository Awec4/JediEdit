# weapons field reference

Repeated scalar keys use the **last** value. Numbered fields appear in template order. Block lists show their first index below.

Key | Aliases | Type | Games | Limits | Default | Enum | Conditions | Repetition | Description
---|---|---|---|---|---|---|---|---|---
weapontype | — | enum | ja, swgl, mb2 | — | — | [weapon_types](../../Templates/enums/weapon_types.json) | VisibleWhen {"Field":"ammo","Empty":true}, Leading True | — | WP_* token identifying the weapon; must start a weapon block.
weaponclass | — | string | ja, swgl, mb2 | MaxLength 31, LengthUnit bytes, WarningLength 31 | — | — | RequiredWhen {"Field":"ammo","Empty":true}, OptionalWhen {"Field":"weapontype","Equals":"WP_NONE"}, VisibleWhen {"Field":"ammo","Empty":true}, Unique True, UniqueIgnoreWhen {"Field":"weapontype","Equals":"WP_BOT_LASER"} | — | Weapon class name stored in OpenJK's fixed char[32] field (31 bytes plus terminator, counted in the file's encoding). OpenJK warns and truncates longer values; JediEdit blocks saving over 31 bytes. Must be present on weapon blocks (except the stock WP_NONE placeholder) and unique within weapons.dat (the stock WP_BOT_LASER block intentionally reuses weapon_bryar_pistol). Stock convention matches the item classname (weapon_*) and SWGL uses the weapon_ prefix to derive ammo_* names.
ammo | — | enum | ja, swgl, mb2 | — | — | [ammo_types](../../Templates/enums/ammo_types.json) | VisibleWhen {"Field":"ammo","NotEmpty":true}, Leading True | — | AMMO_* token that starts an ammo block and selects the ammoData slot modified by the following ammoicon/ammomax lines. It does not bind a weapon to the pool; use the linked ammotype field in the weapon block.
ammoicon | — | shaderRef | ja, swgl, mb2 | — | — | — | VisibleWhen {"Field":"ammo","NotEmpty":true} | — | HUD ammo icon shader for the ammo slot selected by this block's ammo line.
ammomax | — | int | ja, swgl, mb2 | Min 0, Max 1000 | — | — | VisibleWhen {"Field":"ammo","NotEmpty":true} | — | Maximum ammo carried for the slot selected by this block's ammo line (0-1000).
weaponmodel | — | modelRef | ja, swgl, mb2 | — | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Weapon world model used in game (max 63 characters).
weaponicon | — | shaderRef | ja, swgl, mb2 | — | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | HUD/interface weapon icon shader.
ammotype | — | enum | ja, swgl, mb2 | — | — | [ammo_types](../../Templates/enums/ammo_types.json), StoreEnumIndex True | VisibleWhen {"Field":"ammo","Empty":true} | — | Ammo pool consumed by this weapon. The dropdown selects an AMMO_* value and writes its numeric ammo_t index to ammotype (0 none, 1 force, 2 blaster, 3 power cell, 4 metal bolts, 5 rockets, 6 emplaced, 7 thermal, 8 trip mine, 9 det pack; SWGL adds 10 flamer). The raw index field is hidden because it is derived from the selection.
ammolowcount | — | int | ja, swgl, mb2 | Min 0, Max 200 | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Ammo threshold for the low-ammo warning (0-200).
firingsound | — | soundRef | ja, swgl, mb2 | — | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Sound played while the weapon fires or idles.
altfiringsound | — | soundRef | ja, swgl, mb2 | — | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Sound played while the weapon alt-fires.
stopsound | — | soundRef | ja, swgl, mb2 | — | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Sound played when a firing sound stops.
chargesound | — | soundRef | ja, swgl, mb2 | — | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Sound played while charging.
altchargesound | — | soundRef | ja, swgl, mb2 | — | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Sound played while alt-charging.
selectsound | — | soundRef | ja, swgl, mb2 | — | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Sound played when the weapon is selected.
firetime | — | int | ja, swgl, mb2 | Min 0, Max 10000 | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Milliseconds between shots (0-10000).
altfiretime | — | int | ja, swgl, mb2 | Min 0, Max 10000 | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Milliseconds between alt-fire shots (0-10000).
range | — | int | ja, swgl, mb2 | Min 0, Max 10000 | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Weapon range (0-10000).
altrange | — | int | ja, swgl, mb2 | Min 0, Max 10000 | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Alt-fire range (0-10000).
energypershot | — | int | ja, swgl, mb2 | Min 0, Max 1000 | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Energy consumed per shot (0-1000).
altenergypershot | — | int | ja, swgl, mb2 | Min 0, Max 1000 | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Energy consumed per alt-fire shot (0-1000).
barrelcount | — | int | ja, swgl, mb2 | Min 0, Max 4 | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Number of barrels on the weapon model (0-4).
missilemodel | — | modelRef | ja, swgl, mb2 | — | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Projectile model used for normal fire.
altmissilemodel | — | modelRef | ja, swgl, mb2 | — | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Projectile model used for alt-fire.
missilesound | — | soundRef | ja, swgl, mb2 | — | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Sound looped while the projectile flies.
altmissilesound | — | soundRef | ja, swgl, mb2 | — | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Sound looped while the alt-fire projectile flies.
missilelight | — | float | ja, swgl, mb2 | Min 0, Max 255 | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Projectile dynamic light intensity; 0 disables the light (0-255).
altmissilelight | — | float | ja, swgl, mb2 | Min 0, Max 255 | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Alt-fire projectile dynamic light intensity (0-255).
missilelightcolor | — | vector3 | ja, swgl, mb2 | Min 0, Max 1 | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Projectile light color as unquoted R G B floats (0.0-1.0); required when missilelight is nonzero.
altmissilelightcolor | — | vector3 | ja, swgl, mb2 | Min 0, Max 1 | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Alt-fire projectile light color as unquoted R G B floats (0.0-1.0).
missilefuncname | — | enum | ja, swgl, mb2 | — | — | [weapon_missile_funcs](../../Templates/enums/weapon_missile_funcs.json) | VisibleWhen {"Field":"ammo","Empty":true} | — | Projectile think function attached to normal fire.
altmissilefuncname | — | enum | ja, swgl, mb2 | — | — | [weapon_missile_funcs](../../Templates/enums/weapon_missile_funcs.json) | VisibleWhen {"Field":"ammo","Empty":true} | — | Projectile think function attached to alt-fire.
missilehitsound | — | soundRef | ja, swgl, mb2 | — | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Sound played when the projectile impacts.
altmissilehitsound | — | soundRef | ja, swgl, mb2 | — | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Sound played when the alt-fire projectile impacts.
muzzleeffect | — | effectRef | ja, swgl, mb2 | — | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Effect spawned at the muzzle for normal fire.
altmuzzleeffect | — | effectRef | ja, swgl, mb2 | — | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Effect spawned at the muzzle for alt-fire.
damage | — | int | ja, swgl, mb2 | — | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Normal-fire damage (OpenJK gameplay default when omitted).
altdamage | — | int | ja, swgl, mb2 | — | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Alt-fire damage (OpenJK gameplay default when omitted).
splashdamage | — | int | ja, swgl, mb2 | — | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Splash damage at impact.
splashradius | — | float | ja, swgl, mb2 | — | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Splash damage radius.
altsplashdamage | — | int | ja, swgl, mb2 | — | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Alt-fire splash damage at impact.
altsplashradius | — | float | ja, swgl, mb2 | — | — | — | VisibleWhen {"Field":"ammo","Empty":true} | — | Alt-fire splash damage radius.
firingforce | — | string | ja, swgl, mb2 | — | — | — | — | — | Legacy ignored weapons.dat key; OpenJK skips this line.
chargeforce | — | string | ja, swgl, mb2 | — | — | — | — | — | Legacy ignored weapons.dat key; OpenJK skips this line.
altchargeforce | — | string | ja, swgl, mb2 | — | — | — | — | — | Legacy ignored weapons.dat key; OpenJK skips this line.
selectforce | — | string | ja, swgl, mb2 | — | — | — | — | — | Legacy ignored weapons.dat key; OpenJK skips this line.
