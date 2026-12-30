# sab field reference

Repeated scalar keys use the **last** value. Numbered fields appear in template order. Block lists show their first index below.

Key | Aliases | Type | Games | Limits | Default | Enum | Conditions | Repetition | Description
---|---|---|---|---|---|---|---|---|---
name | — | string | ja, swgl, mb2 | — | — | — | — | — | Display name of the saber hilt (supports color codes).
saberType | — | enum | ja, swgl, mb2 | — | — | [sab_saber_types](../../Templates/enums/sab_saber_types.json) | — | — | Kind of lightsaber: single blade, staff/double, dual, sith sword, or none.
saberModel | — | modelRef | ja, swgl, mb2 | — | — | — | — | — | Ghoul2 hilt model (.glm).
customSkin | — | skinRef | ja, swgl, mb2 | — | — | — | — | — | Optional .skin file applied to the hilt model.
saberStyle | — | enum | ja, swgl, mb2 | — | — | [sab_saber_styles](../../Templates/enums/sab_saber_styles.json) | — | — | Locks the saber to a single combat style, if any.
singleBladeStyle | — | enum | ja, swgl, mb2 | — | — | [sab_saber_styles](../../Templates/enums/sab_saber_styles.json) | — | — | Style used when only the first blade is active (staff/dual sabers).
saberStyleLearned | — | enumFlags | ja, swgl, mb2 | — | — | [sab_saber_styles](../../Templates/enums/sab_saber_styles.json) | — | All occurrences | Style learned when this saber is equipped.
saberStyleForbidden | — | enumFlags | ja, swgl, mb2 | — | — | [sab_saber_styles](../../Templates/enums/sab_saber_styles.json) | — | All occurrences | Saber style that cannot be used with this hilt.
numBlades | — | int | ja, swgl, mb2 | Min 1, Max 8 | — | — | — | — | How many blades the hilt has (1-8).
saberLength | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Length of the first blade in game units.
saberLength2 | — | float | ja, swgl, mb2 | Min 0 | — | — | VisibleWhen {"Field":"numBlades","OneOf":["2","3","4","5","6","7","8"]} | — | Length of blade 2 in game units.
saberLength3 | — | float | ja, swgl, mb2 | Min 0 | — | — | VisibleWhen {"Field":"numBlades","OneOf":["3","4","5","6","7","8"]} | — | Length of blade 3 in game units.
saberLength4 | — | float | ja, swgl, mb2 | Min 0 | — | — | VisibleWhen {"Field":"numBlades","OneOf":["4","5","6","7","8"]} | — | Length of blade 4 in game units.
saberLength5 | — | float | ja, swgl, mb2 | Min 0 | — | — | VisibleWhen {"Field":"numBlades","OneOf":["5","6","7","8"]} | — | Length of blade 5 in game units.
saberLength6 | — | float | ja, swgl, mb2 | Min 0 | — | — | VisibleWhen {"Field":"numBlades","OneOf":["6","7","8"]} | — | Length of blade 6 in game units.
saberLength7 | — | float | ja, swgl, mb2 | Min 0 | — | — | VisibleWhen {"Field":"numBlades","OneOf":["7","8"]} | — | Length of blade 7 in game units.
saberLength8 | — | float | mb2 | Min 0 | — | — | VisibleWhen {"Field":"numBlades","OneOf":["8"]} | — | Length of blade 8 in game units. Movie Battles II supports an eighth blade slot; OpenJK stops at seven.
saberRadius | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Width of the first blade.
saberRadius2 | — | float | ja, swgl, mb2 | Min 0 | — | — | VisibleWhen {"Field":"numBlades","OneOf":["2","3","4","5","6","7","8"]} | — | Width of blade 2.
saberRadius3 | — | float | ja, swgl, mb2 | Min 0 | — | — | VisibleWhen {"Field":"numBlades","OneOf":["3","4","5","6","7","8"]} | — | Width of blade 3.
saberRadius4 | — | float | ja, swgl, mb2 | Min 0 | — | — | VisibleWhen {"Field":"numBlades","OneOf":["4","5","6","7","8"]} | — | Width of blade 4.
saberRadius5 | — | float | ja, swgl, mb2 | Min 0 | — | — | VisibleWhen {"Field":"numBlades","OneOf":["5","6","7","8"]} | — | Width of blade 5.
saberRadius6 | — | float | ja, swgl, mb2 | Min 0 | — | — | VisibleWhen {"Field":"numBlades","OneOf":["6","7","8"]} | — | Width of blade 6.
saberRadius7 | — | float | ja, swgl, mb2 | Min 0 | — | — | VisibleWhen {"Field":"numBlades","OneOf":["7","8"]} | — | Width of blade 7.
saberRadius8 | — | float | mb2 | Min 0 | — | — | VisibleWhen {"Field":"numBlades","OneOf":["8"]} | — | Width of blade 8. Movie Battles II supports an eighth blade slot; OpenJK stops at seven.
saberColor | — | enum | ja, swgl, mb2 | — | — | [sab_saber_colors](../../Templates/enums/sab_saber_colors.json) | — | — | Color of the first blade.
saberColor2 | — | enum | ja, swgl, mb2 | — | — | [sab_saber_colors](../../Templates/enums/sab_saber_colors.json) | VisibleWhen {"Field":"numBlades","OneOf":["2","3","4","5","6","7","8"]} | — | Color of blade 2.
saberColor3 | — | enum | ja, swgl, mb2 | — | — | [sab_saber_colors](../../Templates/enums/sab_saber_colors.json) | VisibleWhen {"Field":"numBlades","OneOf":["3","4","5","6","7","8"]} | — | Color of blade 3.
saberColor4 | — | enum | ja, swgl, mb2 | — | — | [sab_saber_colors](../../Templates/enums/sab_saber_colors.json) | VisibleWhen {"Field":"numBlades","OneOf":["4","5","6","7","8"]} | — | Color of blade 4.
saberColor5 | — | enum | ja, swgl, mb2 | — | — | [sab_saber_colors](../../Templates/enums/sab_saber_colors.json) | VisibleWhen {"Field":"numBlades","OneOf":["5","6","7","8"]} | — | Color of blade 5.
saberColor6 | — | enum | ja, swgl, mb2 | — | — | [sab_saber_colors](../../Templates/enums/sab_saber_colors.json) | VisibleWhen {"Field":"numBlades","OneOf":["6","7","8"]} | — | Color of blade 6.
saberColor7 | — | enum | ja, swgl, mb2 | — | — | [sab_saber_colors](../../Templates/enums/sab_saber_colors.json) | VisibleWhen {"Field":"numBlades","OneOf":["7","8"]} | — | Color of blade 7.
saberColor8 | — | enum | mb2 | — | — | [sab_saber_colors](../../Templates/enums/sab_saber_colors.json) | VisibleWhen {"Field":"numBlades","OneOf":["8"]} | — | Color of blade 8. Movie Battles II supports an eighth blade slot; OpenJK stops at seven.
saberColorRGB | — | enum | swgl | — | — | [sab_saber_colors](../../Templates/enums/sab_saber_colors.json) | — | — | SWGL singleplayer reads a named saber color and forces RGB coloring.
saberColorRGB2 | — | enum | swgl | — | — | [sab_saber_colors](../../Templates/enums/sab_saber_colors.json) | VisibleWhen {"Field":"numBlades","OneOf":["2","3","4","5","6","7","8"]} | — | SWGL singleplayer reads a named saber color and forces RGB coloring.
saberColorRGB3 | — | enum | swgl | — | — | [sab_saber_colors](../../Templates/enums/sab_saber_colors.json) | VisibleWhen {"Field":"numBlades","OneOf":["3","4","5","6","7","8"]} | — | SWGL singleplayer reads a named saber color and forces RGB coloring.
saberColorRGB4 | — | enum | swgl | — | — | [sab_saber_colors](../../Templates/enums/sab_saber_colors.json) | VisibleWhen {"Field":"numBlades","OneOf":["4","5","6","7","8"]} | — | SWGL singleplayer reads a named saber color and forces RGB coloring.
saberColorRGB5 | — | enum | swgl | — | — | [sab_saber_colors](../../Templates/enums/sab_saber_colors.json) | VisibleWhen {"Field":"numBlades","OneOf":["5","6","7","8"]} | — | SWGL singleplayer reads a named saber color and forces RGB coloring.
saberColorRGB6 | — | enum | swgl | — | — | [sab_saber_colors](../../Templates/enums/sab_saber_colors.json) | VisibleWhen {"Field":"numBlades","OneOf":["6","7","8"]} | — | SWGL singleplayer reads a named saber color and forces RGB coloring.
saberColorRGB7 | — | enum | swgl | — | — | [sab_saber_colors](../../Templates/enums/sab_saber_colors.json) | VisibleWhen {"Field":"numBlades","OneOf":["7","8"]} | — | SWGL singleplayer reads a named saber color and forces RGB coloring.
bladeEffect | — | effectRef | ja, swgl, mb2 | — | — | — | — | — | Effect played along the first blade.
bladeEffect2 | — | effectRef | ja, swgl, mb2 | — | — | — | — | — | Effect played along the second blade.
trailStyle | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Blade trail style (0-2).
trailStyle2 | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Trail style for the second blade.
bladeStyle2Start | — | bool | ja, swgl, mb2 | — | — | — | — | — | Start in the second blade style (dual/staff sabers).
darksaber | — | bool | mb2 | — | — | — | — | — | Use Darksaber blade behavior.
unstable | — | bool | mb2 | — | — | — | — | — | Use unstable blade visual behavior.
noBlade | — | bool | ja, swgl, mb2 | — | — | — | — | — | Hide the first blade.
noBlade2 | — | bool | ja, swgl, mb2 | — | — | — | — | — | Hide the second blade.
disabledBladeIsHot | — | bool | mb2 | — | — | — | — | — | Movie Battles II: a disabled blade still glows hot.
disabledBladeIsHot2 | — | bool | mb2 | — | — | — | — | — | Movie Battles II: a disabled second blade still glows hot.
DamageScale | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Damage multiplier for the primary blade style.
damageScale2 | — | float | ja, swgl, mb2 | Min 0 | — | — | VisibleWhen {"Field":"numBlades","OneOf":["2","3","4","5","6","7","8"]} | — | Damage multiplier for the secondary blade style (blades at or after bladeStyle2Start).
AnimSpeedScale | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Attack animation speed multiplier.
KnockBackScale | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Knockback multiplier on hits.
knockbackScale2 | — | float | ja, swgl, mb2 | Min 0 | — | — | VisibleWhen {"Field":"numBlades","OneOf":["2","3","4","5","6","7","8"]} | — | Knockback multiplier for the second blade style.
moveSpeedScale | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Movement speed multiplier while held.
transitionDamage | — | bool | ja, swgl, mb2 | — | — | — | — | — | Enable transition-damage behavior while changing blade styles.
transitionDamage2 | — | bool | ja, swgl, mb2 | — | — | — | VisibleWhen {"Field":"numBlades","OneOf":["2","3","4","5","6","7","8"]} | — | Enable transition-damage behavior for the second blade style.
returnDamage | — | bool | ja, swgl, mb2 | — | — | — | — | — | Returning saber throw continues to deal damage.
SplashRadius | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Radius of splash damage.
SplashDamage | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Splash damage dealt on hit (parsed as an integer by the game).
SplashKnockback | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Splash knockback on hit.
splashRadius2 | — | float | ja, swgl, mb2 | Min 0 | — | — | VisibleWhen {"Field":"numBlades","OneOf":["2","3","4","5","6","7","8"]} | — | Splash radius for the second blade style.
splashDamage2 | — | int | ja, swgl, mb2 | Min 0 | — | — | VisibleWhen {"Field":"numBlades","OneOf":["2","3","4","5","6","7","8"]} | — | Splash damage for the second blade style.
splashKnockback2 | — | float | ja, swgl, mb2 | Min 0 | — | — | VisibleWhen {"Field":"numBlades","OneOf":["2","3","4","5","6","7","8"]} | — | Splash knockback for the second blade style.
maxChain | — | int | ja, swgl, mb2 | — | — | — | — | — | How many moves can be chained in a row (-1 infinite, 0 default).
forceRestrict | — | enumFlags | ja, swgl, mb2 | — | — | [force_powers](../../Templates/enums/force_powers.json), [force_powers_mb2](../../Templates/enums/force_powers_mb2.json), [force_powers_swgl](../../Templates/enums/force_powers_swgl.json) | — | All occurrences | Force power restricted while this saber is used (for example FP_LEVITATION).
lockBonus | — | int | ja, swgl, mb2 | — | — | — | — | — | Saber lock strength modifier.
parryBonus | — | int | ja, swgl, mb2 | — | — | — | — | — | Parry strength modifier.
breakParryBonus | — | int | ja, swgl, mb2 | — | — | — | — | — | Ability to break an opponent's parry.
breakParryBonus2 | — | int | ja, swgl, mb2 | — | — | — | — | — | Ability to break an opponent's parry with the second blade style.
disarmBonus | — | int | ja, swgl, mb2 | — | — | — | — | — | Disarm chance modifier.
disarmBonus2 | — | int | ja, swgl, mb2 | — | — | — | — | — | Disarm chance modifier for the second blade style.
forceBlocking | — | bool | mb2 | — | — | — | — | — | Force blocking behavior flag.
twoHanded | — | bool | ja, swgl, mb2 | — | — | — | — | — | Requires two hands; restricts force powers and improves locks/parries.
noDeflect | — | bool | swgl | — | — | — | — | — | Disable deflection in SWGL singleplayer.
blocking | — | bool | ja, swgl, mb2 | — | — | — | — | — | Whether the user tries to block incoming shots with this saber.
alwaysBlock | — | bool | ja, swgl, mb2 | — | — | — | — | — | Always block incoming attacks.
alwaysBlock2 | — | bool | ja, swgl, mb2 | — | — | — | — | — | Always block incoming attacks with the second blade style.
blasterBlocking | — | bool | mb2 | — | — | — | — | — | Allows deflecting blaster bolts.
boltToWrist | — | bool | ja, swgl, mb2 | — | — | — | — | — | Attach the hilt to the wrist.
lockable | — | bool | ja, swgl, mb2 | — | — | — | — | — | Can be locked in a saber lock.
throwable | — | bool | ja, swgl, mb2 | — | — | — | — | — | Can be thrown in saber throw.
disarmable | — | bool | ja, swgl, mb2 | — | — | — | — | — | Can be disarmed (dropped).
singleBladeThrowable | — | bool | ja, swgl, mb2 | — | — | — | — | — | Can be thrown when only the first blade is active.
brokenSaber1 | — | fileRef | ja, swgl, mb2 | — | — | — | — | — | Saber entry used in the right hand when this saber breaks.
brokenSaber2 | — | fileRef | ja, swgl, mb2 | — | — | — | — | — | Saber entry used in the left hand when this saber breaks.
onInWater | — | bool | ja, swgl, mb2 | — | — | — | — | — | Active in water.
noManualDeactivate | — | bool | ja, swgl, mb2 | — | — | — | — | — | Prevents manually deactivating the first blade.
noManualDeactivate2 | — | bool | ja, swgl, mb2 | — | — | — | — | — | Prevents manually deactivating the second blade.
noIdleEffect | — | bool | ja, swgl, mb2 | — | — | — | — | — | Disable the idle blade effect.
noIdleEffect2 | — | bool | ja, swgl, mb2 | — | — | — | — | — | Disable the second blade's idle effect.
noWallMarks | — | bool | ja, swgl, mb2 | — | — | — | — | — | Disable wall marks.
noWallMarks2 | — | bool | ja, swgl, mb2 | — | — | — | — | — | Disable wall marks for the second blade.
noClashFlare | — | bool | ja, swgl, mb2 | — | — | — | — | — | Disable clash flare effects.
noClashFlare2 | — | bool | ja, swgl, mb2 | — | — | — | — | — | Disable clash flare effects for the second blade.
noDlight | — | bool | ja, swgl, mb2 | — | — | — | — | — | Disable dynamic light.
noDlight2 | — | bool | ja, swgl, mb2 | — | — | — | — | — | Disable dynamic light for the second blade.
noBladeEffects | — | bool | mb2 | — | — | — | — | — | Disable blade effects.
noBladeEffects2 | — | bool | mb2 | — | — | — | — | — | Disable blade effects for the second blade.
noDismemberment | — | bool | ja, swgl, mb2 | — | — | — | — | — | Disable dismemberment.
noDismemberment2 | — | bool | ja, swgl, mb2 | — | — | — | — | — | Disable dismemberment for the second blade.
noG2Marks | — | bool | mb2 | — | — | — | — | — | Disable Ghoul2 marks.
noG2Marks2 | — | bool | mb2 | — | — | — | — | — | Disable Ghoul2 marks for the second blade.
useGoreConfig | — | bool | mb2 | — | — | — | — | — | Use the game's gore configuration.
useGoreConfig2 | — | bool | mb2 | — | — | — | — | — | Use the game's gore configuration for the second blade.
bounceOnWalls | — | bool | ja, swgl, mb2 | — | — | — | — | — | Bounce off walls when thrown.
noCartwheels | — | bool | ja, swgl, mb2 | — | — | — | — | — | Disable cartwheel moves.
noFlips | — | bool | ja, swgl, mb2 | — | — | — | — | — | Disable flip moves.
noRollStab | — | bool | ja, swgl, mb2 | — | — | — | — | — | Disable roll stabs.
noStabDown | — | bool | ja, swgl, mb2 | — | — | — | — | — | Disable downward stabs.
noWallFlips | — | bool | ja, swgl, mb2 | — | — | — | — | — | Disable wall flips.
noWallRuns | — | bool | ja, swgl, mb2 | — | — | — | — | — | Disable wall runs.
noWallGrab | — | bool | ja, swgl, mb2 | — | — | — | — | — | Disable wall grabs.
noRolls | — | bool | ja, swgl, mb2 | — | — | — | — | — | Disable rolls.
noKicks | — | bool | ja, swgl, mb2 | — | — | — | — | — | Disable kick moves.
noMirrorAttacks | — | bool | ja, swgl, mb2 | — | — | — | — | — | Disable mirrored attack animations.
noBackAttack | — | bool | ja, swgl, mb2 | — | — | — | — | — | Disable back attacks.
noPullAttack | — | bool | ja, swgl, mb2 | — | — | — | — | — | Disable pull attacks.
noBladeCortosisReaction | — | bool | mb2 | — | — | — | — | — | Disable cortosis blade reactions.
noBladeCortosisReaction2 | — | bool | mb2 | — | — | — | — | — | Disable cortosis blade reactions for the second blade.
notInMP | — | bool | ja, swgl, mb2 | — | — | — | — | — | Exclude the saber from multiplayer.
isOpenMode | — | bool | mb2 | — | — | — | — | — | Presence marks this saber as usable in Movie Battles II open mode (the value is ignored).
readyAnimOnlyTorso | — | bool | mb2 | — | — | — | — | — | Play the ready animation on the torso only.
readyAnim | — | string | ja, swgl, mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | Ready stance animation.
drawAnim | — | string | ja, swgl, mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | Draw animation.
flourishAnim | — | string | ja, swgl, mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | Flourish animation.
gloatAnim | — | string | ja, swgl, mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | Victory/gloat animation.
tauntAnim | — | string | ja, swgl, mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | Taunt animation.
bowAnim | — | string | ja, swgl, mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | Bow animation.
putawayAnim | — | string | ja, swgl, mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | Put away animation.
slapanim | — | string | mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | Slap/kick finisher animation.
meditateAnim | — | string | ja, swgl, mb2 | — | — | [animations](../../Templates/enums/animations.json), [animations_ja](../../Templates/enums/animations_ja.json) | — | — | Meditation animation.
jumpAtkFwdMove | — | string | ja, swgl, mb2 | — | — | — | — | — | Forward aerial attack move.
jumpAtkLeftMove | — | string | ja, swgl, mb2 | — | — | — | — | — | Left aerial attack move.
jumpAtkRightMove | — | string | ja, swgl, mb2 | — | — | — | — | — | Right aerial attack move.
jumpAtkUpMove | — | string | ja, swgl, mb2 | — | — | — | — | — | Upward aerial attack move.
jumpAtkBackMove | — | string | ja, swgl, mb2 | — | — | — | — | — | Backward aerial attack move.
lungeAtkMove | — | string | ja, swgl, mb2 | — | — | — | — | — | Lunge attack move.
kataMove | — | string | ja, swgl, mb2 | — | — | — | — | — | Special kata move.
g2MarksShader | — | shaderRef | ja, swgl, mb2 | — | — | — | — | — | Shader for the Ghoul2 mark left on hit targets.
g2MarksShader2 | — | shaderRef | ja, swgl, mb2 | — | — | — | — | — | Shader for the Ghoul2 mark left by the second blade.
g2WeaponMarkShader | — | shaderRef | ja, swgl, mb2 | — | — | — | — | — | Shader for the Ghoul2 mark left by the weapon.
g2WeaponMarkShader2 | — | shaderRef | ja, swgl, mb2 | — | — | — | — | — | Shader for the Ghoul2 weapon mark left by the second blade.
hitPersonEffect | — | effectRef | ja, swgl, mb2 | — | — | — | — | — | Effect played when hitting a person.
hitPersonEffect2 | — | effectRef | ja, swgl, mb2 | — | — | — | — | — | Effect played when the second blade hits a person.
hitOtherEffect | — | effectRef | ja, swgl, mb2 | — | — | — | — | — | Effect played when hitting world geometry.
hitOtherEffect2 | — | effectRef | ja, swgl, mb2 | — | — | — | — | — | Effect played when the second blade hits world geometry.
blockEffect | — | effectRef | ja, swgl, mb2 | — | — | — | — | — | Effect played when blocking.
blockEffect2 | — | effectRef | ja, swgl, mb2 | — | — | — | — | — | Effect played when the second blade blocks.
soundOn | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Sound played when activating the saber.
soundLoop | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Loop sound played while the saber is active.
soundOff | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Sound played when deactivating the saber.
hitSound1 | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Hit sound 1.
hitSound2 | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Hit sound 2.
hitSound3 | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Hit sound 3.
hit2Sound1 | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Hit sound 1 for the second blade.
hit2Sound2 | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Hit sound 2 for the second blade.
hit2Sound3 | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Hit sound 3 for the second blade.
swingSound1 | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Swing sound 1.
swingSound2 | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Swing sound 2.
swingSound3 | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Swing sound 3.
Spinsound | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Sound played while spinning.
blockSound1 | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Block sound 1.
blockSound2 | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Block sound 2.
blockSound3 | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Block sound 3.
block2Sound1 | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Block sound 1 for the second blade.
block2Sound2 | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Block sound 2 for the second blade.
block2Sound3 | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Block sound 3 for the second blade.
bounceSound1 | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Bounce sound 1.
bounceSound2 | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Bounce sound 2.
bounceSound3 | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Bounce sound 3.
bounce2Sound1 | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Bounce sound 1 for the second blade.
bounce2Sound2 | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Bounce sound 2 for the second blade.
bounce2Sound3 | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Bounce sound 3 for the second blade.
fallSound1 | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Fall sound 1.
fallSound2 | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Fall sound 2.
fallSound3 | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Fall sound 3.
