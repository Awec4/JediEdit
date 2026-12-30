# jkb field reference

Repeated scalar keys use the **first** value. Numbered fields appear in template order. Block lists show their first index below.

Key | Aliases | Type | Games | Limits | Default | Enum | Conditions | Repetition | Description
---|---|---|---|---|---|---|---|---|---
reflex | — | int | ja, mb2 | Min 0 | — | — | — | — | Base reaction time in milliseconds; divided by the bot's in-game skill (500ms at skill 5 becomes 100ms).
accuracy | — | float | ja, mb2 | Min 0 | — | — | — | — | Base aim error in degrees; divided by skill. Lower is better, and 0 does not guarantee perfect aim unless perfectaim is set.
turnspeed | — | float | ja, mb2 | Min 0 | — | — | — | — | Base turning speed multiplier.
turnspeed_combat | — | float | ja, mb2 | Min 0 | — | — | — | — | Turning speed multiplier while fighting; multiplied by skill (higher is faster).
maxturn | — | float | ja, mb2 | Min 0 | — | — | — | — | Maximum turn rate in degrees.
perfectaim | — | bool | ja, mb2 | — | — | — | — | — | 1 = the bot always aims perfectly regardless of accuracy.
chatability | — | bool | ja, mb2 | — | — | — | — | — | 1 = the bot can use the chat response groups.
chatfrequency | — | int | ja, mb2 | Min 0, Max 10 | — | — | — | — | Chance of chatting on a chat event (1-10; higher chats more often).
hatelevel | — | int | ja, mb2 | Min 0 | — | — | — | — | Threshold controlling how strongly the bot reacts when someone harms its loved ones.
camper | — | enum | ja, mb2 | — | — | [jkb_campers](../../Templates/enums/jkb_campers.json) | — | — | OpenJK reads an integer mode: 0 = never camp; 1 = camp at snipe/camp waypoints when bot_camp is enabled and the bot is fleeing or on CTF guard duty; 2 = always camp at those waypoints when bot_camp is enabled and skip random navigation detours.
saberspecialist | — | bool | ja, mb2 | — | — | — | — | — | 1 = the bot will not run just because it is forced to use a lightsaber.
forceinfo | — | forceInfo | ja, mb2 | — | 5-1-000000000000000000 | — | — | — | Packed as rank-side- followed by 18 power digits in OpenJK FP_* order: Heal, Jump/Levitation, Speed, Push, Pull, Mind Trick, Grip, Lightning, Dark Rage, Protect, Absorb, Team Heal, Team Force, Drain, See, Saber Offense, Saber Defense, Saber Throw (for example 7-1-332212000220001333). Rank is 0-7, side is 1 = Light or 2 = Dark, and each digit is a power level from 0 (none) to 3. If forceinfo is absent OpenJK uses 5-1-000000000000000000. When legalizing a bot outside Siege, OpenJK replaces the stored rank with the server's g_maxForceRank (7 by default), ignores powers that do not match the chosen side, trims powers that cost more than the rank's point budget, and then forces Push and Pull to level 3 plus Absorb to level 3 for light-side bots (at bot skill 4+, also Heal and Protect to 3; dark-side bots get Grip, Lightning, Dark Rage and Drain to 3).
BotWeaponWeights | — | block | ja, mb2 | — | — | — | — | — | Relative weight for each weapon in the bot's loadout; 0 means the weapon is only used in special cases outside of combat.
BotWeaponWeights.WP_STUN_BATON | — | int | ja, mb2 | Min 0 | — | — | — | — | Weight for WP_STUN_BATON; OpenJK also uses it for WP_MELEE.
BotWeaponWeights.WP_SABER | — | int | ja, mb2 | Min 0 | — | — | — | — | Weight for WP_SABER.
BotWeaponWeights.WP_BRYAR_PISTOL | — | int | ja, mb2 | Min 0 | — | — | — | — | Weight for WP_BRYAR_PISTOL.
BotWeaponWeights.WP_BLASTER | — | int | ja, mb2 | Min 0 | — | — | — | — | Weight for WP_BLASTER.
BotWeaponWeights.WP_DISRUPTOR | — | int | ja, mb2 | Min 0 | — | — | — | — | Weight for WP_DISRUPTOR.
BotWeaponWeights.WP_BOWCASTER | — | int | ja, mb2 | Min 0 | — | — | — | — | Weight for WP_BOWCASTER.
BotWeaponWeights.WP_REPEATER | — | int | ja, mb2 | Min 0 | — | — | — | — | Weight for WP_REPEATER.
BotWeaponWeights.WP_DEMP2 | — | int | ja, mb2 | Min 0 | — | — | — | — | Weight for WP_DEMP2.
BotWeaponWeights.WP_FLECHETTE | — | int | ja, mb2 | Min 0 | — | — | — | — | Weight for WP_FLECHETTE.
BotWeaponWeights.WP_ROCKET_LAUNCHER | — | int | ja, mb2 | Min 0 | — | — | — | — | Weight for WP_ROCKET_LAUNCHER.
BotWeaponWeights.WP_THERMAL | — | int | ja, mb2 | Min 0 | — | — | — | — | Weight for WP_THERMAL.
BotWeaponWeights.WP_TRIP_MINE | — | int | ja, mb2 | Min 0 | — | — | — | — | Weight for WP_TRIP_MINE.
BotWeaponWeights.WP_DET_PACK | — | int | ja, mb2 | Min 0 | — | — | — | — | Weight for WP_DET_PACK.
EmotionalAttachment | — | rawBlockList | ja, mb2 | — | — | — | — | All blocks | Bot names this bot protects and their attachment level (one 'Name level' line per bot): 1 = teammates only, 2 = will not harm them even in deathmatch and will seek revenge if they are harmed. OpenJK reads only the plural EmotionalAttachments block and ignores an EmotionalAttachment block; only the first 4 entries are used (MAX_LOVED_ONES).
ChatGroups | — | rawBlockList | ja, mb2 | — | — | — | — | All blocks | Chat response groups after BEGIN_CHAT_GROUPS. OpenJK looks for the exact section names OrderAccepted, GeneralGreetings, ResponseGreetings, Died, Killed, KilledHatedOne, KilledOnPurposeByLove, BelovedKilled, LovedOneKilledLovedOne, and Hatred (one chat line per line). %s and %a expand to the event's primary and alternate bot names. The chat buffer is limited to 8192 bytes, each line is limited to 128 characters, and a missing BEGIN_CHAT_GROUPS disables chatting even when chatability is 1.
