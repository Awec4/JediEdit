# itm field reference

Repeated scalar keys use the **last** value. Numbered fields appear in template order. Block lists show their first index below.

Key | Aliases | Type | Games | Limits | Default | Enum | Conditions | Repetition | Description
---|---|---|---|---|---|---|---|---|---
itemname | — | string | swgl | — | — | [item_names](../../Templates/enums/item_names.json) | Required True, Leading True | — | Item that this block sets up. A built-in ITM_* name changes that item, and values left out here stay as they are, except the pickup sound and bounds, which return to their defaults. Any other name adds a new item. It must come before the other values, because they go to the item named last.
classname | — | string | swgl | WarningLength 31 | — | — | Unique True | — | Name that maps and the give command use for the item. A new item needs one: the game stops looking for items at the first one without it.
type | — | enum | swgl | — | — | [item_types](../../Templates/enums/item_types.json) | — | — | Item category (IT_* enum).
tag | — | enum | swgl | — | — | [item_tags](../../Templates/enums/item_tags.json) | — | — | What the item gives: a weapon, ammo, force power or inventory item. For a weapon from a .wpn file, use its Weapon Class, such as weapon_z6, and the Type Weapon.
count | — | int | swgl | Min 0, Max 1000 | — | — | — | — | Amount given by one pickup (OpenJK warns outside 0-1000).
icon | — | shaderRef | swgl | — | — | — | — | — | HUD icon shader name.
worldmodel | — | modelRef | swgl | — | — | — | — | — | World model shown for the pickup (max 63 characters).
pickupsound | — | soundRef | swgl | — | — | — | — | — | Sound played when the item is picked up.
min | — | vector3 | swgl | — | — | — | — | — | Pickup bounding box minimum (unquoted X Y Z integers, e.g. -16 -16 -2).
max | — | vector3 | swgl | — | — | — | — | — | Pickup bounding box maximum (unquoted X Y Z integers, e.g. 16 16 16).
