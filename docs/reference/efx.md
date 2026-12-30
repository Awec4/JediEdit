# efx field reference

Repeated scalar keys use the **last** value, except leading fields which use the first. Numbered fields appear in template order. Block lists show their first index below.

Key | Aliases | Type | Games | Limits | Default | Enum | Conditions | Repetition | Description
---|---|---|---|---|---|---|---|---|---
repeatDelay | — | int | ja, swgl, mb2 | Min 0 | — | — | Leading True | — | Milliseconds between repeats when the effect is played in a loop. The game reads this key only when it is the first one in the file.
Primitives | — | repeatedBlocks | ja, swgl, mb2 | MaxBlocks 24 | — | — | — | All blocks | —
Primitives.name | — | string | ja, swgl, mb2 | MaxLength 31 | — | — | — | — | Only a label for this primitive. The game stores at most 31 characters.
Primitives.shaders | shader | list | ja, swgl, mb2 | — | — | — | AppliesTo ["Particle","Line","Tail","Cylinder","Electricity","Decal","OrientedParticle","Flash"] | — | Materials or images to draw. The game picks one at random for each spawn.
Primitives.models | model | list | ja, swgl, mb2 | — | — | — | AppliesTo ["Emitter"] | — | Models to throw. The game picks one at random for each spawn.
Primitives.sounds | sound | list | ja, swgl, mb2 | — | — | — | AppliesTo ["Sound"] | — | Sounds to play. The game picks one at random for each spawn.
Primitives.playfx | — | list | ja, swgl, mb2 | — | — | — | AppliesTo ["FxRunner"] | — | Effects that this runner starts. One is picked at random for each spawn.
Primitives.impactfx | — | list | ja, swgl, mb2 | — | — | — | AppliesTo ["Particle","OrientedParticle","Tail","Emitter","Line","Electricity"] | — | Effects to start on impact.
Primitives.deathfx | — | list | ja, swgl, mb2 | — | — | — | AppliesTo ["Particle","OrientedParticle","Tail","Emitter"] | — | Effects to start when this primitive expires.
Primitives.emitfx | — | list | ja, swgl, mb2 | — | — | — | AppliesTo ["Emitter"] | — | Effects that the emitter leaves behind while it moves.
Primitives.count | — | range | ja, swgl, mb2 | — | — | — | — | — | Number of copies per effect. A second number picks a random count between the two. The default is 1.
Primitives.life | — | range | ja, swgl, mb2 | — | — | — | — | — | Lifetime in milliseconds. The default is 50.
Primitives.delay | — | range | ja, swgl, mb2 | — | — | — | — | — | Milliseconds before this primitive spawns.
Primitives.flags | flag | enumFlags | ja, swgl, mb2 | MaxTokens 7 | — | [effect_flags](../../Templates/enums/effect_flags.json), SpaceSeparated True | — | — | Behaviour after spawning.
Primitives.spawnFlags | spawnFlag | enumFlags | ja, swgl, mb2 | MaxTokens 7 | — | [effect_spawn_flags](../../Templates/enums/effect_spawn_flags.json), SpaceSeparated True | — | — | How position, direction and timing are chosen when this primitive spawns.
Primitives.origin | — | vectorRange | ja, swgl, mb2 | — | — | — | — | — | Offset from the effect as forward, right and up. Three more numbers give the other corner of a random range.
Primitives.origin2 | — | vectorRange | ja, swgl, mb2 | — | — | — | AppliesTo ["Line","Electricity","OrientedParticle"] | — | End point of a line or electricity, as an offset from the effect. For an oriented particle these are pitch, yaw and roll in degrees, used only when the effect is attached to a model.
Primitives.velocity | vel | vectorRange | ja, swgl, mb2 | — | — | — | AppliesTo ["Particle","OrientedParticle","Tail","Emitter"] | — | Speed in units per second.
Primitives.acceleration | accel | vectorRange | ja, swgl, mb2 | — | — | — | AppliesTo ["Particle","OrientedParticle","Tail","Emitter"] | — | Change of speed in units per second squared.
Primitives.gravity | — | range | ja, swgl, mb2 | — | — | — | AppliesTo ["Particle","OrientedParticle","Tail","Emitter"] | — | Vertical acceleration. Negative values pull down.
Primitives.radius | — | range | ja, swgl, mb2 | — | — | — | — | — | Radius for the sphere and cylinder spawn flags, and reach of a camera shake. The default is 10.
Primitives.height | — | range | ja, swgl, mb2 | — | — | — | — | — | Height for the sphere and cylinder spawn flags. The default is 10.
Primitives.rotation | — | range | ja, swgl, mb2 | — | — | — | AppliesTo ["Particle","OrientedParticle","Decal"] | — | Rotation in degrees at spawn.
Primitives.rotationDelta | — | range | ja, swgl, mb2 | — | — | — | AppliesTo ["Particle","OrientedParticle"] | — | How fast the rotation changes.
Primitives.angle | angles | vectorRange | ja, swgl, mb2 | — | — | — | AppliesTo ["Emitter"] | — | Angles of the model at spawn.
Primitives.angleDelta | — | vectorRange | ja, swgl, mb2 | — | — | — | AppliesTo ["Emitter"] | — | How fast the angles of the model change.
Primitives.bounce | intensity | range | ja, swgl, mb2 | — | — | — | AppliesTo ["Particle","OrientedParticle","Tail","Emitter","Electricity","CameraShake"] | — | How much speed is kept after a bounce, the strength of a camera shake, or how jagged electricity is. The default is 0.1.
Primitives.density | — | range | ja, swgl, mb2 | — | — | — | AppliesTo ["Emitter"] | — | Distance between emitted effects. The default is 10.
Primitives.variance | — | range | ja, swgl, mb2 | — | — | — | AppliesTo ["Emitter"] | — | Random change of the density. The default is 1.
Primitives.min | — | vectorRange | ja, swgl, mb2 | — | — | — | AppliesTo ["Particle","OrientedParticle","Tail","Emitter"] | — | Lower corner of the collision box for the useBBox flag.
Primitives.max | — | vectorRange | ja, swgl, mb2 | — | — | — | AppliesTo ["Particle","OrientedParticle","Tail","Emitter"] | — | Upper corner of the collision box for the useBBox flag.
Primitives.wind | — | range | ja, swgl, mb2 | — | — | — | AppliesTo [] | — | Accepted, but OpenJK does not apply wind.
Primitives.cullrange | — | int | ja, swgl, mb2 | — | — | — | AppliesTo [] | — | Accepted, but OpenJK does not use this distance.
Primitives.materialImpact | — | string | ja, swgl, mb2 | Regex shellsound | — | — | AppliesTo ["Emitter"] | — | The only known value is shellsound.
Primitives.rgb | — | block | ja, swgl, mb2 | — | — | — | AppliesTo ["Particle","Line","Tail","Cylinder","Electricity","Emitter","Decal","OrientedParticle","Light","Flash"] | — | —
Primitives.rgb.start | — | colorRange | ja, swgl, mb2 | — | — | — | — | — | Colour at spawn as red, green and blue from 0 to 1. A second colour picks a random one between the two. The game uses white when this is missing.
Primitives.rgb.end | — | colorRange | ja, swgl, mb2 | — | — | — | — | — | Colour at the end of the life. It only applies with a flag such as linear. The game uses white when this is missing.
Primitives.rgb.parm | parms | range | ja, swgl, mb2 | — | — | — | — | — | Setting for the nonlinear, wave and clamp flags. Nonlinear and clamp: percentage of the life at which the change starts or ends. Wave: frequency.
Primitives.rgb.flags | flag | enumFlags | ja, swgl, mb2 | MaxTokens 4 | — | [effect_transition_flags](../../Templates/enums/effect_transition_flags.json), SpaceSeparated True | — | — | How the value changes from start to end.
Primitives.alpha | — | block | ja, swgl, mb2 | — | — | — | AppliesTo ["Particle","Line","Tail","Cylinder","Electricity","Emitter","Decal","OrientedParticle","Flash"] | — | —
Primitives.alpha.start | — | range | ja, swgl, mb2 | — | — | — | — | — | Value at spawn. A second number picks a random value between the two. The game uses 1 when this is missing.
Primitives.alpha.end | — | range | ja, swgl, mb2 | — | — | — | — | — | Value at the end of the life. It only applies with a flag such as linear. The game uses 1 when this is missing.
Primitives.alpha.parm | parms | range | ja, swgl, mb2 | — | — | — | — | — | Setting for the nonlinear, wave and clamp flags. Nonlinear and clamp: percentage of the life at which the change starts or ends. Wave: frequency.
Primitives.alpha.flags | flag | enumFlags | ja, swgl, mb2 | MaxTokens 4 | — | [effect_transition_flags](../../Templates/enums/effect_transition_flags.json), SpaceSeparated True | — | — | How the value changes from start to end.
Primitives.size | width | block | ja, swgl, mb2 | — | — | — | AppliesTo ["Particle","Line","Tail","Cylinder","Electricity","Emitter","Decal","OrientedParticle","Light","Flash"] | — | —
Primitives.size.start | — | range | ja, swgl, mb2 | — | — | — | — | — | Value at spawn. A second number picks a random value between the two. The game uses 1 when this is missing.
Primitives.size.end | — | range | ja, swgl, mb2 | — | — | — | — | — | Value at the end of the life. It only applies with a flag such as linear. The game uses 1 when this is missing.
Primitives.size.parm | parms | range | ja, swgl, mb2 | — | — | — | — | — | Setting for the nonlinear, wave and clamp flags. Nonlinear and clamp: percentage of the life at which the change starts or ends. Wave: frequency.
Primitives.size.flags | flag | enumFlags | ja, swgl, mb2 | MaxTokens 4 | — | [effect_transition_flags](../../Templates/enums/effect_transition_flags.json), SpaceSeparated True | — | — | How the value changes from start to end.
Primitives.size2 | width2 | block | ja, swgl, mb2 | — | — | — | AppliesTo ["Cylinder"] | — | —
Primitives.size2.start | — | range | ja, swgl, mb2 | — | — | — | — | — | Value at spawn. A second number picks a random value between the two. The game uses 1 when this is missing.
Primitives.size2.end | — | range | ja, swgl, mb2 | — | — | — | — | — | Value at the end of the life. It only applies with a flag such as linear. The game uses 1 when this is missing.
Primitives.size2.parm | parms | range | ja, swgl, mb2 | — | — | — | — | — | Setting for the nonlinear, wave and clamp flags. Nonlinear and clamp: percentage of the life at which the change starts or ends. Wave: frequency.
Primitives.size2.flags | flag | enumFlags | ja, swgl, mb2 | MaxTokens 4 | — | [effect_transition_flags](../../Templates/enums/effect_transition_flags.json), SpaceSeparated True | — | — | How the value changes from start to end.
Primitives.length | height | block | ja, swgl, mb2 | — | — | — | AppliesTo ["Tail","Cylinder"] | — | —
Primitives.length.start | — | range | ja, swgl, mb2 | — | — | — | — | — | Value at spawn. A second number picks a random value between the two. The game uses 1 when this is missing.
Primitives.length.end | — | range | ja, swgl, mb2 | — | — | — | — | — | Value at the end of the life. It only applies with a flag such as linear. The game uses 1 when this is missing.
Primitives.length.parm | parms | range | ja, swgl, mb2 | — | — | — | — | — | Setting for the nonlinear, wave and clamp flags. Nonlinear and clamp: percentage of the life at which the change starts or ends. Wave: frequency.
Primitives.length.flags | flag | enumFlags | ja, swgl, mb2 | MaxTokens 4 | — | [effect_transition_flags](../../Templates/enums/effect_transition_flags.json), SpaceSeparated True | — | — | How the value changes from start to end.
