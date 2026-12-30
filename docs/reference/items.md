# items field reference

Repeated scalar keys use the **last** value. Numbered fields appear in template order. Block lists show their first index below.

Key | Aliases | Type | Games | Limits | Default | Enum | Conditions | Repetition | Description
---|---|---|---|---|---|---|---|---|---
itemname | — | enum | ja, swgl, mb2 | — | — | [item_names](../../Templates/enums/item_names.json) | — | — | ITM_* item token; identifies which bg_itemlist slot this block configures.
classname | — | string | ja, swgl, mb2 | WarningLength 31 | — | — | Required True, Unique True | — | Entity classname used for spawning and dropped items. OpenJK allocates it dynamically with G_NewString (length + 1 bytes), so there is no fixed overflow limit; OpenJK warns above 31 characters but stores the full string. Must be present and unique within items.dat.
type | — | enum | ja, swgl, mb2 | — | — | [item_types](../../Templates/enums/item_types.json) | — | — | Item category (IT_* enum).
tag | — | enum | ja, swgl, mb2 | — | — | [item_tags](../../Templates/enums/item_tags.json) | — | — | Weapon, ammo, force power, inventory or pickup tag associated with this item. SWGL also takes the weapon class of any loaded weapon, such as weapon_z6.
count | — | int | ja, swgl, mb2 | Min 0, Max 1000 | — | — | — | — | Amount given by one pickup (OpenJK warns outside 0-1000).
icon | — | shaderRef | ja, swgl, mb2 | — | — | — | — | — | HUD icon shader name.
worldmodel | — | modelRef | ja, swgl, mb2 | — | — | — | — | — | World model shown for the pickup (max 63 characters).
pickupsound | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Sound played when the item is picked up.
min | — | vector3 | ja, swgl, mb2 | — | — | — | — | — | Pickup bounding box minimum (unquoted X Y Z integers, e.g. -16 -16 -2).
max | — | vector3 | ja, swgl, mb2 | — | — | — | — | — | Pickup bounding box maximum (unquoted X Y Z integers, e.g. 16 16 16).
