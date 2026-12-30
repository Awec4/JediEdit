# mbtc field reference

Repeated scalar keys use the **first** value. Numbered fields appear in template order. Block lists show their first index below.

Key | Aliases | Type | Games | Limits | Default | Enum | Conditions | Repetition | Description
---|---|---|---|---|---|---|---|---|---
name | — | string | mb2 | — | — | — | Required True | — | Name of the MB team; should match the filename. Required; the game stops loading with an error without it.
ClassesAllowed | — | bitmask | mb2 | Min 0, Max 255 | — | [classes_allowed](../../Templates/enums/classes_allowed.json) | — | — | Legacy class-limitation bitmask present in shipped .mbtc files; the current MB2 team parser does not read it (use the Classes and SubclassesForClass blocks instead).
TimePeriod | — | enum | mb2 | — | — | [time_periods](../../Templates/enums/time_periods.json) | — | — | Time period for the map in Semi-Auth
EUAllowed | — | bool | mb2 | — | — | — | — | — | Allow Expanded Universe models from the selected time period in Semi-Auth (0/1)
FriendlyShader | — | shaderRef | mb2 | — | — | — | — | — | Friendly-team shader shown by the team parser under CGAME.
Classes | — | classList | mb2 | — | — | — | — | class1 onward | Class slots 1-6 for this team (MAX_SIEGE_CLASSES_PER_TEAM=6); each value names a loaded .mbch class
Classes.class1 | — | fileRef | mb2 | — | — | — | — | — | Default class; keep it unlimited so players can join when the team is full
Classes.class2 | — | fileRef | mb2 | — | — | — | — | — | —
Classes.class3 | — | fileRef | mb2 | — | — | — | — | — | —
Classes.class4 | — | fileRef | mb2 | — | — | — | — | — | —
Classes.class5 | — | fileRef | mb2 | — | — | — | — | — | —
Classes.class6 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass | — | blockList | mb2 | — | — | — | — | By class slot from 1 | Subclass slots grouped by class number (SubclassesForClass1..N); the parser reads Subclass1..41 (MAX_SIEGE_SUBCLASSES=42) and each value names a loaded .mbch class
SubclassesForClass.Subclass1 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass2 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass3 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass4 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass5 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass6 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass7 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass8 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass9 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass10 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass11 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass12 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass13 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass14 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass15 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass16 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass17 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass18 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass19 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass20 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass21 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass22 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass23 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass24 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass25 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass26 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass27 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass28 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass29 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass30 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass31 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass32 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass33 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass34 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass35 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass36 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass37 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass38 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass39 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass40 | — | fileRef | mb2 | — | — | — | — | — | —
SubclassesForClass.Subclass41 | — | fileRef | mb2 | — | — | — | — | — | —
