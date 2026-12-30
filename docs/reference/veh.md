# veh field reference

Repeated scalar keys use the **last** value. Numbered fields appear in template order. Block lists show their first index below.

Key | Aliases | Type | Games | Limits | Default | Enum | Conditions | Repetition | Description
---|---|---|---|---|---|---|---|---|---
name | — | string | ja, swgl, mb2 | — | — | — | — | — | Unique name of the vehicle.
type | — | enum | ja, swgl, mb2 | — | — | [veh_types](../../Templates/enums/veh_types.json) | — | — | What kind of vehicle this is (vehicleType_t).
numHands | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | If 2, no weapons; if 1, one-handed weapons; if 0, two-handed weapons.
model | — | modelRef | ja, swgl, mb2 | — | — | — | — | — | Vehicle model (models/players/&lt;model>/model.glm).
skin | — | skinRef | ja, swgl, mb2 | — | — | — | — | — | Skin folder or pipe-separated skin preset list.
riderAnim | — | enum | ja, swgl, mb2 | — | — | [veh_rider_anims](../../Templates/enums/veh_rider_anims.json) | — | — | Animation the rider plays while mounted (animTable token).
gunswivelBone | — | string | ja, swgl, mb2 | — | — | — | — | — | Gun swivel bone (Jedi Academy single-player only).
lFinBone | — | string | ja, swgl, mb2 | — | — | — | — | — | Left fin bone (Jedi Academy single-player only).
rFinBone | — | string | ja, swgl, mb2 | — | — | — | — | — | Right fin bone (Jedi Academy single-player only).
droidNPC | — | fileRef | ja, swgl, mb2 | — | — | — | — | — | NPC to attach to the *droidunit tag, if the model has one.
g2radius | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Render radius (diameter) for the Ghoul2 model.
maxPassengers | — | int | ja, swgl, mb2 | Min 0, Max 10 | — | — | — | — | Maximum number of passengers the vehicle may carry.
hideRider | — | bool | ja, swgl, mb2 | — | — | — | — | — | Do not draw the rider and passengers.
killRiderOnDeath | — | bool | ja, swgl, mb2 | — | — | — | — | — | Kill the rider when the vehicle is destroyed.
lookPitch | — | float | ja, swgl, mb2 | — | — | — | — | — | How far the rider can look up and down off the vehicle's forward.
lookYaw | — | float | ja, swgl, mb2 | — | — | — | — | — | How far the rider can look left and right off the vehicle's forward.
length | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Body length used for movement traces.
width | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Body width used for movement traces.
height | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Body height used for movement traces.
centerOfGravity | — | vector3 | ja, swgl, mb2 | Min -1, Max 1 | — | — | — | — | Offset from origin as forward/right/up modifiers (-1 all the way back, 1 all the way forward).
speedMax | — | float | ja, swgl, mb2 | — | — | — | — | — | Top speed.
turboSpeed | — | float | ja, swgl, mb2 | — | — | — | — | — | Turbo/boost speed.
speedMin | — | float | ja, swgl, mb2 | — | — | — | — | — | If below zero, the vehicle can reverse.
speedIdle | — | float | ja, swgl, mb2 | — | — | — | — | — | Speed the vehicle drifts toward with no input.
accelIdle | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | How quickly speed rises toward speedIdle.
acceleration | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Acceleration while pressing the accelerator.
decelIdle | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | How quickly speed drops toward speedIdle with no input.
throttleSticks | — | bool | ja, swgl, mb2 | — | — | — | — | — | Keep the current speed unless turbo or brake is used.
strafePerc | — | float | ja, swgl, mb2 | — | — | — | — | — | Multiplier on current speed for strafing.
bankingSpeed | — | float | ja, swgl, mb2 | — | — | — | — | — | How quickly the vehicle pitches and rolls automatically.
rollLimit | — | float | ja, swgl, mb2 | — | — | — | — | — | How far the vehicle may roll to either side.
pitchLimit | — | float | ja, swgl, mb2 | — | — | — | — | — | How far the vehicle may pitch forward or backward.
braking | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Deceleration while pressing the decelerator.
mouseYaw | — | float | ja, swgl, mb2 | — | — | — | — | — | Mouse yaw sensitivity override.
mousePitch | — | float | ja, swgl, mb2 | — | — | — | — | — | Mouse pitch sensitivity override.
turningSpeed | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | How quickly the vehicle turns.
turnWhenStopped | — | bool | ja, swgl, mb2 | — | — | — | — | — | Whether the vehicle can turn while not moving.
traction | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | How much command input affects velocity.
friction | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | How much velocity is lost on its own.
maxSlope | — | float | ja, swgl, mb2 | — | — | — | — | — | Maximum slope the vehicle can climb under control.
speedDependantTurning | — | bool | ja, swgl, mb2 | — | — | — | — | — | Vehicle turns faster the faster it is moving.
turboDuration | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | How long turbo lasts.
turboRecharge | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | How long turbo takes to recharge.
landingHeight | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Maximum height before the ship starts auto-landing.
hoverHeight | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Hover height; 0 means a ground vehicle.
hoverStrength | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | How hard the vehicle pushes off the ground below hover height.
waterProof | — | bool | ja, swgl, mb2 | — | — | — | — | — | Can drive underwater.
bouyancy | — | float | ja, swgl, mb2 | — | — | — | — | — | How high the vehicle floats in water (1 is neutral buoyancy).
gravity | — | int | ja, swgl, mb2 | — | — | — | — | — | Gravity applied to the vehicle (normal is 800).
mass | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Mass for momentum and impact force (player mass is 10).
armor | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Total points of damage the vehicle can take.
shields | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Energy shield points.
shieldRechargeMS | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Milliseconds per point of shield recharge.
toughness | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Modifies incoming damage (1.0 is normal, 0.5 is half).
malfunctionArmorLevel | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Start malfunctioning when armor drops to or below this value.
surfDestruction | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Whether parts of the vehicle can be torn off on impact.
health_front | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Health of the front area.
health_back | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Health of the rear area.
health_right | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Health of the right area.
health_left | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Health of the left area.
explosionRadius | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | Blast radius when the vehicle explodes.
explosionDamage | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Damage caused when the vehicle explodes.
explosionDelay | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | How long the vehicle burns before exploding.
flammable | — | bool | ja, swgl, mb2 | — | — | — | — | — | Whether the vehicle catches fire before exploding.
noFireball | — | bool | mb2 | — | — | — | — | — | Movie Battles II: disable the death fireball effect.
NoDamageWalls | — | bool | mb2 | — | — | — | — | — | Movie Battles II: colliding with walls does no damage.
weap1 | — | fileRef | ja, swgl, mb2 | — | — | — | — | — | Vehicle weapon (.vwp) fired with fire.
weap1Delay | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Delay between primary weapon shots.
weap1Link | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Whether the primary weapon muzzles can be linked.
weap1Aim | — | bool | ja, swgl, mb2 | — | — | — | — | — | Auto-aim primary shots at the thing under the crosshair.
weap1AmmoMax | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Maximum primary weapon ammo.
weap1AmmoRechargeMS | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Milliseconds per unit of primary ammo recharged.
weap1SoundNoAmmo | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Sound played when firing the primary weapon with no ammo.
weap2 | — | fileRef | ja, swgl, mb2 | — | — | — | — | — | Vehicle weapon (.vwp) fired with alt-fire.
weap2Delay | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Delay between secondary weapon shots.
weap2Link | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Whether the secondary weapon muzzles can be linked.
weap2Aim | — | bool | ja, swgl, mb2 | — | — | — | — | — | Auto-aim secondary shots at the thing under the crosshair.
weap2AmmoMax | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Maximum secondary weapon ammo.
weap2AmmoRechargeMS | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Milliseconds per unit of secondary ammo recharged.
weap2SoundNoAmmo | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Sound played when firing the secondary weapon with no ammo.
weapMuzzle1 | — | fileRef | ja, swgl, mb2 | — | — | — | — | — | Weapon fired from muzzle 1 (must be one of the vehicle's weapons).
weapMuzzle2 | — | fileRef | ja, swgl, mb2 | — | — | — | — | — | Weapon fired from muzzle 2 (must be one of the vehicle's weapons).
weapMuzzle3 | — | fileRef | ja, swgl, mb2 | — | — | — | — | — | Weapon fired from muzzle 3 (must be one of the vehicle's weapons).
weapMuzzle4 | — | fileRef | ja, swgl, mb2 | — | — | — | — | — | Weapon fired from muzzle 4 (must be one of the vehicle's weapons).
weapMuzzle5 | — | fileRef | ja, swgl, mb2 | — | — | — | — | — | Weapon fired from muzzle 5 (must be one of the vehicle's weapons).
weapMuzzle6 | — | fileRef | ja, swgl, mb2 | — | — | — | — | — | Weapon fired from muzzle 6 (must be one of the vehicle's weapons).
weapMuzzle7 | — | fileRef | ja, swgl, mb2 | — | — | — | — | — | Weapon fired from muzzle 7 (must be one of the vehicle's weapons).
weapMuzzle8 | — | fileRef | ja, swgl, mb2 | — | — | — | — | — | Weapon fired from muzzle 8 (must be one of the vehicle's weapons).
weapMuzzle9 | — | fileRef | ja, swgl, mb2 | — | — | — | — | — | Weapon fired from muzzle 9 (must be one of the vehicle's weapons).
weapMuzzle10 | — | fileRef | ja, swgl, mb2 | — | — | — | — | — | Weapon fired from muzzle 10 (must be one of the vehicle's weapons).
turret1Weap | — | fileRef | ja, swgl, mb2 | — | — | — | — | — | Vehicle weapon (.vwp) used by turret 1.
turret1Delay | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Delay between turret 1 shots.
turret1AmmoMax | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Maximum turret 1 ammo.
turret1AmmoRechargeMS | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Milliseconds per unit of turret 1 ammo recharged.
turret1YawBone | — | string | ja, swgl, mb2 | — | — | — | — | — | Model bone used for turret 1 yaw.
turret1PitchBone | — | string | ja, swgl, mb2 | — | — | — | — | — | Model bone used for turret 1 pitch.
turret1YawAxis | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Axis on the yaw bone the yaw angles apply to.
turret1PitchAxis | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Axis on the pitch bone the pitch angles apply to.
turret1ClampYawL | — | float | ja, swgl, mb2 | — | — | — | — | — | How far turret 1 may turn left.
turret1ClampYawR | — | float | ja, swgl, mb2 | — | — | — | — | — | How far turret 1 may turn right.
turret1ClampPitchU | — | float | ja, swgl, mb2 | — | — | — | — | — | How far turret 1 may tilt up.
turret1ClampPitchD | — | float | ja, swgl, mb2 | — | — | — | — | — | How far turret 1 may tilt down.
turret1Muzzle1 | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Ship muzzle index used for turret 1's first shot.
turret1Muzzle2 | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Ship muzzle index used for turret 1's second shot.
turret1TurnSpeed | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | How quickly turret 1 can turn.
turret1AI | — | bool | ja, swgl, mb2 | — | — | — | — | — | Turret 1 auto-targets enemies when unmanned.
turret1AILead | — | bool | ja, swgl, mb2 | — | — | — | — | — | Turret 1 AI leads moving targets.
turret1AIRange | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | How far turret 1 AI looks for enemies.
turret1PassengerNum | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Passenger that controls turret 1 (overrides AI).
turret1GunnerViewTag | — | string | ja, swgl, mb2 | — | — | — | — | — | Model tag used for the turret 1 gunner view origin.
turret2Weap | — | fileRef | ja, swgl, mb2 | — | — | — | — | — | Vehicle weapon (.vwp) used by turret 2.
turret2Delay | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Delay between turret 2 shots.
turret2AmmoMax | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Maximum turret 2 ammo.
turret2AmmoRechargeMS | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Milliseconds per unit of turret 2 ammo recharged.
turret2YawBone | — | string | ja, swgl, mb2 | — | — | — | — | — | Model bone used for turret 2 yaw.
turret2PitchBone | — | string | ja, swgl, mb2 | — | — | — | — | — | Model bone used for turret 2 pitch.
turret2YawAxis | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Axis on the yaw bone the yaw angles apply to.
turret2PitchAxis | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Axis on the pitch bone the pitch angles apply to.
turret2ClampYawL | — | float | ja, swgl, mb2 | — | — | — | — | — | How far turret 2 may turn left.
turret2ClampYawR | — | float | ja, swgl, mb2 | — | — | — | — | — | How far turret 2 may turn right.
turret2ClampPitchU | — | float | ja, swgl, mb2 | — | — | — | — | — | How far turret 2 may tilt up.
turret2ClampPitchD | — | float | ja, swgl, mb2 | — | — | — | — | — | How far turret 2 may tilt down.
turret2Muzzle1 | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Ship muzzle index used for turret 2's first shot.
turret2Muzzle2 | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Ship muzzle index used for turret 2's second shot.
turret2TurnSpeed | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | How quickly turret 2 can turn.
turret2AI | — | bool | ja, swgl, mb2 | — | — | — | — | — | Turret 2 auto-targets enemies when unmanned.
turret2AILead | — | bool | ja, swgl, mb2 | — | — | — | — | — | Turret 2 AI leads moving targets.
turret2AIRange | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | How far turret 2 AI looks for enemies.
turret2PassengerNum | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Passenger that controls turret 2 (overrides AI).
turret2GunnerViewTag | — | string | ja, swgl, mb2 | — | — | — | — | — | Model tag used for the turret 2 gunner view origin.
radarIcon | — | shaderRef | ja, swgl, mb2 | — | — | — | — | — | Icon shown on the radar in multiplayer.
dmgIndicFrame | — | shaderRef | ja, swgl, mb2 | — | — | — | — | — | Image used for the frame of the damage indicator.
dmgIndicShield | — | shaderRef | ja, swgl, mb2 | — | — | — | — | — | Image used for the shield of the damage indicator.
dmgIndicBackground | — | shaderRef | ja, swgl, mb2 | — | — | — | — | — | Image used for the background of the damage indicator.
icon_front | — | shaderRef | ja, swgl, mb2 | — | — | — | — | — | Image used for the front of the ship on the damage indicator.
icon_back | — | shaderRef | ja, swgl, mb2 | — | — | — | — | — | Image used for the back of the ship on the damage indicator.
icon_right | — | shaderRef | ja, swgl, mb2 | — | — | — | — | — | Image used for the right of the ship on the damage indicator.
icon_left | — | shaderRef | ja, swgl, mb2 | — | — | — | — | — | Image used for the left of the ship on the damage indicator.
crosshairShader | — | shaderRef | ja, swgl, mb2 | — | — | — | — | — | Image used as the vehicle crosshair.
shieldShader | — | shaderRef | ja, swgl, mb2 | — | — | — | — | — | Shader drawn for the shield shell.
exhaustFX | — | effectRef | ja, swgl, mb2 | — | — | — | — | — | Exhaust effect played from *exhaust bolts.
turboFX | — | effectRef | ja, swgl, mb2 | — | — | — | — | — | Exhaust effect played while boosting.
turboStartFX | — | effectRef | ja, swgl, mb2 | — | — | — | — | — | Effect played when boosting starts.
trailFX | — | effectRef | ja, swgl, mb2 | — | — | — | — | — | Trail effect played from *trail bolts.
impactFX | — | effectRef | ja, swgl, mb2 | — | — | — | — | — | Effect played when bumping into something.
explodeFX | — | effectRef | ja, swgl, mb2 | — | — | — | — | — | Effect played when the vehicle explodes.
wakeFX | — | effectRef | ja, swgl, mb2 | — | — | — | — | — | Effect played when crossing water.
dmgFX | — | effectRef | ja, swgl, mb2 | — | — | — | — | — | Effect played when taking heavy damage.
injureFX | — | effectRef | ja, swgl, mb2 | — | — | — | — | — | Effect played when a surface is partially damaged.
noseFX | — | effectRef | ja, swgl, mb2 | — | — | — | — | — | Effect for the nose piece flying off.
lwingFX | — | effectRef | ja, swgl, mb2 | — | — | — | — | — | Effect for the left wing piece flying off.
rwingFX | — | effectRef | ja, swgl, mb2 | — | — | — | — | — | Effect for the right wing piece flying off.
armorLowFX | — | effectRef | ja, swgl, mb2 | — | — | — | — | — | Jedi Academy single-player effect played when armor is low (not read by Movie Battles II).
armorGoneFX | — | effectRef | ja, swgl, mb2 | — | — | — | — | — | Jedi Academy single-player effect played when armor is gone (not read by Movie Battles II).
soundOn | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Sound played when getting on the vehicle.
soundOff | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Sound played when getting off the vehicle.
soundLoop | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Sound looped while riding.
soundTakeOff | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Sound played when the ship takes off.
soundEngineStart | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Sound played when the thrusters first activate.
soundSpin | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Sound looped while spiraling out of control.
soundTurbo | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Sound played when turbo engages.
soundHyper | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Sound played when entering hyperspace.
soundLand | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Sound played when the ship lands.
soundFlyBy | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Sound played when the vehicle buzzes the player.
soundFlyBy2 | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Alternate sound played when the vehicle buzzes the player.
soundShift1 | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Sound played when accelerating.
soundShift2 | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Sound played when accelerating.
soundShift3 | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Sound played when decelerating.
soundShift4 | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Sound played when decelerating.
cameraOverride | — | bool | ja, swgl, mb2 | — | — | — | — | — | Use the third-person camera override values below.
cameraRange | — | float | ja, swgl, mb2 | Min 0 | — | — | — | — | How far back the camera sits (normal is 80).
cameraVertOffset | — | float | ja, swgl, mb2 | — | — | — | — | — | How high above the vehicle origin the camera sits (normal is 16).
cameraHorzOffset | — | float | ja, swgl, mb2 | — | — | — | — | — | How far left/right of the vehicle origin the camera sits (normal is 0).
cameraPitchOffset | — | float | ja, swgl, mb2 | — | — | — | — | — | Modifier on the camera pitch (up/down angle).
cameraFOV | — | float | ja, swgl, mb2 | — | — | — | — | — | Third-person camera field of view (default is 80).
cameraAlpha | — | float | ja, swgl, mb2 | — | — | — | — | — | Fade the vehicle to this alpha when it blocks the crosshair.
cameraPitchDependantVertOffset | — | bool | ja, swgl, mb2 | — | — | — | — | — | Use the pitch-dependent vertical camera offset.
firstPersonCameraMode | — | int | mb2 | — | — | — | — | — | Movie Battles II first-person camera mode (0 off, 1 eyeview, 2 offset).
firstPersonCameraRange | — | float | mb2 | — | — | — | — | — | MBII first-person camera range.
firstPersonCameraVertOffset | — | float | mb2 | — | — | — | — | — | MBII first-person camera vertical offset.
firstPersonCameraHorzOffset | — | float | mb2 | — | — | — | — | — | Movie Battles II first-person camera horizontal offset (normal is 0).
firstPersonCameraPitchOffset | — | float | mb2 | — | — | — | — | — | Movie Battles II first-person camera pitch modifier.
firstPersonCameraFOV | — | float | mb2 | — | — | — | — | — | Movie Battles II first-person camera field of view (default is 80).
firstPersonHideBone1 | — | string | mb2 | — | — | — | — | — | Bone hidden in Movie Battles II first-person view.
firstPersonHideBone2 | — | string | mb2 | — | — | — | — | — | Bone hidden in Movie Battles II first-person view.
firstPersonHideBone3 | — | string | mb2 | — | — | — | — | — | Bone hidden in Movie Battles II first-person view.
firstPersonHideBone4 | — | string | mb2 | — | — | — | — | — | Bone hidden in Movie Battles II first-person view.
VehicleScale | — | int | mb2 | Min 0 | — | — | — | — | Movie Battles II vehicle scale percentage (default 100).
lExhaustTag | — | string | ja, swgl, mb2 | — | — | — | — | — | Left exhaust tag (Jedi Academy single-player only).
rExhaustTag | — | string | ja, swgl, mb2 | — | — | — | — | — | Right exhaust tag (Jedi Academy single-player only).
AllWeaponsDoDamageToArmor | — | bool | mb2 | — | — | — | — | — | MBII: all weapons damage vehicle armor directly.
AllWeaponsDoDamageToShields | — | bool | mb2 | — | — | — | — | — | MBII: all weapons damage vehicle shields.
CantKnockoutShields | — | bool | mb2 | — | — | — | — | — | MBII: shields cannot be knocked out.
MBFstopaltfiring | — | int | mb2 | Min 0 | — | — | — | — | Movie Battles II vehicleMode_t bitfield where alt-fire is disabled.
PlayerAsVehicleEject | — | bool | mb2 | — | — | — | — | — | Movie Battles II: allows ejecting from custom FA vehicles players auto-board at spawn (unless VH_DEKA).
ResistsMarking | — | bool | mb2 | — | — | — | — | — | MBII: vehicle cannot be marked.
RamDamage | — | int | mb2 | Min 0 | — | — | — | — | MBII damage dealt by ramming.
SpeedMultiplierForRamDamage | — | float | mb2 | — | — | — | — | — | MBII speed multiplier applied to ram damage.
MBFstopprimaryfiring | — | int | mb2 | Min 0 | — | — | — | — | Movie Battles II vehicleMode_t bitfield where primary firing is disabled.
MBFdisableshields | — | int | mb2 | Min 0 | — | — | — | — | Movie Battles II vehicleMode_t bitfield where shields are disabled.
HanHack | — | bool | mb2 | — | — | — | — | — | Movie Battles II Han hack flag.
GroundTrace | — | int | mb2 | — | — | — | — | — | Movie Battles II: used by droidekas and allows swoops/fighters to keep their base ground physics.
fuelMax | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | How much fuel the vehicle can hold.
fuelRate | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | How quickly the vehicle uses fuel.
visibility | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Radius for sight alerts.
loudness | — | int | ja, swgl, mb2 | Min 0 | — | — | — | — | Radius for sound alerts.
Pattern ^turret$ | — | string | ja, swgl, mb2 | — | — | — | — | — | Annotation line in some vehicle files; ignored by the game.
Pattern ^turret[0-9]+[A-Za-z0-9_]*$ | — | string | ja, swgl, mb2 | — | — | — | — | — | Additional turret field from a modded vehicle file.
Pattern ^sound[A-Za-z0-9_]+$ | — | soundRef | ja, swgl, mb2 | — | — | — | — | — | Additional sound field from a modded vehicle file.
Pattern ^weapMuzzle[0-9]+$ | — | fileRef | ja, swgl, mb2 | — | — | — | — | — | Additional weapon muzzle assignment.
