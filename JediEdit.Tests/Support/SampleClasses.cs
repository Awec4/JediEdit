namespace JediEdit.Tests;

/// <summary>Two valid .mbch classes with the uneven spacing and multi-line descriptions
/// found in real files.</summary>
public static class SampleClasses
{
    public const string DroneFile = "cave_drone.mbch";
    public const string KnightFile = "Arena_knight.mbch";

    public static readonly string Drone = """
        //Siege class def file.

        ClassInfo
        {
        	name			"cave_drone"
        	weapons			WP_MELEE
        	forcepowers		FP_LEVITATION,3|FP_SEE,2
        	maxhealth		50
        	model			"drone"
        	skin			"default"
        	uishader		"gfx/test/drone"
        	MBClass			MB_CLASS_ELITETROOPER
        	speed			1.06
        	forceregen		2
        	forcepool		20
        	extralives		99
        	modelscale		1.1
        	classflags		CFL_ACIDBLOOD|CFL_DISMEMBERFRAGILE|CFL_NOPICKUPS|CFL_BLOODYMELEE
        }

        WeaponInfo0
        {
        	WeaponToReplace		WP_MELEE
        	WeaponBasedOff		WP_MELEE
          NewWorldModel		"models/weapons2/test/test.glm"
          NewViewModel		"models/weapons2/test/test.md3"
          Icon			"gfx/test/claws"
        	WeaponName		"Claws"
        	FlashSound0		"sound/test/fire.wav"
        	AltFlashSound0  "sound/test/fire.wav"
        	primGore		1
        	altGore			1
        }

        ForceInfo0
        {
        	ForceToReplace	FP_SEE
        	Icon		"gfx/test/sense"
        	ForcePowerName	"Echo Sense"
        }

        description	"Cave Drone

        Weaponry:
        Claws

        Attributes:
        Leap (3)"
        """.ReplaceLineEndings("\r\n");

    public static readonly string Knight = """
        //Siege class def file.

        ClassInfo
        {
        	name			"Arena_Knight"
        	weapons			WP_SABER|WP_MELEE
        	saber1			saber_test
        	sabercolor		3
        	saberstyle		SS_STRONG|SS_MEDIUM
        	ASmultiplier	1.2
        	forcepowers		FP_SABER_OFFENSE,3|FP_SABER_DEFENSE,2|FP_LEVITATION,2|FP_PUSH,3
        	attributes		MB_ATT_FP_SABER_DEFENSE,2|MB_ATT_GUN_DEFENSE,2|MB_ATT_FORCEBLOCK,1|MB_ATT_DEFLECT,3
        	maxhealth		115
        	model			"knight"
        	skin			"default"
        	uishader		"gfx/test/knight"
        	MBClass			MB_CLASS_JEDI
        	classNumberLimit	1
        	forcepool 		115
        	forceregen 		1.2
        	APmultiplier 		1.5
        	BPmultiplier 		1.2
        	classflags 		CFL_NOPICKUPS
        }

        description	"Arena Knight

        Weapons:

        Green Lightsaber: (X)

        Details:

        A duelist; quick to anger."
        """.ReplaceLineEndings("\r\n");
}
